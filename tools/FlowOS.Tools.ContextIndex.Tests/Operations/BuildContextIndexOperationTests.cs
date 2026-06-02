using FlowOS.Tools.ContextIndex.Operations;
using FlowOS.Tools.ContextIndex.Scanner;

namespace FlowOS.Tools.ContextIndex.Tests.Operations;

public sealed class BuildContextIndexOperationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly BuildContextIndexOperation _operation = new();

    public BuildContextIndexOperationTests()
    {
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(Path.Combine(_root, ".git"));
    }

    [Fact]
    public void Execute_ReturnsFailure_WhenRepositoryRootDoesNotExist()
    {
        var command = new BuildContextIndexCommand("/nonexistent/path/xyz", [], []);

        var result = _operation.Execute(command);

        Assert.True(result.IsFailure);
        Assert.Contains("not found", result.Errors[0]);
    }

    [Fact]
    public void Execute_ReturnsSuccess_WithEmptyEntries_WhenNoDirsExist()
    {
        var command = new BuildContextIndexCommand(_root, [], []);

        var result = _operation.Execute(command);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Empty(result.Value!.Entries);
    }

    [Fact]
    public void Execute_IndexesMarkdownDocs_UnderDocsDirectory()
    {
        var docsDir = Path.Combine(_root, "docs", "process");
        Directory.CreateDirectory(docsDir);
        File.WriteAllText(Path.Combine(docsDir, "developer-workflow.md"), "# Developer Workflow\n\nContent.");

        var result = _operation.Execute(new BuildContextIndexCommand(_root, [], []));

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(result.Value!.Entries, e => e.Path.Contains("developer-workflow"));
        Assert.Equal("doc", entry.Kind);
        Assert.Equal("Developer Workflow", entry.Title);
        Assert.Equal(1, entry.SourceOfTruthRank);
    }

    [Fact]
    public void Execute_IndexesConfigFiles_UnderScriptsGithub()
    {
        var configDir = Path.Combine(_root, "scripts", "github");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "label-taxonomy.flowos.json"), "{}");

        var result = _operation.Execute(new BuildContextIndexCommand(_root, [], []));

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(result.Value!.Entries, e => e.Kind == "config");
        Assert.Equal("github-automation", entry.FlowosArea);
        Assert.Equal(1, entry.SourceOfTruthRank);
    }

    [Fact]
    public void Execute_IndexesPullRequestTemplate_AsTemplate()
    {
        var githubDir = Path.Combine(_root, ".github");
        Directory.CreateDirectory(githubDir);
        File.WriteAllText(Path.Combine(githubDir, "pull_request_template.md"), "## Summary");

        var result = _operation.Execute(new BuildContextIndexCommand(_root, [], []));

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value!.Entries, e => e.Kind == "template" && e.Path.Contains("pull_request_template"));
    }

    [Fact]
    public void Execute_ExcludesEntries_MatchingExcludePattern()
    {
        var docsDir = Path.Combine(_root, "docs");
        Directory.CreateDirectory(docsDir);
        File.WriteAllText(Path.Combine(docsDir, "keep.md"), "# Keep");
        File.WriteAllText(Path.Combine(docsDir, "ignore.md"), "# Ignore");

        var result = _operation.Execute(new BuildContextIndexCommand(_root, [], ["docs/ignore"]));

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value!.Entries, e => e.Path.Contains("ignore"));
        Assert.Contains(result.Value!.Entries, e => e.Path.Contains("keep"));
    }

    [Fact]
    public void Execute_IncludesOnlyEntries_MatchingIncludePattern()
    {
        var docsDir = Path.Combine(_root, "docs", "process");
        Directory.CreateDirectory(docsDir);
        File.WriteAllText(Path.Combine(docsDir, "workflow.md"), "# Workflow");
        var configDir = Path.Combine(_root, "scripts", "github");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "labels.json"), "{}");

        var result = _operation.Execute(new BuildContextIndexCommand(_root, ["docs/"], []));

        Assert.True(result.IsSuccess);
        Assert.All(result.Value!.Entries, e => Assert.StartsWith("docs/", e.Path));
    }

    [Fact]
    public void Execute_SetsGeneratedAt_ToRecentUtcTime()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);
        var result = _operation.Execute(new BuildContextIndexCommand(_root, [], []));
        var after = DateTime.UtcNow.AddSeconds(1);

        Assert.True(result.IsSuccess);
        var generated = DateTime.Parse(result.Value!.GeneratedAt, null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
        Assert.InRange(generated, before, after);
    }

    [Fact]
    public void Execute_SetsRepositoryRoot()
    {
        var result = _operation.Execute(new BuildContextIndexCommand(_root, [], []));

        Assert.True(result.IsSuccess);
        Assert.Equal(_root, result.Value!.RepositoryRoot);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
