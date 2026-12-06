using Folio.Desktop.Services;
using Microsoft.Web.WebView2.Core;

namespace Folio.Desktop.Tests;

public class CrashReporterTests
{
    [Fact]
    public void MissingWebView2_IsRecognisedEvenWhenWrapped()
    {
        var missing = new WebView2RuntimeNotFoundException("missing");
        Assert.True(CrashReporter.IsMissingWebView2(missing));
        Assert.True(CrashReporter.IsMissingWebView2(new InvalidOperationException("outer", new InvalidOperationException("middle", missing))));
        Assert.False(CrashReporter.IsMissingWebView2(new InvalidOperationException("other")));
    }
}
