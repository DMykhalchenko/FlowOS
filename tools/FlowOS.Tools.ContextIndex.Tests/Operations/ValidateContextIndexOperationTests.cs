using FlowOS.Tools.ContextIndex.Models;
using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Tests.Operations;

public sealed class ValidateContextIndexOperationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly ValidateContextIndexOperation _operation = new();

    public ValidateContextIndexOperationTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Execute_IsValid_WhenAllFilesExist()
    {
        File.WriteAllText(Path.Combine(_root, "readme.md"), "# Readme");
        var index = BuildIndex([BuildEntry("readme.md", "doc")]);

        var result = _operation.Execute(new ValidateContextIndexCommand(index, _root, TimeSpan.FromDays(7)));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.IsValid);
        Assert.Empty(result.Value.MissingPaths);
        Assert.Empty(result.Value.SchemaViolations);
    }

    [Fact]
    public void Execute_ReportsMissingPath_WhenDocFileAbsent()
    {
        var index = BuildIndex([BuildEntry("docs/missing.md", "doc")]);

        var result = _operation.Execute(new ValidateContextIndexCommand(index, _root, TimeSpan.FromDays(7)));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.IsValid);
        Assert.Contains("docs/missing.md", result.Value.MissingPaths);
    }

    [Fact]
    public void Execute_DoesNotReportMissing_ForSourceModuleKind()
    {
        var index = BuildIndex([BuildEntry("src/Modules/Booking", "source-module")]);

        var result = _operation.Execute(new ValidateContextIndexCommand(index, _root, TimeSpan.FromDays(7)));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.MissingPaths);
    }

    [Fact]
    public void Execute_ReportsSchemaViolation_WhenTopicsEmpty()
    {
        var entry = new ContextIndexEntry
        {
            Id = "some-id",
            Kind = "doc",
            Path = "docs/x.md",
            Title = "X",
            Topics = [],
            RelevantTo = ["pr-review"],
            SourceOfTruthRank = 1,
            FlowosArea = "platform",
            LastIndexedUtc = DateTime.UtcNow.ToString("o"),
        };
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        File.WriteAllText(Path.Combine(_root, "docs", "x.md"), "");

        var index = BuildIndex([entry]);

        var result = _operation.Execute(new ValidateContextIndexCommand(index, _root, TimeSpan.FromDays(7)));

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value!.SchemaViolations, v => v.Contains("no topics"));
    }

    [Fact]
    public void Execute_ReportsStaleEntry_WhenLastIndexedExceedsMaxAge()
    {
        File.WriteAllText(Path.Combine(_root, "old.md"), "# Old");
        var entry = BuildEntry("old.md", "doc", lastIndexedUtc: DateTime.UtcNow.AddDays(-10).ToString("o"));
        var index = BuildIndex([entry]);

        var result = _operation.Execute(new ValidateContextIndexCommand(index, _root, TimeSpan.FromDays(7)));

        Assert.True(result.IsSuccess);
        Assert.Contains("old.md", result.Value!.StaleEntries);
    }

    [Fact]
    public void Execute_ReportsSchemaViolation_WhenSourceOfTruthRankOutOfRange()
    {
        var entry = BuildEntry("docs/x.md", "doc", rank: 5);
        var index = BuildIndex([entry]);

        var result = _operation.Execute(new ValidateContextIndexCommand(index, _root, TimeSpan.FromDays(7)));

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value!.SchemaViolations, v => v.Contains("sourceOfTruthRank"));
    }

    private static ContextIndexEntry BuildEntry(string path, string kind, int rank = 1, string? lastIndexedUtc = null) => new()
    {
        Id = path.Replace('/', '-').Replace('.', '-'),
        Kind = kind,
        Path = path,
        Title = Path.GetFileNameWithoutExtension(path),
        Topics = ["test"],
        RelevantTo = ["pr-review"],
        SourceOfTruthRank = rank,
        FlowosArea = "platform",
        LastIndexedUtc = lastIndexedUtc ?? DateTime.UtcNow.ToString("o"),
    };

    private static FlowOSContextIndex BuildIndex(ContextIndexEntry[] entries) => new()
    {
        GeneratedAt = DateTime.UtcNow.ToString("o"),
        RepositoryRoot = "/repo",
        Entries = entries,
        Warnings = new List<string>(),
    };

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
