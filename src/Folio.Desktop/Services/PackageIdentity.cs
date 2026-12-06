using System.Runtime.InteropServices;
using System.Text;

namespace Folio.Desktop.Services;

/// <summary>Whether Folio runs from the Microsoft Store package, and where that package keeps its data.</summary>
public static class PackageIdentity
{
    private const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE

    public static bool IsPackaged { get; } = Detect();

    /// <summary>
    /// The package's own LocalState folder, on the system drive. Using it explicitly (rather than relying on Windows redirecting
    /// %LocalAppData%) keeps the paths shown in Settings and opened in Explorer the real ones.
    /// </summary>
    public static string? LocalStateFolder
    {
        get
        {
            if (!IsPackaged) return null;
            try { return Windows.Storage.ApplicationData.Current.LocalFolder.Path; }
            catch (Exception) { return null; }
        }
    }

    private static bool Detect()
    {
        try
        {
            uint length = 0;
            return GetCurrentPackageFullName(ref length, null) != NoPackage;
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);
}
