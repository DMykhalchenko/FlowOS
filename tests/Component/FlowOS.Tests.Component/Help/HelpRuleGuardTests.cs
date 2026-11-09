using Xunit;

namespace FlowOS.Tests.Component.Help;

// #9893 (D52-H3) — «a change of a user path updates the article of that path in the same PR» is a rule only while it is written where it is read: the PR template, the Definition of Done and the tool that finds the articles.
// A diff cannot be seen from a test, so the rule is held in place here: if one of its homes loses the line, this goes red.
public sealed class HelpRuleGuardTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root (AGENTS.md) not found above the test binaries");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    [Theory]
    [InlineData(".github/pull_request_template.md", "docs/help/articles")]
    [InlineData(".github/pull_request_template.md", "Help: none")]
    [InlineData("docs/process/definition-of-done.md", "docs/help/articles")]
    [InlineData("docs/process/definition-of-done.md", "help-check.ps1")]
    [InlineData("AGENTS.md", "help article of that path")]
    [InlineData("AGENTS.md", "help-check.ps1")]
    public void TheRule_IsWrittenWhereItIsRead(string file, string phrase) =>
        Assert.Contains(phrase, Read(file), StringComparison.Ordinal);

    [Fact]
    public void TheTool_ThatFindsTheArticles_ExistsAndHasBothFindings()
    {
        var script = Read("scripts/tooling/help-check.ps1");

        Assert.Contains("-Changed", script, StringComparison.Ordinal);
        Assert.Contains("-Staleness", script, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(Root, "tests", "Scripts", "Test-HelpCheck.ps1")), "the script's own test must exist");
    }

    [Fact]
    public void TheCaptureRun_ExistsWhereTheReadmeSaysIt_Does()
    {
        Assert.True(File.Exists(Path.Combine(Root, "tests", "UI", "FlowOS.UI.E2E.Tests", "Scenarios", "HelpArticleCaptureTests.cs")));
        Assert.Contains("HelpArticleCaptureTests", Read("docs/help/README.md"), StringComparison.Ordinal);
    }
}
