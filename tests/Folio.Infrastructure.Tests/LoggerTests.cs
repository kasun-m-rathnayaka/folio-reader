using Folio.Infrastructure.Logging;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Tests;

public class LoggerTests
{
    [Fact]
    public void Records_AreWrittenInTheBackground_AndFlushedOnDispose()
    {
        var directory = Path.Combine(Path.GetTempPath(), "FolioLogs_" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var provider = new LocalFileLoggerProvider(directory))
            {
                var logger = provider.CreateLogger("Test");
                for (var i = 0; i < 50; i++) logger.LogInformation("Line {Index}", i);
                logger.LogDebug("Below the threshold");
            }
            var lines = File.ReadAllLines(Path.Combine(directory, "folio.jsonl"));
            Assert.Equal(50, lines.Length);
            Assert.Contains("Line 49", lines[^1]);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
