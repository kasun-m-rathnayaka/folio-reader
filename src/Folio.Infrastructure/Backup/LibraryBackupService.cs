using System.IO.Compression;
using System.Text.Json;
using Folio.Application.Common.Interfaces;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Migrations;
using Folio.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Backup;

/// <summary>
/// The whole library as one <c>.zip</c>: <c>manifest.json</c> (<c>{ App: "Folio", Format: 1, Created, Books }</c>),
/// <c>folio.db</c> (a consistent snapshot taken with <c>VACUUM INTO</c>) and <c>library/books/*.pdf</c> and
/// <c>library/covers/*</c>, stored uncompressed and streamed from disk. Restoring checks and upgrades the backup's
/// database in a scratch folder first, so the current library is untouched until the backup is known to be good; then
/// it copies the files, keeps a snapshot of the current database in <c>backups</c>, and swaps the database contents
/// through SQLite's backup API while other connections stay open.
/// </summary>
public sealed class LibraryBackupService(IFileStore files, IDbContextFactory<FolioDbContext> databases, LibraryMaintenanceGate maintenance, IFilePickerService picker) : ILibraryBackupService
{
    public const int Format = 1;
    private const string ManifestEntry = "manifest.json", DatabaseEntry = "folio.db", BooksPrefix = "library/books/", CoversPrefix = "library/covers/";
    private sealed record BackupManifest(string App, int Format, DateTimeOffset Created, int Books);

