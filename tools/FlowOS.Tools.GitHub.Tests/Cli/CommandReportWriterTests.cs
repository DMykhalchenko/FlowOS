using System.Text.Json;
using FlowOS.Tools.GitHub.Cli.Report;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public sealed class CommandReportWriterTests
{
    [Fact]
    public async Task WriteAsync_WritesJsonFile_WithCorrectShape()
    {
        var path = Path.GetTempFileName();
        try
        {
            var writer = new CommandReportWriter("backlog sync", path);
            writer.SetProcessed(42);
            writer.AddError("sync failed", code: "SYNC_ERR", target: "#123");
            writer.AddWarning("slow response");

            await writer.WriteAsync(2);

            var json = await File.ReadAllTextAsync(path);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            Assert.Equal("backlog sync", root.GetProperty("command").GetString());
            Assert.Equal(42, root.GetProperty("processed").GetInt32());
            Assert.Equal(1, root.GetProperty("errors").GetInt32());
            Assert.Equal(1, root.GetProperty("warnings").GetInt32());
            Assert.Equal(2, root.GetProperty("exitCode").GetInt32());

            var findings = root.GetProperty("findings");
            Assert.Equal(2, findings.GetArrayLength());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task WriteAsync_DoesNothing_WhenOutputPathIsNull()
    {
        var writer = new CommandReportWriter("state export", null);
        writer.SetProcessed(5);

        // Must not throw.
        await writer.WriteAsync(0);
    }

    [Fact]
    public async Task WriteAsync_CreatesDirectory_WhenMissing()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "sub", "report.json");
        try
        {
            var writer = new CommandReportWriter("drift detect", path);
            await writer.WriteAsync(0);

            Assert.True(File.Exists(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
