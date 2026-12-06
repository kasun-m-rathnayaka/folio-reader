using Folio.Application.Common.Interfaces;

namespace Folio.UI.Services;

/// <summary>The web pages Settings → About opens. The app itself never sends anything: these open in the browser.</summary>
public static class AboutLinks
{
    public const string Repository = "https://github.com/kasun-m-rathnayaka/folio-reader";
    public const string Notices = Repository + "/blob/main/THIRD-PARTY-NOTICES.md";
    public const string Privacy = Repository + "/blob/main/docs/privacy.md";

    /// <summary>A new GitHub issue prefilled with the version and Windows build, never with library contents.</summary>
    public static string ReportProblem(AppInfo info)
    {
        var body = $"**What happened?**\n\n\n**What did you expect?**\n\n\n---\nFolio {info.Version} ({info.Channel})\n{info.Windows}\n";
        return $"{Repository}/issues/new?title={Uri.EscapeDataString("Problem: ")}&body={Uri.EscapeDataString(body)}";
    }
}
