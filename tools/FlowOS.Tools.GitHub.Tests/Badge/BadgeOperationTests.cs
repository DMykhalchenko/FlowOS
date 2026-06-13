using FlowOS.Tools.GitHub.Badge;
using FlowOS.Tools.GitHub.Cli.Commands;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Tests.Badge;

public sealed class BadgeOperationTests
{
    // --- CoverageBadge color thresholds ---

    [Theory]
    [InlineData(1.000, "brightgreen")]   // 100% — above 90
    [InlineData(0.900, "brightgreen")]   // exactly 90%
    [InlineData(0.899, "yellowgreen")]   // just below 90
    [InlineData(0.750, "yellowgreen")]   // exactly 75%
    [InlineData(0.749, "yellow")]        // just below 75
    [InlineData(0.500, "yellow")]        // exactly 50%
    [InlineData(0.499, "red")]           // just below 50
    [InlineData(0.000, "red")]           // 0%
    public void CoverageBadge_AppliesCorrectColor(double lineRate, string expectedColor)
    {
        var badge = BadgeOperation.CoverageBadge(lineRate);

        Assert.Equal(1, badge.SchemaVersion);
        Assert.Equal("coverage", badge.Label);
        Assert.Equal(expectedColor, badge.Color);
        Assert.Null(badge.IsError);
    }

    [Theory]
    [InlineData(0.842, "84.2%")]
    [InlineData(1.000, "100.0%")]
    [InlineData(0.000, "0.0%")]
    public void CoverageBadge_FormatsMessageAsPercent(double lineRate, string expectedMessage)
    {
        var badge = BadgeOperation.CoverageBadge(lineRate);

        Assert.Equal(expectedMessage, badge.Message);
    }

    // --- MilestoneBadge ---

    [Theory]
    [InlineData("M5 - Practitioner Platform", 0, 21, "0 / 21 closed")]
    [InlineData("M5 - Practitioner Platform", 21, 21, "21 / 21 closed")]
    [InlineData("M5 - Practitioner Platform", 12, 21, "12 / 21 closed")]
    public void MilestoneBadge_FormatsMessage(string title, int closed, int total, string expectedMessage)
    {
        var badge = BadgeOperation.MilestoneBadge(title, closed, total);

        Assert.Equal(1, badge.SchemaVersion);
        Assert.Equal($"{title} progress", badge.Label);
        Assert.Equal(expectedMessage, badge.Message);
        Assert.Equal("blue", badge.Color);
        Assert.Null(badge.IsError);
    }

    // --- FallbackBadge ---

    [Fact]
    public void FallbackBadge_HasIsErrorTrue()
    {
        var badge = BadgeOperation.FallbackBadge();

        Assert.Equal("milestone", badge.Label);
        Assert.Equal("unknown", badge.Message);
        Assert.Equal("lightgrey", badge.Color);
        Assert.True(badge.IsError);
    }

    // --- JSON serialization ---

    [Fact]
    public void Serialize_OutputsCamelCaseJson()
    {
        var badge = BadgeOperation.CoverageBadge(0.842);
        var json = BadgeOperation.Serialize(badge);

        Assert.Contains("\"schemaVersion\":1", json);
        Assert.Contains("\"label\":\"coverage\"", json);
        Assert.Contains("\"message\":\"84.2%\"", json);
        Assert.Contains("\"color\":\"yellowgreen\"", json);
        Assert.DoesNotContain("isError", json);   // omitted when null
    }

    [Fact]
    public void Serialize_IncludesIsErrorWhenTrue()
    {
        var badge = BadgeOperation.FallbackBadge();
        var json = BadgeOperation.Serialize(badge);

        Assert.Contains("\"isError\":true", json);
    }

    // --- BadgeMilestoneCommand.BuildBadge (file-based logic) ---

