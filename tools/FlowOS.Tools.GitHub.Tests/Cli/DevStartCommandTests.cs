using FlowOS.Tools.GitHub.Cli.Commands;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public sealed class DevStartCommandTests
{
    // ── Slugify ──────────────────────────────────────────────────────────────

    [Fact]
    public void Slugify_PlainTitle_ReturnsHyphenatedLowercase()
    {
        var result = DevStartCommand.Slugify("Local deployment baseline");
        Assert.Equal("local-deployment-baseline", result);
    }

    [Fact]
    public void Slugify_BracketPrefixTitle_DoesNotThrow()
    {
        var result = DevStartCommand.Slugify("[Feature][M0] Local deployment baseline");
        Assert.Equal("feature-m0-local-deployment-baseline", result);
    }

    [Fact]
    public void Slugify_SlugShorterThanOriginal_DoesNotThrow()
    {
        // Original: 39 chars; slug after processing: 37 chars — was throwing before fix.
        var title = "[Feature][M0] Local deployment baseline";
        var slug = DevStartCommand.Slugify(title);
        Assert.True(slug.Length <= 50);
        Assert.DoesNotContain('[', slug);
        Assert.DoesNotContain(']', slug);
    }

    [Fact]
    public void Slugify_LongTitle_TruncatesAt50Chars()
    {
        var title = new string('a', 80);
        var result = DevStartCommand.Slugify(title);
        Assert.Equal(50, result.Length);
    }

    [Fact]
    public void Slugify_LeadingAndTrailingSpecialChars_TrimsHyphens()
    {
        var result = DevStartCommand.Slugify("[Task] Fix it");
        Assert.False(result.StartsWith('-'), "slug must not start with a hyphen");
        Assert.False(result.EndsWith('-'), "slug must not end with a hyphen");
    }

    // ── StripIssueTypePrefix ─────────────────────────────────────────────────

    [Theory]
    [InlineData("[Epic] Platform Foundation", "Platform Foundation")]
    [InlineData("[Feature] Add booking", "Add booking")]
    [InlineData("[Task] Update config", "Update config")]
    [InlineData("[Bug] Crash on start", "Crash on start")]
    [InlineData("[Chore] Bump deps", "Bump deps")]
    public void StripIssueTypePrefix_KnownPrefixes_Stripped(string input, string expected)
    {
        Assert.Equal(expected, DevStartCommand.StripIssueTypePrefix(input));
    }

    [Fact]
    public void StripIssueTypePrefix_UnknownPrefix_ReturnedAsIs()
    {
        Assert.Equal("[Feature][M0] Title", DevStartCommand.StripIssueTypePrefix("[Feature][M0] Title"));
    }

    // ── BuildBranchName ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("type:feature", "feat")]
    [InlineData("type:bug", "fix")]
    [InlineData("type:epic", "epic")]
    [InlineData("type:chore", "chore")]
    [InlineData("type:task", "task")]
    [InlineData(null, "task")]
    public void BuildBranchName_LabelDeterminesPrefix(string? label, string expectedPrefix)
    {
        var labels = label is null
            ? Array.Empty<GitHubLabelInfo>()
            : new[] { new GitHubLabelInfo(label, "000000", null) };

        var issue = MakeIssue(42, "Fix the thing", labels);
        var branch = DevStartCommand.BuildBranchName(issue);

        Assert.StartsWith($"{expectedPrefix}/", branch);
        Assert.EndsWith("-42", branch);
    }

    [Fact]
    public void BuildBranchName_BracketTitle_ProducesValidBranch()
    {
        var issue = MakeIssue(267, "[Feature][M0] Local deployment baseline",
            new[] { new GitHubLabelInfo("type:feature", "000000", null) });

        var branch = DevStartCommand.BuildBranchName(issue);

        Assert.Equal("feat/feature-m0-local-deployment-baseline-267", branch);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static GitHubIssueDetails MakeIssue(int number, string title, IReadOnlyList<GitHubLabelInfo> labels) =>
        new(
            number,
            new GitHubNodeId("fake-node"),
            title,
            Body: string.Empty,
            State: "open",
            labels,
            Milestone: null,
            Assignees: Array.Empty<string>(),
            Repository: new GitHubRepositoryRef("owner", "repo"),
            CreatedAt: DateTimeOffset.UtcNow,
            UpdatedAt: DateTimeOffset.UtcNow,
            Author: null,
            ProjectItems: Array.Empty<GitHubProjectItemInfo>());
}
