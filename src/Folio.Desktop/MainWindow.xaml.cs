using System.IO;
using System.Windows;
using Folio.Application.Common.Interfaces;
using Microsoft.Web.WebView2.Core;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Folio.Desktop;

/// <summary>
/// Native WPF shell hosting BlazorWebView with virtual host streaming for pdf.js (ADR-005).
/// </summary>
public partial class MainWindow : Window
{
    private readonly Services.WindowCloseCoordinator _close;
    public MainWindow(IServiceProvider services, IFileStore fileStore, IAppPreferencesService preferences)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Services.WindowTheme.Apply(this, preferences.Current.DarkMode);

        // The WebView2 cache (HTTP, code and GPU caches) lives on the system drive under %LocalAppData%\Folio\WebView2,
        // not next to the executable, which may be read-only or on a slow, removable or network drive.
        var webViewData = Services.DesktopPaths.PrepareWebViewDataFolder();
        blazorWebView.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = webViewData;
        blazorWebView.Services = services;
        _close = new Services.WindowCloseCoordinator(this, async () =>
        {
            var session = (IReadingSessionLifetime?)services.GetService(typeof(IReadingSessionLifetime));
            if (session?.SaveBeforeClose is { } save) await save();
            await ((App)System.Windows.Application.Current).StopHostAsync();
        }, ex =>
        {
            ((ILogger<MainWindow>?)services.GetService(typeof(ILogger<MainWindow>)))?.LogError(ex, "Could not flush the reader before window close.");
            MessageBox.Show("Folio could not close cleanly. Your last saved position is kept. Please try closing again.", "Folio", MessageBoxButton.OK, MessageBoxImage.Warning);
        });
        Closed += (_, _) => _close.Dispose();

        blazorWebView.BlazorWebViewInitialized += async (sender, e) =>
        {
            try
            {
                // Virtual host mapping to managed books folder with Allow permissions (ADR-005)
                e.WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    Folio.Platform.Windows.VirtualHostBookUrlResolver.BooksHost,
                    fileStore.BooksDirectory,
                    CoreWebView2HostResourceAccessKind.Allow);
                e.WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    Folio.Platform.Windows.VirtualHostBookUrlResolver.CoversHost, fileStore.CoversDirectory, CoreWebView2HostResourceAccessKind.Allow); // Allow: the details tint reads cover pixels (D-012)
                e.WebView.CoreWebView2.NavigationStarting += (_, navigation) =>
                {
                    if (!Uri.TryCreate(navigation.Uri, UriKind.Absolute, out var uri) ||
                        (uri.Scheme != "https" || uri.Host != "0.0.0.1")) navigation.Cancel = true;
                };
                e.WebView.CoreWebView2.NewWindowRequested += (_, request) => request.Handled = true;
                e.WebView.CoreWebView2.WebMessageReceived += (_, message) =>
                {
                    try
                    {
                        using var payload = JsonDocument.Parse(message.WebMessageAsJson);
                        if (Services.WebMessageKinds.Is(payload.RootElement, "import-drop"))
                        {
                            var paths = message.AdditionalObjects.Select(item => item switch
                            {
                                CoreWebView2File file => file.Path,
                                CoreWebView2FileSystemHandle handle => handle.Path,
                                _ => null
                            }).Where(path => !string.IsNullOrWhiteSpace(path)).Cast<string>().ToArray();
                            ((Folio.Application.Books.ImportInbox)services.GetService(typeof(Folio.Application.Books.ImportInbox))!).Add(paths);
                        }
                        if (payload.RootElement.ValueKind == JsonValueKind.Object &&
                            payload.RootElement.TryGetProperty("kind", out var messageKind) && messageKind.GetString() == "theme-changed" &&
                            payload.RootElement.TryGetProperty("darkMode", out var darkMode) &&
                            darkMode.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        {
                            Services.WindowTheme.Apply(this, darkMode.GetBoolean());
                        }
                        if (Services.WebMessageKinds.Is(payload.RootElement, "ui-scale") &&
                            payload.RootElement.TryGetProperty("scale", out var scale) && scale.ValueKind == JsonValueKind.Number)
                        {
                            e.WebView.ZoomFactor = Math.Clamp(scale.GetDouble(), 0.5, 3.0);
                        }
                        if (payload.RootElement.ValueKind == JsonValueKind.Object &&
                            payload.RootElement.TryGetProperty("kind", out var kind) && kind.GetString() == "reader-error")
                        {
                            var logger = (ILogger<MainWindow>?)services.GetService(typeof(ILogger<MainWindow>));
                            logger?.LogError("Reader engine {Code}: {Detail}", payload.RootElement.GetProperty("code").GetString(), payload.RootElement.GetProperty("detail").GetString());
                        }
                    }
                    catch (JsonException) { }
                };
#if DEBUG
                // Script errors reach the log in development builds; Release skips the inspector's overhead.
                var receiver = e.WebView.CoreWebView2.GetDevToolsProtocolEventReceiver("Runtime.exceptionThrown");
                receiver.DevToolsProtocolEventReceived += (_, details) =>
                {
                    using var payload = JsonDocument.Parse(details.ParameterObjectAsJson);
                    var exception = payload.RootElement.GetProperty("exceptionDetails");
                    var description = exception.TryGetProperty("exception", out var value) && value.TryGetProperty("description", out var text) ? text.GetString() : exception.GetProperty("text").GetString();
                    ((ILogger<MainWindow>?)services.GetService(typeof(ILogger<MainWindow>)))?.LogError("WebView runtime error: {Description}", description);
                };
                await e.WebView.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
#endif

                // Touchpad pinch and Ctrl+wheel must not scale the whole window: the reader zooms the page itself and
                // Settings has a text-size option. A zoom saved in the profile by an earlier run is cleared too.
                e.WebView.CoreWebView2.Settings.IsZoomControlEnabled = false;
                e.WebView.CoreWebView2.Settings.IsPinchZoomEnabled = false;
                e.WebView.ZoomFactor = Folio.UI.Services.UiScale.Base; // the saved text-size preference arrives as a 'ui-scale' message

                e.WebView.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                e.WebView.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to configure WebView2 virtual host: {ex}");
            }
        };
    }
}