    [Fact]
    public void BuildBadge_ReturnsFallback_WhenFileAbsent()
    {
        var badge = BadgeMilestoneCommand.BuildBadge(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json"));

        Assert.True(badge.IsError);
    }

    [Fact]
    public void BuildBadge_ReturnsFallback_WhenFileIsCorruptJson()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "not-json{{{{");
            var badge = BadgeMilestoneCommand.BuildBadge(path);
            Assert.True(badge.IsError);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BuildBadge_ReturnsFallback_WhenStateIsStale()
    {
        var snapshot = BuildSnapshot(
            exportedAt: DateTimeOffset.UtcNow.AddHours(-49).ToString("O"),
            milestones: [new FlowOSGitHubMilestoneSnapshot { Title = "M5", State = "open" }],
            issues: []);

        var path = WriteTempSnapshot(snapshot);
        try
        {
            var badge = BadgeMilestoneCommand.BuildBadge(path);
            Assert.True(badge.IsError);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BuildBadge_ReturnsFallback_WhenNoOpenMilestone()
    {
        var snapshot = BuildSnapshot(
            exportedAt: DateTimeOffset.UtcNow.ToString("O"),
            milestones: [new FlowOSGitHubMilestoneSnapshot { Title = "M4", State = "closed" }],
            issues: []);

        var path = WriteTempSnapshot(snapshot);
        try
        {
            var badge = BadgeMilestoneCommand.BuildBadge(path);
            Assert.True(badge.IsError);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BuildBadge_CountsClosedAndTotal_ForActiveMilestone()
    {
        var snapshot = BuildSnapshot(
            exportedAt: DateTimeOffset.UtcNow.ToString("O"),
            milestones: [new FlowOSGitHubMilestoneSnapshot { Title = "M5 - Practitioner Platform", State = "open" }],
            issues:
            [
                new FlowOSGitHubIssueSnapshot { Number = 1, Milestone = "M5 - Practitioner Platform", State = "closed" },
                new FlowOSGitHubIssueSnapshot { Number = 2, Milestone = "M5 - Practitioner Platform", State = "closed" },
                new FlowOSGitHubIssueSnapshot { Number = 3, Milestone = "M5 - Practitioner Platform", State = "open" },
                new FlowOSGitHubIssueSnapshot { Number = 4, Milestone = "other",                       State = "closed" },
            ]);

        var path = WriteTempSnapshot(snapshot);
        try
        {
            var badge = BadgeMilestoneCommand.BuildBadge(path);

            Assert.Equal("M5 - Practitioner Platform progress", badge.Label);
            Assert.Equal("2 / 3 closed", badge.Message);
            Assert.Equal("blue", badge.Color);
            Assert.Null(badge.IsError);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BuildBadge_SelectsLowestAlphabeticalOpenMilestone()
    {
        var snapshot = BuildSnapshot(
            exportedAt: DateTimeOffset.UtcNow.ToString("O"),
            milestones:
            [
                new FlowOSGitHubMilestoneSnapshot { Title = "M5 - Practitioner Platform", State = "open" },
                new FlowOSGitHubMilestoneSnapshot { Title = "M4 - SaaS Hardening",        State = "open" },
            ],
            issues: []);

        var path = WriteTempSnapshot(snapshot);
        try
        {
            var badge = BadgeMilestoneCommand.BuildBadge(path);
            Assert.StartsWith("M4 - SaaS Hardening", badge.Label);
        }
        finally { File.Delete(path); }
    }

    // --- Helpers ---

    private static FlowOSGitHubStateSnapshot BuildSnapshot(
        string exportedAt,
        IReadOnlyList<FlowOSGitHubMilestoneSnapshot> milestones,
        IReadOnlyList<FlowOSGitHubIssueSnapshot> issues)
        => new()
        {
            ExportedAt = exportedAt,
            Owner = "test",
            Repository = "test",
            Milestones = milestones,
            Issues = issues,
        };

    private static string WriteTempSnapshot(FlowOSGitHubStateSnapshot snapshot)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(snapshot,
            new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
        return path;
    }
}
