namespace Folio.Desktop.Services;

/// <summary>Whether this copy was installed by the website download (Velopack).</summary>
internal static class VelopackInstall
{
    public static bool IsInstalled { get; } = Check();

    private static bool Check()
    {
        try { return new Velopack.UpdateManager(new Velopack.Sources.GithubSource(VelopackUpdateService.ReleasesUrl, null, false)).IsInstalled; }
        catch (Exception) { return false; }
    }
}
