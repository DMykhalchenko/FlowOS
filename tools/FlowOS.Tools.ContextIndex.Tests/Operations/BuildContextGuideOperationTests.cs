using FlowOS.Tools.ContextIndex.Models;
using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Tests.Operations;

public sealed class BuildContextGuideOperationTests
{
    private readonly BuildContextGuideOperation _operation = new();

    [Fact]
    public void Execute_ReturnsSuccess_ForEmptyIndex()
    {
        var index = EmptyIndex();

        var result = _operation.Execute(new BuildContextGuideCommand(index));

        Assert.True(result.IsSuccess);
        Assert.Contains("FlowOS Context Guide", result.Value);
    }

    [Fact]
    public void Execute_IncludesWorkflowSection_WhenEntriesExist()
    {
        var index = IndexWith([
            BuildEntry("docs/process/quality-gates.md", "doc", ["pr-review"]),
        ]);

        var result = _operation.Execute(new BuildContextGuideCommand(index));

        Assert.True(result.IsSuccess);
        Assert.Contains("PR Review", result.Value);
        Assert.Contains("quality-gates", result.Value);
    }

    [Fact]
    public void Execute_OrdersEntriesBySourceOfTruthRank()
    {
        var index = IndexWith([
            BuildEntry("docs/secondary.md", "doc", ["architecture-review"], rank: 2),
            BuildEntry("docs/primary.md", "doc", ["architecture-review"], rank: 1),
        ]);

        var result = _operation.Execute(new BuildContextGuideCommand(index));

        Assert.True(result.IsSuccess);
        var primaryPos = result.Value!.IndexOf("primary", StringComparison.Ordinal);
        var secondaryPos = result.Value.IndexOf("secondary", StringComparison.Ordinal);
        Assert.True(primaryPos < secondaryPos, "Rank 1 entry should appear before rank 2.");
    }

    [Fact]
    public void Execute_IncludesWarnings_WhenIndexHasWarnings()
    {
        var index = new FlowOSContextIndex
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            RepositoryRoot = "/repo",
            Entries = [],
            Warnings = new List<string> { "Missing optional path: src/Modules" },
        };

        var result = _operation.Execute(new BuildContextGuideCommand(index));

        Assert.True(result.IsSuccess);
        Assert.Contains("Missing optional path", result.Value);
    }

    private static ContextIndexEntry BuildEntry(string path, string kind, string[] relevantTo, int rank = 1) => new()
    {
        Id = path.Replace('/', '-').Replace('.', '-'),
        Kind = kind,
        Path = path,
        Title = Path.GetFileNameWithoutExtension(path),
        Topics = ["test"],
        RelevantTo = relevantTo,
        SourceOfTruthRank = rank,
        FlowosArea = "platform",
        LastIndexedUtc = DateTime.UtcNow.ToString("o"),
    };

    private static FlowOSContextIndex EmptyIndex() => new()
    {
        GeneratedAt = DateTime.UtcNow.ToString("o"),
        RepositoryRoot = "/repo",
        Entries = [],
        Warnings = new List<string>(),
    };

    private static FlowOSContextIndex IndexWith(ContextIndexEntry[] entries) => new()
    {
        GeneratedAt = DateTime.UtcNow.ToString("o"),
        RepositoryRoot = "/repo",
        Entries = entries,
        Warnings = new List<string>(),
    };
}
