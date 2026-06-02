namespace FlowOS.Tools.ContextIndex.Models;

public sealed class ContextIndexEntry
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string Path { get; init; }
    public required string Title { get; init; }
    public string? Summary { get; init; }
    public required string[] Topics { get; init; }
    public string[] KeyInsights { get; init; } = [];
    public required string[] RelevantTo { get; init; }
    public required int SourceOfTruthRank { get; init; }
    public required string FlowosArea { get; init; }
    public string[] MilestoneScope { get; init; } = [];
    public string[] TraceIds { get; init; } = [];
    public string[] CommandsOrQueries { get; init; } = [];
    public bool TenantImpact { get; init; }
    public bool SecurityImpact { get; init; }
    public required string LastIndexedUtc { get; init; }
}