    public async Task<BackupResult> ExportAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var path = await picker.PickSaveFileAsync($"folio-library-{DateTime.Now:yyyy-MM-dd}.zip", "Folio library backup", ".zip");
        if (path == null) return new(false, 0, 0, Message: "No file chosen.");
        return await Task.Run(() => ExportToAsync(path, progress, cancellationToken), cancellationToken);
    }

    public async Task<BackupResult> ImportAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var path = await picker.PickOpenFileAsync("Folio library backup", ".zip");
        if (path == null) return new(false, 0, 0, Message: "No backup chosen.");
        return await Task.Run(() => RestoreFromAsync(path, progress, cancellationToken), cancellationToken);
    }

    public Task<StorageStatus> GetStorageStatusAsync() => Task.Run(() =>
    {
        long used = 0;
        foreach (var file in new DirectoryInfo(files.RootDirectory).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            try { used += file.Length; } catch (IOException) { }
        }
        long free;
        try { free = new DriveInfo(Path.GetPathRoot(files.RootDirectory)!).AvailableFreeSpace; } catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { free = 0; }
        return new StorageStatus(true, used, used + free);
    });

    public async Task<BackupResult> ExportToAsync(string destination, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        files.EnsureDirectories();
        var snapshot = Path.Combine(files.CacheDirectory, $"backup-{Guid.NewGuid():N}.db");
        var partial = destination + ".partial";
        try
        {
            await SnapshotLiveDatabaseAsync(snapshot, cancellationToken);
            var books = LibraryFiles(files.BooksDirectory).Where(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToList();
            var covers = LibraryFiles(files.CoversDirectory).ToList();
            await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                await using (var manifest = zip.CreateEntry(ManifestEntry, CompressionLevel.Optimal).Open())
                    await JsonSerializer.SerializeAsync(manifest, new BackupManifest("Folio", Format, DateTimeOffset.UtcNow, books.Count), cancellationToken: cancellationToken);
                await CopyIntoAsync(zip, snapshot, DatabaseEntry, CompressionLevel.Optimal, cancellationToken);
                var all = books.Select(f => (f, BooksPrefix)).Concat(covers.Select(f => (f, CoversPrefix))).ToList();
                for (var i = 0; i < all.Count; i++)
                {
                    // PDFs and covers are already compressed: store them as they are.
                    await CopyIntoAsync(zip, all[i].f, all[i].Item2 + Path.GetFileName(all[i].f), CompressionLevel.NoCompression, cancellationToken);
                    progress?.Report((i + 1d) / all.Count);
                }
            }
            File.Move(partial, destination, overwrite: true);
            return new(true, books.Count, books.Count + covers.Count, Path.GetFileName(destination));
        }
        finally
        {
            TryDelete(snapshot);
            TryDelete(partial);
        }
    }

    public async Task<BackupResult> RestoreFromAsync(string archivePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        files.EnsureDirectories();
        var staging = Path.Combine(files.CacheDirectory, $"restore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            ZipArchive zip;
            try { zip = ZipFile.OpenRead(archivePath); }
            catch (InvalidDataException) { return NotABackup(); }
            using (zip)
            {
                BackupManifest? manifest = null;
                if (zip.GetEntry(ManifestEntry) is { } manifestEntry)
                {
                    try
                    {
                        await using var stream = manifestEntry.Open();
                        manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(stream, cancellationToken: cancellationToken);
                    }
                    catch (JsonException) { }
                }
                var databaseEntry = zip.GetEntry(DatabaseEntry);
                if (manifest?.App != "Folio" || databaseEntry == null) return NotABackup();
                if (manifest.Format > Format) return new(false, 0, 0, Message: "This backup was made by a newer version of Folio. Update Folio to restore it.");

                var books = LibraryEntries(zip, BooksPrefix);
                var covers = LibraryEntries(zip, CoversPrefix);

                // 1. The backup's database, checked and upgraded on its own. Any failure here leaves the library as it was.
                var restoredPath = Path.Combine(staging, DatabaseEntry);
                databaseEntry.ExtractToFile(restoredPath);
                if (!await PrepareRestoredDatabaseAsync(restoredPath, staging, books.Keys, covers.Keys, cancellationToken))
                    return new(false, 0, 0, Message: "The backup's database is damaged and cannot be restored.");
                progress?.Report(.1);

                // 2. PDFs and covers. Their names are content hashes: a file already here under the same name is the same file.
                var entries = books.Select(e => (e.Value, files.BooksDirectory)).Concat(covers.Select(e => (e.Value, files.CoversDirectory))).ToList();
                for (var i = 0; i < entries.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var (entry, directory) = entries[i];
                    var target = Path.Combine(directory, entry.Name);
                    if (!File.Exists(target) || new FileInfo(target).Length != entry.Length)
                    {
                        var temporary = target + $".restore.{Guid.NewGuid():N}";
                        entry.ExtractToFile(temporary);
                        File.Move(temporary, target, overwrite: true);
                    }
                    progress?.Report(.1 + .8 * (i + 1) / entries.Count);
                }

                // 3. Swap the database: keep a snapshot of the current one first, then copy the backup's pages over it.
                await using (await maintenance.AcquireAsync(cancellationToken))
                {
                    await SnapshotLiveDatabaseAsync(Path.Combine(files.BackupsDirectory, $"before_restore_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}.db"), cancellationToken);
                    await using var source = new SqliteConnection($"Data Source={restoredPath};Pooling=False");
                    await source.OpenAsync(cancellationToken);
                    await using var live = new SqliteConnection(LiveConnectionString());
                    await live.OpenAsync(cancellationToken);
                    await using (var wait = live.CreateCommand())
                    {
                        // The backup waits through this connection's busy handler while another connection finishes a write.
                        wait.CommandText = "PRAGMA busy_timeout = 15000;";
                        await wait.ExecuteNonQueryAsync(cancellationToken);
                    }
                    source.BackupDatabase(live);
                    maintenance.CompleteRestore();
                }

                // 4. Files only the previous library used.
                var (keepBooks, keepCovers) = await ReferencedFilesAsync(restoredPath, cancellationToken);
                foreach (var file in LibraryFiles(files.BooksDirectory)) if (!keepBooks.Contains(Path.GetFileName(file))) TryDelete(file);
                foreach (var file in LibraryFiles(files.CoversDirectory)) if (!keepCovers.Contains(Path.GetFileName(file))) TryDelete(file);
                progress?.Report(1);
                return new(true, manifest.Books, entries.Count);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(staging, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static BackupResult NotABackup() => new(false, 0, 0, Message: "This file is not a Folio library backup.");

    /// <summary>Checks the backup's database, runs Folio's migrations on it and points its file paths at this library.</summary>
    private async Task<bool> PrepareRestoredDatabaseAsync(string path, string staging, ICollection<string> bookNames, ICollection<string> coverNames, CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False")
            .AddInterceptors(new SqliteConnectionInterceptor())
            .Options;
        await using var db = new FolioDbContext(options);
        try
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
            await using (var check = db.Database.GetDbConnection().CreateCommand())
            {
                check.CommandText = "PRAGMA quick_check;";
                if (!string.Equals(Convert.ToString(await check.ExecuteScalarAsync(cancellationToken)), "ok", StringComparison.Ordinal)) return false;
            }
            await new DatabaseMigrator(db, new FileStore(new FileStoreOptions { RootDirectory = staging })).MigrateAsync(cancellationToken);
        }
        catch (SqliteException) { return false; }

        foreach (var book in await db.Books.ToListAsync(cancellationToken))
        {
            var pdf = Path.GetFileName(files.GetBookPath(book.Sha256));
            if (bookNames.Contains(pdf) || File.Exists(files.GetBookPath(book.Sha256))) book.FilePath = files.GetBookPath(book.Sha256);
            if (book.CoverPath is { Length: > 0 } cover)
            {
                var name = Path.GetFileName(cover.Replace('\\', '/'));
                var local = Path.Combine(files.CoversDirectory, name);
                book.CoverPath = coverNames.Contains(name) || File.Exists(local) ? local : null;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        await using (var checkpoint = db.Database.GetDbConnection().CreateCommand())
        {
            checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            await checkpoint.ExecuteNonQueryAsync(cancellationToken);
        }
        return true;
    }

    private static async Task<(HashSet<string> Books, HashSet<string> Covers)> ReferencedFilesAsync(string path, CancellationToken cancellationToken)
    {
        HashSet<string> books = new(StringComparer.OrdinalIgnoreCase), covers = new(StringComparer.OrdinalIgnoreCase);
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Sha256, FilePath, CoverPath FROM Books;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            books.Add($"{reader.GetString(0).ToLowerInvariant()}.pdf");
            books.Add(Path.GetFileName(reader.GetString(1)));
            if (!reader.IsDBNull(2)) covers.Add(Path.GetFileName(reader.GetString(2)));
        }
        return (books, covers);
    }

    private async Task SnapshotLiveDatabaseAsync(string destination, CancellationToken cancellationToken)
    {
        await using var db = await databases.CreateDbContextAsync(cancellationToken);
        await db.Database.OpenConnectionAsync(cancellationToken);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        // VACUUM INTO writes a consistent copy that includes committed WAL pages.
        command.CommandText = "VACUUM INTO $path;";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "$path";
        parameter.Value = destination;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private string LiveConnectionString()
    {
        using var db = databases.CreateDbContext();
        return db.Database.GetConnectionString() ?? throw new InvalidOperationException("The library database has no connection string.");
    }

    /// <summary>Entries directly under <paramref name="prefix"/> with a plain file name; anything else is ignored.</summary>
    private static Dictionary<string, ZipArchiveEntry> LibraryEntries(ZipArchive zip, string prefix) => zip.Entries
        .Where(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal) && e.Length > 0)
        .Where(e => e.FullName[prefix.Length..] is { Length: > 0 } name && name == e.Name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name is not ("." or ".."))
        .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> LibraryFiles(string directory) => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory).Where(f => !Path.GetFileName(f).Contains(".tmp.", StringComparison.Ordinal) && !Path.GetFileName(f).Contains(".restore.", StringComparison.Ordinal))
        : [];

    private static async Task CopyIntoAsync(ZipArchive zip, string source, string entryName, CompressionLevel level, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var entry = zip.CreateEntry(entryName, level);
        entry.LastWriteTime = File.GetLastWriteTime(source);
        await using var output = entry.Open();
        await input.CopyToAsync(output, cancellationToken);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
