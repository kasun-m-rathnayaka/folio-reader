using Folio.Domain.Entities;

namespace Folio.UI.Services;

/// <summary>Reading progress and the accessible name shown for a book in the library.</summary>
public static class BookGeometry
{
    /// <summary>Share of the book read: the current page over the page count; 0 until the book is first opened.</summary>
    public static double Progress(Book book) =>
        book.LastReadAt == null || book.PageCount <= 0 ? 0 : Math.Clamp(((book.ReadingPosition?.PageIndex ?? 0) + 1d) / book.PageCount, 0, 1);
    public static int ProgressPercent(Book book) => (int)Math.Round(Progress(book) * 100);
    public static string AccessibleName(Book book) =>
        $"{book.Title}, by {(string.IsNullOrWhiteSpace(book.Author) ? "unknown author" : book.Author)}, {ProgressPercent(book)}% read";
}
