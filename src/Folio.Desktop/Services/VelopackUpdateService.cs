using Folio.Application.Common.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace Folio.Desktop.Services;

/// <summary>
/// Direct-download updates through Velopack and the public GitHub releases of this repository. Without an installed copy
/// (development runs, the Microsoft Store package) it reports <see cref="UpdateState.Unavailable"/> and does nothing.
/// </summary>
public sealed class VelopackUpdateService : BackgroundService, IAppUpdateService
{
    public const string ReleasesUrl = "https://github.com/kasun-m-rathnayaka/folio-reader";

    private readonly UpdateManager? _manager;
    private readonly IAppPreferencesService _preferences;
    private readonly ILogger<VelopackUpdateService> _log;
    private readonly SemaphoreSlim _busy = new(1, 1);
    private UpdateInfo? _pending;

    public VelopackUpdateService(IAppPreferencesService preferences, ILogger<VelopackUpdateService> log)
    {
        _preferences = preferences; _log = log;
        try
        {
            var manager = new UpdateManager(new GithubSource(ReleasesUrl, accessToken: null, prerelease: false));
            if (manager.IsInstalled) _manager = manager;
        }
        catch (Exception ex) { _log.LogWarning(ex, "Updates are not available."); }
        Status = new UpdateStatus(_manager is null ? UpdateState.Unavailable : UpdateState.Idle);
    }

    public UpdateStatus Status { get; private set; }
    public event Action? Changed;

    public async Task CheckNowAsync(CancellationToken cancellationToken = default)
    {
        if (_manager is null) return;
        if (!await _busy.WaitAsync(0, CancellationToken.None)) return;
        try
        {
            if (Status.State == UpdateState.Ready) return;
            Set(UpdateState.Checking);
            var update = await _manager.CheckForUpdatesAsync();
            if (update is null) { Set(UpdateState.UpToDate); return; }
            var version = update.TargetFullRelease.Version.ToString();
            Set(UpdateState.Downloading, version);
            await _manager.DownloadUpdatesAsync(update, cancelToken: cancellationToken);
            _pending = update;
            Set(UpdateState.Ready, version);
        }
        catch (OperationCanceledException) { Set(UpdateState.Idle); }
        catch (Exception ex)
        {
            // Offline, rate-limited or a broken release: say nothing alarming, try again later.
            _log.LogInformation(ex, "Update check failed.");
            Set(UpdateState.Failed, message: "Folio could not check for updates. It will try again later.");
        }
        finally { _busy.Release(); }
    }

    public void RestartToUpdate()
    {
        if (_manager is null || _pending is null) return;
        _manager.ApplyUpdatesAndRestart(_pending);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_manager is null) return;
        try
        {
            await Task.Delay(UpdatePolicy.StartupDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                if (UpdatePolicy.ShouldCheckAutomatically(_preferences.Current.AutoUpdate, Status.State)) await CheckNowAsync(stoppingToken);
                await Task.Delay(UpdatePolicy.Interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Set(UpdateState state, string? version = null, string? message = null)
    {
        Status = new UpdateStatus(state, version, message);
        Changed?.Invoke();
    }
}
