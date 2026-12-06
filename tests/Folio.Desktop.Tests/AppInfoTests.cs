using Folio.Application.Common.Interfaces;
using Folio.UI.Services;

namespace Folio.Desktop.Tests;

public class AppInfoTests
{
    [Fact]
    public void ReportLink_CarriesOnlyVersionChannelAndWindows()
    {
        var url = AboutLinks.ReportProblem(new AppInfo("1.2.3", DistributionChannel.MicrosoftStore, "Microsoft Windows 10.0.26100"));
        Assert.StartsWith(AboutLinks.Repository + "/issues/new?", url);
        var decoded = Uri.UnescapeDataString(url);
        Assert.Contains("Folio 1.2.3 (MicrosoftStore)", decoded);
        Assert.Contains("Microsoft Windows 10.0.26100", decoded);
        Assert.True(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https");
    }
}

public class ChannelDetectionTests
{
    [Theory]
    [InlineData(true, false, DistributionChannel.MicrosoftStore)]
    [InlineData(true, true, DistributionChannel.MicrosoftStore)]
    [InlineData(false, true, DistributionChannel.DirectDownload)]
    [InlineData(false, false, DistributionChannel.Development)]
    public void Channel_FollowsHowFolioWasInstalled(bool packaged, bool velopack, DistributionChannel expected) =>
        Assert.Equal(expected, Folio.Desktop.Services.AppInfoService.DetectChannel(packaged, velopack));

    [Theory]
    [InlineData("1.2.3+abc123", "1.2.3")]
    [InlineData("1.2.3-beta.1", "1.2.3-beta.1")]
    [InlineData("", "0.2.0")]
    [InlineData(null, "0.2.0")]
    public void Version_DropsBuildMetadata(string? informational, string expected) =>
        Assert.Equal(expected, Folio.Desktop.Services.AppInfoService.CleanVersion(informational, new Version(0, 2, 0, 0)));
}

public class OpenWithRegistrationTests
{
    [Fact]
    public void Entries_AddFolioToOpenWith_WithoutTakingOverTheDefault()
    {
        var entries = Folio.Desktop.Services.OpenWithRegistration.Entries(@"C:\Users\x\AppData\Local\FolioReader\current\Folio.Desktop.exe");
        Assert.Contains(entries, e => e.SubKey == @"Software\Classes\.pdf\OpenWithProgids" && e.Name == "Folio.PDF");
        Assert.Contains(entries, e => e.SubKey.EndsWith(@"shell\open\command") && e.Value.EndsWith("\"%1\""));
        // Nothing sets the .pdf default value or a UserChoice: Windows keeps asking the user what to use.
        Assert.DoesNotContain(entries, e => e.SubKey == @"Software\Classes\.pdf" && e.Name is null);
        Assert.All(entries, e => Assert.StartsWith(@"Software\Classes\", e.SubKey));
    }
}
