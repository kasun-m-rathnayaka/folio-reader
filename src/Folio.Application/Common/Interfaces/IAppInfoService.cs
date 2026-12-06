namespace Folio.Application.Common.Interfaces;

/// <summary>How this copy of Folio was installed. Updates work differently in each.</summary>
public enum DistributionChannel
{
    /// <summary>Run from a build folder or the IDE: no updates.</summary>
    Development,
    /// <summary>Installed from the website download; Folio updates itself.</summary>
    DirectDownload,
    /// <summary>Installed from the Microsoft Store; the Store updates it.</summary>
    MicrosoftStore,
}

/// <summary>What Settings → About shows. Nothing here is sent anywhere.</summary>
public sealed record AppInfo(string Version, DistributionChannel Channel, string Windows);

public interface IAppInfoService
{
    AppInfo Current { get; }
}
