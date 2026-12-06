using System.Reflection;
using System.Runtime.InteropServices;
using Folio.Application.Common.Interfaces;

namespace Folio.Desktop.Services;

public sealed class AppInfoService : IAppInfoService
{
    public AppInfoService() => Current = new AppInfo(ReadVersion(), DetectChannel(PackageIdentity.IsPackaged, VelopackInstall.IsInstalled), RuntimeInformation.OSDescription);

    public AppInfo Current { get; }

    public static DistributionChannel DetectChannel(bool packaged, bool velopackInstall) =>
        packaged ? DistributionChannel.MicrosoftStore : velopackInstall ? DistributionChannel.DirectDownload : DistributionChannel.Development;

    /// <summary>"1.2.3" from the informational version, without build metadata ("1.2.3+abc123").</summary>
    public static string CleanVersion(string? informational, Version? fallback)
    {
        var text = informational?.Split('+')[0].Trim();
        return !string.IsNullOrEmpty(text) ? text : fallback is null ? "0.0.0" : $"{fallback.Major}.{fallback.Minor}.{Math.Max(0, fallback.Build)}";
    }

    private static string ReadVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(AppInfoService).Assembly;
        return CleanVersion(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion, assembly.GetName().Version);
    }
}
