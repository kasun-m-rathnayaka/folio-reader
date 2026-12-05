using Folio.Application.Search;
using Folio.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Search;

/// <summary>
/// Library-wide full-text and metadata search engine (FR-LIB-07, §8.6).
/// Cross-references books, author names, highlighted text, bookmarks, and cached page text.
/// </summary>
public class LibrarySearchService : ISearchService
{
    private readonly FolioDbContext _context;

    public LibrarySearchService(FolioDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<SearchResultDto>> SearchLibraryAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<SearchResultDto>();
        }

        query = query.Trim();
        var results = new List<SearchResultDto>();

        // 1. Search Book Titles and Authors (Highest Rank)
        var matchedBooks = await _context.Books
            .Where(b => b.TrashedAt == null && (b.Title.ToLower().Contains(query.ToLower()) || (b.Author != null && b.Author.ToLower().Contains(query.ToLower()))))
            .Take(10)
            .ToListAsync(ct);

        foreach (var book in matchedBooks)
        {
            results.Add(new SearchResultDto(
                BookId: book.Id,
                BookTitle: book.Title,
                Author: book.Author ?? "Unknown",
                PageIndex: 0,
                Snippet: $"Title match: {book.Title} by {book.Author ?? "Unknown"}",
                Type: SearchResultType.BookTitle,
                Rank: 3.0
            ));
        }

        // 2. Search highlighted text
        var matchedAnnotations = await _context.Annotations
            .Include(a => a.Book)
            .Where(a => a.Book != null && a.Book.TrashedAt == null && a.SelectedText != null && a.SelectedText.ToLower().Contains(query.ToLower()))
            .Take(25)
            .ToListAsync(ct);

        foreach (var ann in matchedAnnotations)
        {
            string snippet = $"\"{ann.SelectedText}\"";

            results.Add(new SearchResultDto(
                BookId: ann.BookId,
                BookTitle: ann.Book?.Title ?? "Unknown Book",
                Author: ann.Book?.Author ?? "Unknown",
                PageIndex: ann.PageIndex,
                Snippet: snippet,
                Type: SearchResultType.Annotation,
                Rank: 2.0
            ));
        }

        // 3. Search Bookmarks
        var matchedBookmarks = await _context.Bookmarks
            .Include(b => b.Book)
            .Where(b => b.Book != null && b.Book.TrashedAt == null && b.Label != null && b.Label.ToLower().Contains(query.ToLower()))
            .Take(10)
            .ToListAsync(ct);

        foreach (var bm in matchedBookmarks)
        {
            results.Add(new SearchResultDto(
                BookId: bm.BookId,
                BookTitle: bm.Book?.Title ?? "Unknown Book",
                Author: bm.Book?.Author ?? "Unknown",
                PageIndex: bm.PageIndex,
                Snippet: $"Bookmark: {bm.Label}",
                Type: SearchResultType.Bookmark,
                Rank: 1.5
            ));
        }

        results.AddRange(await SearchPageTextWithIndexAsync(query, ct) ?? await SearchPageTextByScanAsync(query, ct));
        return results.OrderByDescending(r => r.Rank).ToList();
    }

    /// <summary>
    /// Page text through the FTS5 index (migration 6): the query is one phrase whose last word may be a prefix, so
    /// "paragraph 15.1" finds "Paragraph 15.1" and "quant" finds "quantum". Case and accents are ignored. Returns null
    /// when the index is missing or cannot read the query, and the caller falls back to a scan.
    /// </summary>
    private async Task<List<SearchResultDto>?> SearchPageTextWithIndexAsync(string query, CancellationToken ct)
    {
        if (!query.Any(char.IsLetterOrDigit)) return null;
        var connection = _context.Database.GetDbConnection();
        await _context.Database.OpenConnectionAsync(ct);
        try
        {
            await using (var exists = connection.CreateCommand())
            {
                exists.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'DocumentPagesFts';";
                if (await exists.ExecuteScalarAsync(ct) == null) return null;
            }
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT p.BookId, p.PageIndex, b.Title, b.Author, snippet(DocumentPagesFts, 0, '', '', '…', 40)
                FROM DocumentPagesFts
                JOIN DocumentPages p ON p.Id = DocumentPagesFts.rowid
                JOIN Books b ON b.Id = p.BookId
                WHERE DocumentPagesFts MATCH $query AND b.TrashedAt IS NULL
                ORDER BY rank
                LIMIT 100;
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$query";
            parameter.Value = $"\"{query.Replace("\"", "\"\"", StringComparison.Ordinal)}\"*";
            command.Parameters.Add(parameter);
            var hits = new List<SearchResultDto>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                hits.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(2), reader.IsDBNull(3) ? "Unknown author" : reader.GetString(3),
                    reader.GetInt32(1), reader.GetString(4), SearchResultType.PageText));
            }
            return hits;
        }
        catch (SqliteException)
        {
            return null;
        }
        finally
        {
            await _context.Database.CloseConnectionAsync();
        }
    }

    private async Task<List<SearchResultDto>> SearchPageTextByScanAsync(string query, CancellationToken ct)
    {
        var pages = await _context.DocumentPages.AsNoTracking().Include(p => p.Book)
            .Where(p => p.Book.TrashedAt == null && p.Text.ToLower().Contains(query.ToLower()))
            .OrderBy(p => p.Book.Title).ThenBy(p => p.PageIndex).Take(100).ToListAsync(ct);
        var hits = new List<SearchResultDto>();
        foreach (var page in pages)
        {
            var start = Math.Max(0, page.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) - 60);
            var snippet = page.Text.Substring(start, Math.Min(240, page.Text.Length - start));
            hits.Add(new(page.BookId, page.Book.Title, page.Book.Author ?? "Unknown author", page.PageIndex, snippet, SearchResultType.PageText));
        }
        return hits;
    }
}
