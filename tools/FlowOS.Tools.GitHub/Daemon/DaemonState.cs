namespace FlowOS.Tools.GitHub.Daemon;

internal sealed record DaemonState(
    DateTimeOffset EventCursor,
    DateTimeOffset? LastBacklogSync,
    DateTimeOffset? LastStateExport,
    DateTimeOffset? LastHealthReport)
{
    /// <summary>PR number → the head SHA last auto-checked, so a commit is only ever CI-run once.
    /// An init property (not positional) with a default so older state.json files load cleanly.</summary>
    public IReadOnlyDictionary<int, string> CheckedPrShas { get; init; } = new Dictionary<int, string>();

    public static DaemonState Default()
        => new(
            EventCursor: DateTimeOffset.UtcNow.AddMinutes(-5),
            LastBacklogSync: null,
            LastStateExport: null,
            LastHealthReport: null);
}
