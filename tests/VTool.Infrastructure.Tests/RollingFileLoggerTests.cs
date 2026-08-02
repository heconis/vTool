using VTool.Infrastructure.Diagnostics;

namespace VTool.Infrastructure.Tests;

public sealed class RollingFileLoggerTests
{
    [Fact]
    public void Logger_RotatesAndRetainsConfiguredFileCount()
    {
        using var temporary = new TemporaryDirectory();
        using (var logger = new RollingFileLogger(
            temporary.Path,
            retainedFiles: 2,
            maximumFileBytes: 80))
        {
            for (var index = 0; index < 10; index++)
            {
                logger.Information("test.event", $"message-{index}-with-enough-text-to-rotate");
            }
        }

        Assert.InRange(Directory.EnumerateFiles(temporary.Path, "vtool-*.log").Count(), 1, 2);
    }

    [Fact]
    public void Logger_RemovesLineBreaksFromMessage()
    {
        using var temporary = new TemporaryDirectory();
        using (var logger = new RollingFileLogger(temporary.Path))
        {
            logger.Warning("test.event", "first\r\nsecond");
        }

        var log = File.ReadAllText(Assert.Single(Directory.EnumerateFiles(temporary.Path, "vtool-*.log")));
        Assert.Contains("first  second", log, StringComparison.Ordinal);
        Assert.DoesNotContain("first\r\nsecond", log, StringComparison.Ordinal);
    }
}
