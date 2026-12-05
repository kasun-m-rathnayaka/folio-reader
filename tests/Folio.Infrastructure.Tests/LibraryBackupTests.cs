using System.IO.Compression;
using Folio.Application.Common.Interfaces;
using Folio.Domain.Entities;
using Folio.Infrastructure.Backup;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Migrations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Infrastructure.Tests;

public class LibraryBackupTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "Folio_Backup_" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = [];

    private sealed class NoPicker : IFilePickerService
    {
        public Task<IReadOnlyList<string>> PickPdfFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed record Library(ServiceProvider Services, IFileStore Files, LibraryBackupService Backup)
    {
        public FolioDbContext Db() => Services.GetRequiredService<IDbContextFactory<FolioDbContext>>().CreateDbContext();
    }

    public void Dispose()
    {
        foreach (var provider in _providers) provider.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_work, true); } catch (IOException) { }
    }

    private async Task<Library> CreateLibraryAsync(string name)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFolioInfrastructure(o => o.RootDirectory = Path.Combine(_work, name));
        services.AddSingleton<IFilePickerService, NoPicker>();
        services.AddSingleton<LibraryBackupService>();
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        await using (var scope = provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IDatabaseMigrator>().MigrateAsync();
        return new(provider, provider.GetRequiredService<IFileStore>(), provider.GetRequiredService<LibraryBackupService>());
    }

    private static async Task<Book> AddBookAsync(Library library, string title, string sha, bool cover)
    {
        var path = library.Files.GetBookPath(sha);
        await File.WriteAllTextAsync(path, $"%PDF {title}");
        var book = new Book { Title = title, Sha256 = sha, FilePath = path, PageCount = 3 };
        if (cover)
        {
            book.CoverPath = library.Files.GetCoverPath(sha);
            await File.WriteAllTextAsync(book.CoverPath, $"cover {title}");
        }
        await using var db = library.Db();
        db.Books.Add(book);
        db.Bookmarks.Add(new Bookmark { BookId = book.Id, PageIndex = 2, Label = $"{title} mark" });
        db.DocumentPages.Add(new DocumentPage { BookId = book.Id, PageIndex = 0, Text = $"{title} searchable words" });
        await db.SaveChangesAsync();
        return book;
    }

    [Fact]
    public async Task ExportThenRestore_ReplacesTheLibraryAndPointsPathsAtThisPc()
    {
        var source = await CreateLibraryAsync("source");
        var kept = await AddBookAsync(source, "Kept book", new string('a', 64), cover: true);
        await AddBookAsync(source, "Second book", new string('b', 64), cover: false);
        var archive = Path.Combine(_work, "library.zip");
        var exported = await source.Backup.ExportToAsync(archive);
        Assert.True(exported.Completed);
        Assert.Equal(2, exported.Books);
        Assert.False(File.Exists(archive + ".partial"));
        using (var zip = ZipFile.OpenRead(archive))
        {
            Assert.NotNull(zip.GetEntry("manifest.json"));
            Assert.NotNull(zip.GetEntry("folio.db"));
            var pdf = zip.GetEntry($"library/books/{kept.Sha256}.pdf")!;
            Assert.Equal(pdf.Length, pdf.CompressedLength); // stored, not compressed
        }

        var target = await CreateLibraryAsync("target");
        var replaced = await AddBookAsync(target, "Old book", new string('c', 64), cover: true);
        var restored = await target.Backup.RestoreFromAsync(archive);
        Assert.True(restored.Completed, restored.Message);

        await using var db = target.Db();
        var books = await db.Books.OrderBy(b => b.Title).ToListAsync();
        Assert.Equal(new[] { "Kept book", "Second book" }, books.Select(b => b.Title));
        Assert.All(books, b => Assert.Equal(target.Files.GetBookPath(b.Sha256), b.FilePath));
        Assert.All(books, b => Assert.True(File.Exists(b.FilePath)));
        Assert.Equal(target.Files.GetCoverPath(kept.Sha256), books[0].CoverPath);
        Assert.True(File.Exists(books[0].CoverPath));
        Assert.Equal("Kept book mark", (await db.Bookmarks.SingleAsync(b => b.BookId == kept.Id)).Label);
        // The previous library's files are gone and a snapshot of its database was kept.
        Assert.False(File.Exists(replaced.FilePath));
        Assert.False(File.Exists(replaced.CoverPath));
        Assert.Single(Directory.GetFiles(target.Files.BackupsDirectory, "before_restore_*.db"));
        // The page-text index came across with the database.
        await using var scope = target.Services.CreateAsyncScope();
        var hits = await scope.ServiceProvider.GetRequiredService<Folio.Application.Search.ISearchService>().SearchLibraryAsync("searchable");
        Assert.Equal(2, hits.Count(h => h.Type == Folio.Application.Search.SearchResultType.PageText));
        Assert.Empty(Directory.GetDirectories(target.Files.CacheDirectory, "restore-*"));
    }

    [Fact]
    public async Task Restore_RejectsFilesThatAreNotBackups_AndLeavesTheLibraryAlone()
    {
        var library = await CreateLibraryAsync("library");
        var book = await AddBookAsync(library, "Still here", new string('d', 64), cover: false);

        var text = Path.Combine(_work, "notes.zip");
        await File.WriteAllTextAsync(text, "not a zip");
        Assert.Equal("This file is not a Folio library backup.", (await library.Backup.RestoreFromAsync(text)).Message);

        var foreign = Path.Combine(_work, "foreign.zip");
        using (var zip = ZipFile.Open(foreign, ZipArchiveMode.Create)) zip.CreateEntry("readme.txt");
        Assert.Equal("This file is not a Folio library backup.", (await library.Backup.RestoreFromAsync(foreign)).Message);

        var newer = Path.Combine(_work, "newer.zip");
        using (var zip = ZipFile.Open(newer, ZipArchiveMode.Create))
        {
            await using (var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                await writer.WriteAsync("""{"App":"Folio","Format":99,"Created":"2026-01-01T00:00:00Z","Books":0}""");
            zip.CreateEntry("folio.db");
        }
        Assert.Contains("newer version", (await library.Backup.RestoreFromAsync(newer)).Message);

        var damaged = Path.Combine(_work, "damaged.zip");
        using (var zip = ZipFile.Open(damaged, ZipArchiveMode.Create))
        {
            await using (var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
                await writer.WriteAsync("""{"App":"Folio","Format":1,"Created":"2026-01-01T00:00:00Z","Books":0}""");
            await using (var writer = new StreamWriter(zip.CreateEntry("folio.db").Open())) await writer.WriteAsync("garbage that is not SQLite");
            await using (var writer = new StreamWriter(zip.CreateEntry("library/books/../../escape.pdf").Open())) await writer.WriteAsync("x");
        }
        Assert.Contains("damaged", (await library.Backup.RestoreFromAsync(damaged)).Message);

        await using var db = library.Db();
        Assert.Equal("Still here", (await db.Books.SingleAsync()).Title);
        Assert.True(File.Exists(book.FilePath));
        Assert.False(File.Exists(Path.Combine(_work, "escape.pdf")));
    }

    [Fact]
    public async Task StorageStatus_ReportsLibrarySizeAndFreeSpace()
    {
        var library = await CreateLibraryAsync("sized");
        await AddBookAsync(library, "Sized", new string('e', 64), cover: false);
        var status = await library.Backup.GetStorageStatusAsync();
        Assert.True(status.UsedBytes > 0);
        Assert.True(status.QuotaBytes >= status.UsedBytes);
    }
}
