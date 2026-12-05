using Folio.Domain.Entities;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Migrations;
using Folio.Infrastructure.Search;
using Folio.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>Page-text search through the FTS5 index created by migration 6.</summary>
public class FullTextSearchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "Folio_Fts_" + Guid.NewGuid().ToString("N"));
    private readonly FileStore _files;
    private readonly DbContextOptions<FolioDbContext> _options;

    public FullTextSearchTests()
    {
        _files = new FileStore(new FileStoreOptions { RootDirectory = _root });
        _files.EnsureDirectories();
        _options = new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_files.DatabaseDirectory, "folio.db")};Pooling=False")
            .AddInterceptors(new SqliteConnectionInterceptor())
            .Options;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private async Task<Book> SeedAsync(params string[] pages)
    {
        await using var db = new FolioDbContext(_options);
        await new DatabaseMigrator(db, _files).MigrateAsync();
        var book = new Book { Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), Title = "Index fixture", Author = "Ada", PageCount = pages.Length, FilePath = "fixture.pdf" };
        db.Books.Add(book);
        for (var i = 0; i < pages.Length; i++) db.DocumentPages.Add(new DocumentPage { BookId = book.Id, PageIndex = i, Text = pages[i] });
        await db.SaveChangesAsync();
        return book;
    }

    private async Task<int[]> PagesAsync(string query)
    {
        await using var db = new FolioDbContext(_options);
        return (await new LibrarySearchService(db).SearchLibraryAsync(query))
            .Where(r => r.Type == Folio.Application.Search.SearchResultType.PageText).Select(r => r.PageIndex).Order().ToArray();
    }

    [Fact]
    public async Task IndexedSearch_MatchesPhrasesPrefixesCaseAndAccents()
    {
        await SeedAsync("Chapter one. Paragraph 15.1 explains the café.", "Paragraph 15 then 1 later", "Quantum states");
        Assert.Equal(new[] { 0 }, await PagesAsync("paragraph 15.1"));
        Assert.Equal(new[] { 2 }, await PagesAsync("QUANT"));
        Assert.Equal(new[] { 0 }, await PagesAsync("cafe"));
        Assert.Empty(await PagesAsync("\"unbalanced"));
        Assert.Empty(await PagesAsync("..."));
        await using var db = new FolioDbContext(_options);
        var hit = (await new LibrarySearchService(db).SearchLibraryAsync("paragraph 15.1")).Single(r => r.Type == Folio.Application.Search.SearchResultType.PageText);
        Assert.Contains("Paragraph 15.1", hit.Snippet);
    }

    [Fact]
    public async Task Index_FollowsPageUpdatesDeletesAndTrash()
    {
        var book = await SeedAsync("alpha", "beta");
        await using (var db = new FolioDbContext(_options))
        {
            var page = await db.DocumentPages.SingleAsync(p => p.BookId == book.Id && p.PageIndex == 0);
            page.Text = "gamma";
            await db.SaveChangesAsync();
        }
        Assert.Empty(await PagesAsync("alpha"));
        Assert.Equal(new[] { 0 }, await PagesAsync("gamma"));

        await using (var db = new FolioDbContext(_options))
        {
            (await db.Books.SingleAsync()).TrashedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        Assert.Empty(await PagesAsync("beta"));

        await using (var db = new FolioDbContext(_options))
        {
            db.Books.Remove(await db.Books.SingleAsync());
            await db.SaveChangesAsync();
            await using var command = db.Database.GetDbConnection().CreateCommand();
            await db.Database.OpenConnectionAsync();
            command.CommandText = "INSERT INTO DocumentPagesFts (DocumentPagesFts) VALUES ('integrity-check');";
            await command.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task UpgradeFromVersion5_KeepsCachedPagesAndIndexesThem()
    {
        var book = await SeedAsync("legacy needle text");
        // Turn the database back into its version 5 shape: no index, the old table layout, version 6 not recorded.
        await using (var db = new FolioDbContext(_options))
        {
            await db.Database.ExecuteSqlRawAsync("""
                DROP TABLE DocumentPagesFts;
                DROP TRIGGER DocumentPages_FtsInsert; DROP TRIGGER DocumentPages_FtsDelete; DROP TRIGGER DocumentPages_FtsUpdate;
                CREATE TABLE DocumentPages_v5 (BookId TEXT NOT NULL, PageIndex INTEGER NOT NULL, Text TEXT NOT NULL, WordsJson TEXT NOT NULL, IsOcr INTEGER NOT NULL,
                    PRIMARY KEY (BookId, PageIndex), FOREIGN KEY (BookId) REFERENCES Books(Id) ON DELETE CASCADE);
                INSERT INTO DocumentPages_v5 SELECT BookId, PageIndex, Text, WordsJson, IsOcr FROM DocumentPages;
                DROP TABLE DocumentPages; ALTER TABLE DocumentPages_v5 RENAME TO DocumentPages;
                DELETE FROM _SchemaVersions WHERE Version = 6;
                """);
            var migrator = new DatabaseMigrator(db, _files);
            Assert.Equal(5, await migrator.GetCurrentVersionAsync());
            Assert.Equal(6, await migrator.MigrateAsync());
        }
        Assert.Equal(new[] { 0 }, await PagesAsync("needle"));
        await using var check = new FolioDbContext(_options);
        Assert.Equal("legacy needle text", (await check.DocumentPages.SingleAsync(p => p.BookId == book.Id)).Text);
    }
}
