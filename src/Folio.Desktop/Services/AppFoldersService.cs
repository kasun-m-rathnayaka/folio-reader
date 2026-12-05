using System.Diagnostics;
using System.IO;
using Folio.Application.Common.Interfaces;

namespace Folio.Desktop.Services;

public sealed class AppFoldersService(IFileStore files) : IAppFoldersService
{
    public Task<AppFolders> GetFoldersAsync() => Task.Run(() =>
    {
        var cache = DesktopPaths.WebViewDataFolder;
        long bytes = 0;
        if (Directory.Exists(cache))
        {
            foreach (var file in new DirectoryInfo(cache).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                try { bytes += file.Length; } catch (IOException) { }
            }
        }
        return new AppFolders(files.RootDirectory, files.LogsDirectory, cache, bytes, File.Exists(DesktopPaths.ClearWebViewCacheMarker));
    });

    public Task OpenFolderAsync(string folder)
    {
        // Only the app's own folders, never a path from elsewhere.
        var allowed = new[] { files.RootDirectory, files.LogsDirectory, DesktopPaths.WebViewDataFolder };
        var full = Path.GetFullPath(folder);
        if (!allowed.Any(a => string.Equals(Path.GetFullPath(a), full, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Folio only opens its own folders.", nameof(folder));
        Directory.CreateDirectory(full);
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { full }, UseShellExecute = false });
        return Task.CompletedTask;
    }

    public Task ClearBrowserCacheOnNextStartAsync()
    {
        Directory.CreateDirectory(DesktopPaths.LocalAppDataRoot);
        File.WriteAllText(DesktopPaths.ClearWebViewCacheMarker, DateTimeOffset.UtcNow.ToString("O"));
        return Task.CompletedTask;
    }
}
