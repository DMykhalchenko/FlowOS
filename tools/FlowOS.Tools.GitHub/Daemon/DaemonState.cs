namespace FlowOS.Tools.GitHub.Daemon;

internal sealed record DaemonState(
    DateTimeOffset EventCursor,
    DateTimeOffset? LastBacklogSync,
    DateTimeOffset? LastStateExport,
    DateTimeOffset? LastHealthReport)
{
    public static DaemonState Default()
        => new(
            EventCursor: DateTimeOffset.UtcNow.AddMinutes(-5),
            LastBacklogSync: null,
            LastStateExport: null,
            LastHealthReport: null);
}
