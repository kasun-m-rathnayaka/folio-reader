namespace Folio.Application.Common.Interfaces;

public enum UpdateState
{
    /// <summary>Not available here: development runs and the Microsoft Store build (the Store updates Folio).</summary>
    Unavailable,
    Idle,
    Checking,
    Downloading,
    /// <summary>The new version is downloaded; restarting Folio installs it.</summary>
    Ready,
    UpToDate,
    Failed,
}

public sealed record UpdateStatus(UpdateState State, string? Version = null, string? Message = null);

/// <summary>
/// Updates for the direct-download build. The only network request Folio makes is the check against its GitHub releases;
/// it can be switched off with <see cref="AppPreferences.AutoUpdate"/>.
/// </summary>
public interface IAppUpdateService
{
    UpdateStatus Status { get; }
    event Action? Changed;
    /// <summary>Checks and, if there is a newer version, downloads it in the background. Never throws.</summary>
    Task CheckNowAsync(CancellationToken cancellationToken = default);
    /// <summary>Installs the downloaded update and starts Folio again.</summary>
    void RestartToUpdate();
}

public static class UpdatePolicy
{
    public static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    /// <summary>Automatic checks run only when the user allows them, and not again while one is running or an update waits.</summary>
    public static bool ShouldCheckAutomatically(bool autoUpdate, UpdateState state) =>
        autoUpdate && state is UpdateState.Idle or UpdateState.UpToDate or UpdateState.Failed;
}
