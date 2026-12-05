using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Folio.UI.Services;

/// <summary>
/// Navigation between library views and the reader. Opening a book remembers where it was opened from so closing
/// returns there. The switch between library and reader is a short crossfade (none when motion is off).
/// </summary>
public sealed class FolioNavigator(NavigationManager navigation, IJSRuntime js)
{
    private string? _returnUrl;

    public string RelativePath => navigation.ToBaseRelativePath(navigation.Uri);

    public void Go(string url, bool replace = false) => navigation.NavigateTo(url, replace: replace);

    public async Task OpenBookAsync(Guid bookId, int? pageIndex = null)
    {
        if (!FolioRoutes.IsReader(RelativePath)) _returnUrl = RelativePath.Length == 0 ? FolioRoutes.Home : RelativePath;
        await FadeTo(FolioRoutes.Read(bookId, pageIndex));
    }

    /// <summary>Leaves the reader for the view it was opened from (or the library home after a deep link).</summary>
    public async Task CloseBookAsync()
    {
        var url = _returnUrl ?? FolioRoutes.Home;
        _returnUrl = null;
        await FadeTo(url);
    }

    private async Task FadeTo(string url)
    {
        try { await js.InvokeVoidAsync("folioShell.navigateWithFade", url); }
        catch (JSException) { navigation.NavigateTo(url); }
    }
}
