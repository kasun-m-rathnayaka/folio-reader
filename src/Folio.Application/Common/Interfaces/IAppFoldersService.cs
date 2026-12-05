namespace Folio.Application.Common.Interfaces;

/// <summary>Where the app keeps its files, for Settings → Troubleshooting.</summary>
public sealed record AppFolders(string LibraryFolder, string LogsFolder, string BrowserCacheFolder, long BrowserCacheBytes, bool BrowserCacheClearPending);

/// <summary>Shows and opens the app's data folders, and clears the embedded browser's cache. Desktop only.</summary>
public interface IAppFoldersService
{
    Task<AppFolders> GetFoldersAsync();
    /// <summary>Opens one of the folders from <see cref="GetFoldersAsync"/> in the system file manager.</summary>
    Task OpenFolderAsync(string folder);
    /// <summary>The browser cache is in use while the app runs: it is deleted the next time the app starts.</summary>
    Task ClearBrowserCacheOnNextStartAsync();
}
