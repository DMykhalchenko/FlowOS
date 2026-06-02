using FlowOS.Tools.ContextIndex.Scanner;

namespace FlowOS.Tools.ContextIndex.Tests.Scanner;

public sealed class RepositoryFileScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public RepositoryFileScannerTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Scan_ReturnsEmpty_WhenNoDirectoriesExist()
    {
        var warnings = new List<string>();

        var entries = RepositoryFileScanner.Scan(_root, warnings).ToList();

        Assert.Empty(entries);
        Assert.NotEmpty(warnings);
    }

    [Fact]
    public void Scan_EmitsWarning_WhenDocsDirectoryMissing()
    {
        var warnings = new List<string>();

        RepositoryFileScanner.Scan(_root, warnings).ToList();

        Assert.Contains(warnings, w => w.Contains("docs"));
    }

    [Fact]
    public void Scan_DetectsIssueTemplates()
    {
        var templateDir = Path.Combine(_root, ".github", "ISSUE_TEMPLATE");
        Directory.CreateDirectory(templateDir);
        File.WriteAllText(Path.Combine(templateDir, "bug.yml"), "name: Bug");

        var warnings = new List<string>();
        var entries = RepositoryFileScanner.Scan(_root, warnings).ToList();

        Assert.Contains(entries, e => e.Kind == "template" && e.Path.Contains("bug"));
    }

    [Fact]
    public void Scan_InfersGithubAutomationArea_ForScriptsGithubFiles()
    {
        var dir = Path.Combine(_root, "scripts", "github");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "label-taxonomy.flowos.json"), "{}");

        var warnings = new List<string>();
        var entries = RepositoryFileScanner.Scan(_root, warnings).ToList();

        var entry = Assert.Single(entries, e => e.Kind == "config");
        Assert.Equal("github-automation", entry.FlowosArea);
    }

    [Fact]
    public void Scan_InfersTestingArea_ForTestRelatedPaths()
    {
        var dir = Path.Combine(_root, "docs", "process");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "testing-governance.md"), "# Testing Governance");

        var warnings = new List<string>();
        var entries = RepositoryFileScanner.Scan(_root, warnings).ToList();

        var entry = Assert.Single(entries, e => e.Path.Contains("testing"));
        Assert.Equal("testing", entry.FlowosArea);
    }

    [Theory]
    [InlineData("docs/process/developer-workflow.md", "docs-process-developer-workflow-md")]
    [InlineData("scripts/github/labels.json", "scripts-github-labels-json")]
    public void ToId_ProducesStableHyphenatedId(string path, string expectedId)
    {
        Assert.Equal(expectedId, RepositoryFileScanner.ToId(path));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
