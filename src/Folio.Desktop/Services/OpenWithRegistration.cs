using System.IO;
using Microsoft.Win32;

namespace Folio.Desktop.Services;

/// <summary>
/// Adds Folio to the "Open with" list for PDF files (current user only). Folio never becomes the default PDF app: the user
/// chooses that in Windows. The Microsoft Store build declares the same association in its manifest instead.
/// </summary>
public static class OpenWithRegistration
{
    public sealed record Entry(string SubKey, string? Name, string Value);

    public static IReadOnlyList<Entry> Entries(string exePath) =>
    [
        new(@"Software\Classes\Folio.PDF", null, "PDF document"),
        new(@"Software\Classes\Folio.PDF\DefaultIcon", null, $"{exePath},0"),
        new(@"Software\Classes\Folio.PDF\shell\open\command", null, $"\"{exePath}\" \"%1\""),
        new(@"Software\Classes\.pdf\OpenWithProgids", "Folio.PDF", ""),
        new(@"Software\Classes\Applications\Folio.Desktop.exe", "FriendlyAppName", "Folio"),
        new(@"Software\Classes\Applications\Folio.Desktop.exe\SupportedTypes", ".pdf", ""),
    ];

    /// <summary>Keys removed on uninstall; the .pdf list only loses Folio's own value.</summary>
    public static readonly string[] OwnedKeys = [@"Software\Classes\Folio.PDF", @"Software\Classes\Applications\Folio.Desktop.exe"];

    public static void Register(string exePath)
    {
        try
        {
            foreach (var entry in Entries(exePath))
            {
                using var key = Registry.CurrentUser.CreateSubKey(entry.SubKey);
                key.SetValue(entry.Name ?? "", entry.Value);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
    }

    public static void Unregister()
    {
        try
        {
            foreach (var key in OwnedKeys) Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            using var progIds = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids", writable: true);
            progIds?.DeleteValue("Folio.PDF", throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
    }
}
