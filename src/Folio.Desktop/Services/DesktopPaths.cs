using System.IO;
using System.Text.Json;

namespace Folio.Desktop.Services;

/// <summary>
/// Where the desktop app keeps its files. The library (database, PDFs, covers, text cache, logs) defaults to
/// %LocalAppData%\Folio and can be moved with <c>--data-root</c> or <c>folio-profile.json</c>. The WebView2 browser
/// cache always lives under %LocalAppData%\Folio\WebView2 on the system drive, never next to the executable, so it
/// stays fast and writable wherever Folio is installed or unzipped.
/// </summary>
public static class DesktopPaths
{
    /// <summary>%LocalAppData%\Folio, or the Store package's LocalState\Folio (also on the system drive).</summary>
    public static string LocalAppDataRoot { get; } = Path.Combine(
        PackageIdentity.LocalStateFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Folio");

    public static string WebViewDataFolder => WebViewDataFolderUnder(LocalAppDataRoot);

    public static string WebViewDataFolderUnder(string localAppDataRoot) => Path.Combine(localAppDataRoot, "WebView2");

    /// <summary>Marker written by Settings → "Clear browser cache"; the cache is deleted at the next start.</summary>
    public static string ClearWebViewCacheMarker => Path.Combine(LocalAppDataRoot, "clear-webview-cache");

    /// <summary>
    /// The library root from the command line (<c>--data-root &lt;path&gt;</c>), else from <c>folio-profile.json</c> in
    /// <paramref name="appDirectory"/>, else null (the default, %LocalAppData%\Folio).
    /// </summary>
    public static string? ResolveDataRoot(IReadOnlyList<string> args, string appDirectory)
    {
        for (var i = 0; i < args.Count - 1; i++)
            if (args[i] == "--data-root") return Path.GetFullPath(args[i + 1]);
        var profilePath = Path.Combine(appDirectory, "folio-profile.json");
        if (!File.Exists(profilePath)) return null;
        using var profile = JsonDocument.Parse(File.ReadAllText(profilePath));
        return profile.RootElement.TryGetProperty("DataRoot", out var root) && root.ValueKind == JsonValueKind.String &&
               !string.IsNullOrWhiteSpace(root.GetString())
            ? Path.GetFullPath(root.GetString()!)
            : null;
    }

    /// <summary>Used by the uninstaller: the browser cache is disposable, the library is not touched.</summary>
    public static void DeleteWebViewCacheQuietly()
    {
        try { if (Directory.Exists(WebViewDataFolder)) Directory.Delete(WebViewDataFolder, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Creates the WebView2 folder, first deleting it when the user asked to clear the cache.</summary>
    public static string PrepareWebViewDataFolder()
    {
        var folder = WebViewDataFolder;
        try
        {
            if (File.Exists(ClearWebViewCacheMarker))
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                File.Delete(ClearWebViewCacheMarker);
            }
        }
        catch (IOException) { } // still in use by a lingering WebView2 process: try again next start
        catch (UnauthorizedAccessException) { }
        Directory.CreateDirectory(folder);
        return folder;
    }
}
