using Folio.Application.Books;
using Folio.Domain.Entities;
using Folio.Domain.Enums;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Runs every library operation on the thread pool. Microsoft.Data.Sqlite executes synchronously even through its
/// async APIs, and in the desktop app every Blazor component runs on the WPF UI thread, so a query called from a page
/// would otherwise freeze the window for as long as it takes (up to the busy timeout when another writer holds the
/// lock). Each operation of <see cref="LibraryService"/> owns its own context, so it is safe on any thread.
/// </summary>
public sealed class OffUiThreadLibraryService(LibraryService inner) : ILibraryService
{
    private static Task<T> Run<T>(Func<Task<T>> work, CancellationToken ct) => Task.Run(work, ct);
    private static Task Run(Func<Task> work, CancellationToken ct) => Task.Run(work, ct);

    public Task<LibraryPage> QueryAsync(LibraryQuery query, CancellationToken ct = default) => Run(() => inner.QueryAsync(query, ct), ct);
    public Task<LibraryCounts> GetCountsAsync(CancellationToken ct = default) => Run(() => inner.GetCountsAsync(ct), ct);
    public Task<IReadOnlyList<Book>> GetRecentAsync(CancellationToken ct = default) => Run(() => inner.GetRecentAsync(ct), ct);
    public Task<IReadOnlyList<Shelf>> GetShelvesAsync(CancellationToken ct = default) => Run(() => inner.GetShelvesAsync(ct), ct);
    public Task<Book?> GetBookAsync(Guid id, CancellationToken ct = default) => Run(() => inner.GetBookAsync(id, ct), ct);
    public Task SetStatusAsync(Guid id, ReadingStatus status, CancellationToken ct = default, bool manual = true) => Run(() => inner.SetStatusAsync(id, status, ct, manual), ct);
    public Task SetPageCountAsync(Guid id, int pages, CancellationToken ct = default) => Run(() => inner.SetPageCountAsync(id, pages, ct), ct);
    public Task SetTrashAsync(Guid id, bool trash, CancellationToken ct = default) => Run(() => inner.SetTrashAsync(id, trash, ct), ct);
    public Task SaveMetadataAsync(Guid id, string title, string? author, CancellationToken ct = default) => Run(() => inner.SaveMetadataAsync(id, title, author, ct), ct);
    public Task<Shelf> CreateShelfAsync(string name, CancellationToken ct = default) => Run(() => inner.CreateShelfAsync(name, ct), ct);
    public Task RenameShelfAsync(Guid id, string name, CancellationToken ct = default) => Run(() => inner.RenameShelfAsync(id, name, ct), ct);
    public Task DeleteShelfAsync(Guid id, CancellationToken ct = default) => Run(() => inner.DeleteShelfAsync(id, ct), ct);
    public Task MoveShelfAsync(Guid id, int direction, CancellationToken ct = default) => Run(() => inner.MoveShelfAsync(id, direction, ct), ct);
    public Task DeletePermanentlyAsync(Guid id, CancellationToken ct = default) => Run(() => inner.DeletePermanentlyAsync(id, ct), ct);
    public Task EmptyTrashAsync(CancellationToken ct = default) => Run(() => inner.EmptyTrashAsync(ct), ct);
    public Task SetShelfAsync(Guid bookId, Guid shelfId, bool included, CancellationToken ct = default) => Run(() => inner.SetShelfAsync(bookId, shelfId, included, ct), ct);
    public Task RelinkAsync(Guid id, string sourcePath, CancellationToken ct = default) => Run(() => inner.RelinkAsync(id, sourcePath, ct), ct);
}
