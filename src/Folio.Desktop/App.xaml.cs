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

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { await StartAsync(e); }
        catch (Exception ex)
        {
            _host?.Services.GetService<ILogger<App>>()?.LogError(ex, "Folio could not open the library.");
            MessageBox.Show($"Folio could not open the library.\n\n{ex.Message}\n\nYour PDFs have not been changed.", "Folio", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async Task StartAsync(StartupEventArgs e)
    {

        var dataRoot = Services.DesktopPaths.ResolveDataRoot(e.Args, AppContext.BaseDirectory);
        var logDirectory = System.IO.Path.Combine(dataRoot ?? Services.DesktopPaths.LocalAppDataRoot, "logs");
        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging => logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning)
                .AddProvider(new LocalFileLoggerProvider(logDirectory)))
            .ConfigureServices((context, services) =>
            {
                services.AddWpfBlazorWebView();
#if DEBUG
                services.AddBlazorWebViewDeveloperTools();
#endif
                services.AddFolioInfrastructure(options => options.RootDirectory = dataRoot);
                services.AddFolioWindowsPlatform();
                services.AddFolioApplication();
                services.AddFolioUI();
                services.AddSingleton<IFilePickerService, Folio.Desktop.Services.WpfFilePickerService>();
                services.AddSingleton<ILibraryBackupService, Folio.Infrastructure.Backup.LibraryBackupService>();
                services.AddSingleton<IAppFoldersService, Folio.Desktop.Services.AppFoldersService>();
                services.AddSingleton<IExternalLinkService, Folio.Desktop.Services.ExternalLinkService>();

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

        // File arguments support opening/importing PDFs and isolated verification profiles.
        var pdfPaths = e.Args.Where(arg => arg.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(arg)).ToArray();
        if (pdfPaths.Length > 0)
        {
            await Task.Run(async () =>
            {
                using var scope = host.Services.CreateScope();
                var importer = scope.ServiceProvider.GetRequiredService<Folio.Application.Books.IBookImportService>();
                await importer.ImportFilesAsync(pdfPaths);
            });
        }

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    internal async Task StopHostAsync()
    {
        if (_host != null) await _host.StopAsync(TimeSpan.FromSeconds(3));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
