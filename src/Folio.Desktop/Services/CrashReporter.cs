using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Folio.Desktop.Services;

/// <summary>
/// Last line of defence: an exception nobody handled is logged and explained instead of closing the window silently.
/// Nothing is sent anywhere; the details stay in the log folder and on the clipboard if the user chooses to copy them.
/// </summary>
public sealed class CrashReporter
{
    public const string WebView2DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";
    private readonly Func<ILogger?> _logger;
    private readonly string _logFolder;
    private int _showing;

    public CrashReporter(Func<ILogger?> logger, string logFolder) { _logger = logger; _logFolder = logFolder; }

    public void Attach(System.Windows.Application app)
    {
        app.DispatcherUnhandledException += (_, e) => { e.Handled = Report(e.Exception, recoverable: true); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString()), recoverable: false);
        TaskScheduler.UnobservedTaskException += (_, e) => { _logger()?.LogError(e.Exception, "Unobserved task exception."); e.SetObserved(); };
    }

    public static bool IsMissingWebView2(Exception exception) => exception is WebView2RuntimeNotFoundException ||
        (exception.InnerException is { } inner && IsMissingWebView2(inner));

    /// <summary>True when the app can carry on (the exception is contained to one operation).</summary>
    private bool Report(Exception exception, bool recoverable)
    {
        _logger()?.LogCritical(exception, "Unhandled exception.");
        if (IsMissingWebView2(exception)) { ShowMissingWebView2(); Environment.Exit(2); return false; }
        if (Interlocked.Exchange(ref _showing, 1) == 1) return recoverable;
        try
        {
            var details = new StringBuilder().AppendLine($"Folio {typeof(CrashReporter).Assembly.GetName().Version}").AppendLine(exception.ToString()).ToString();
            var text = recoverable
                ? "Folio hit a problem, but your library and PDFs are safe. You can keep working; if it happens again, restart Folio."
                : "Folio hit a problem and has to close. Your library and PDFs are safe.";
            var answer = MessageBox.Show(text + "\n\nOpen the log folder?", "Folio", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.Yes) OpenFolder(_logFolder);
            else try { Clipboard.SetText(details); } catch (System.Runtime.InteropServices.ExternalException) { }
        }
        finally { Interlocked.Exchange(ref _showing, 0); }
        return recoverable;
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
    }

    public static void ShowMissingWebView2()
    {
        var answer = MessageBox.Show(
            "Folio needs the Microsoft Edge WebView2 Runtime, which is not installed on this PC.\n\nOpen the download page?",
            "Folio", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (answer == MessageBoxResult.Yes) Process.Start(new ProcessStartInfo(WebView2DownloadUrl) { UseShellExecute = true });
    }
}
