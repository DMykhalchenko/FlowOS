namespace FlowOS.Tools.ContextIndex.Models;

public sealed class FlowOSContextIndex
{
    public string SchemaVersion { get; init; } = "1.0";
    public required string GeneratedAt { get; init; }
    public required string RepositoryRoot { get; init; }
    public required ContextIndexEntry[] Entries { get; init; }
    public required List<string> Warnings { get; init; }
}
