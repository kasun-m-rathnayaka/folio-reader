using System.IO;
using Folio.Desktop.Services;

namespace Folio.Desktop.Tests;

public class DesktopPathsTests
{
    [Fact]
    public void WebViewCache_IsUnderLocalAppData_NotNextToTheExecutable()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(Path.Combine(localAppData, "Folio", "WebView2"), DesktopPaths.WebViewDataFolder);
        Assert.False(DesktopPaths.WebViewDataFolder.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DataRoot_ComesFromTheCommandLineFirst_ThenTheProfile_ThenTheDefault()
    {
        var app = Path.Combine(Path.GetTempPath(), "FolioPaths_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(app);
        try
        {
            Assert.Null(DesktopPaths.ResolveDataRoot([], app));
            File.WriteAllText(Path.Combine(app, "folio-profile.json"), """{"DataRoot":"D:/Folio-Test"}""");
            Assert.Equal(Path.GetFullPath("D:/Folio-Test"), DesktopPaths.ResolveDataRoot([], app));
            Assert.Equal(Path.GetFullPath(@"E:\Lib"), DesktopPaths.ResolveDataRoot(["--data-root", @"E:\Lib"], app));
            // Moving the library never moves the browser cache off the system drive.
            Assert.Equal(Path.Combine(DesktopPaths.LocalAppDataRoot, "WebView2"), DesktopPaths.WebViewDataFolder);
        }
        finally { Directory.Delete(app, true); }
    }

    [Fact]
    public void ClearCacheMarker_IsBesideTheCache() =>
        Assert.Equal(DesktopPaths.LocalAppDataRoot, Path.GetDirectoryName(DesktopPaths.ClearWebViewCacheMarker));
}

public class PackageIdentityTests
{
    [Fact]
    public void OutsideTheStore_FolioIsNotPackaged_AndKeepsItsDataUnderLocalAppData()
    {
        Assert.False(PackageIdentity.IsPackaged);
        Assert.Null(PackageIdentity.LocalStateFolder);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DesktopPaths.LocalAppDataRoot);
    }
}
