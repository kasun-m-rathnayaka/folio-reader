using System.Windows;
using Folio.Application;
using Folio.Application.Common.Interfaces;
using Folio.Infrastructure;
using Folio.Platform.Windows;
using Folio.UI;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Folio.Infrastructure.Logging;

namespace Folio.Desktop;

/// <summary>
/// Main application entry point orchestrating Generic Host, DI composition, and database migrations.
/// </summary>
public partial class App : System.Windows.Application
{
    private IHost? _host;
    private Services.SingleInstance? _instance;
    private MainWindow? _window;
    private readonly TaskCompletionSource _windowReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { await StartAsync(e); }
        catch (Exception ex)
        {
            if (Services.CrashReporter.IsMissingWebView2(ex)) { Services.CrashReporter.ShowMissingWebView2(); Shutdown(2); return; }
            _host?.Services.GetService<ILogger<App>>()?.LogError(ex, "Folio could not open the library.");
            MessageBox.Show($"Folio could not open the library.\n\n{ex.Message}\n\nYour PDFs have not been changed.", "Folio", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async Task StartAsync(StartupEventArgs e)
    {
        var dataRoot = Services.DesktopPaths.ResolveDataRoot(e.Args, AppContext.BaseDirectory);
        var libraryRoot = dataRoot ?? Services.DesktopPaths.LocalAppDataRoot;
        var logDirectory = System.IO.Path.Combine(libraryRoot, "logs");
        new Services.CrashReporter(() => _host?.Services.GetService<ILogger<App>>(), logDirectory).Attach(this);

        // File arguments support opening/importing PDFs and isolated verification profiles.
        var pdfPaths = e.Args.Where(arg => arg.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(arg))
            .Select(System.IO.Path.GetFullPath).ToArray();

        // One Folio per library: a second launch hands its PDFs to the running window and exits.
        var instanceName = Services.SingleInstance.NameFor(libraryRoot);
        _instance = Services.SingleInstance.TryAcquire(instanceName);
        if (_instance is null)
        {
            await Services.SingleInstance.SendAsync(instanceName, pdfPaths, TimeSpan.FromSeconds(10));
            Shutdown(0);
            return;
        }
        _instance.Listen(paths => Dispatcher.InvokeAsync(async () =>
        {
            await _windowReady.Task;
            if (paths.Count > 0) _host?.Services.GetService<Folio.Application.Books.ImportInbox>()?.Add(paths);
            BringToFront();
        }));

        // Without the WebView2 runtime nothing can be shown: say so, with the download link, instead of failing silently.
        Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(); // throws when the runtime is missing

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging => logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning)
                .AddProvider(new LocalFileLoggerProvider(logDirectory)))
            .ConfigureServices((context, services) =>
            {
                services.AddWpfBlazorWebView();
#if DEBUG
                services.AddBlazorWebViewDeveloperTools();
#endif
                services.AddFolioInfrastructure(options => options.RootDirectory = libraryRoot);
                services.AddFolioWindowsPlatform();
                services.AddFolioApplication();
                services.AddFolioUI();
                services.AddSingleton<IFilePickerService, Folio.Desktop.Services.WpfFilePickerService>();
                services.AddSingleton<ILibraryBackupService, Folio.Infrastructure.Backup.LibraryBackupService>();
                services.AddSingleton<IAppFoldersService, Folio.Desktop.Services.AppFoldersService>();
                services.AddSingleton<IExternalLinkService, Folio.Desktop.Services.ExternalLinkService>();
                services.AddSingleton<IAppInfoService, Folio.Desktop.Services.AppInfoService>();
                services.AddSingleton<Folio.Desktop.Services.VelopackUpdateService>();
                services.AddSingleton<IAppUpdateService>(sp => sp.GetRequiredService<Folio.Desktop.Services.VelopackUpdateService>());
                services.AddHostedService(sp => sp.GetRequiredService<Folio.Desktop.Services.VelopackUpdateService>());

                services.AddSingleton<MainWindow>();
            })
            .Build();

        // SQLite runs synchronously even through its async APIs: keep migrations and host start-up off the UI thread.
        // Workers may query Jobs immediately, so schema upgrades must finish first.
        var host = _host;
        await Task.Run(async () =>
        {
            await host.Services.GetRequiredService<IDatabaseSetup>().InitializeAsync();
            await host.StartAsync();
        });

        if (pdfPaths.Length > 0)
        {
            await Task.Run(async () =>
            {
                using var scope = host.Services.CreateScope();
                var importer = scope.ServiceProvider.GetRequiredService<Folio.Application.Books.IBookImportService>();
                await importer.ImportFilesAsync(pdfPaths);
            });
        }

        _window = _host.Services.GetRequiredService<MainWindow>();
        _window.Show();
        _windowReady.TrySetResult();
    }

    private void BringToFront()
    {
        if (_window is null) return;
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        _window.Topmost = true; // Windows only raises a window for the foreground process: pulse Topmost to bring it forward
        _window.Topmost = false;
    }

    internal async Task StopHostAsync()
    {
        if (_host != null) await _host.StopAsync(TimeSpan.FromSeconds(3));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        _host?.Dispose();
        base.OnExit(e);
    }
}
