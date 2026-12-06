using Folio.Desktop.Services;
using Velopack;

namespace Folio.Desktop;

public static class Program
{
    /// <summary>
    /// Velopack must run first: the installer and updater start Folio with special arguments (after install, before
    /// uninstall...) and expect it to do its small job and exit before any window opens.
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => OpenWithRegistration.Register(Environment.ProcessPath!))
            .OnAfterUpdateFastCallback(_ => OpenWithRegistration.Register(Environment.ProcessPath!))
            .OnBeforeUninstallFastCallback(_ => { OpenWithRegistration.Unregister(); DesktopPaths.DeleteWebViewCacheQuietly(); })
            .Run();

        new App().Run();
    }
}
