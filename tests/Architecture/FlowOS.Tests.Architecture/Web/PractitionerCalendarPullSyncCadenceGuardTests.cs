namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #4435 — the pull-sync job's cadence is Q3-resolved MVP policy (near-real-time feel without exceeding
/// Google Calendar API quota), not an incidental default. Guards against a later change silently drifting
/// the interval away from the decided value without anyone noticing, since nothing else in the build would
/// catch it — the worker registers via a literal <c>TimeSpan</c>, not a testable options object.
/// </summary>
public sealed class PractitionerCalendarPullSyncCadenceGuardTests
{
    private static readonly string ProgramSource = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Program.cs");

    [Fact]
    public void PullSyncWorker_IsRegisteredWithA15MinuteInterval()
    {
        var source = File.ReadAllText(ProgramSource);

        var index = source.IndexOf("AddHeartbeatWorker<FlowOS.Web.Practitioner.PractitionerCalendarPullSyncWorker>", StringComparison.Ordinal);
        Assert.True(index >= 0, "PractitionerCalendarPullSyncWorker is no longer registered as a heartbeat worker in Program.cs.");

        var registrationEnd = source.IndexOf(';', index);
        var registration = source[index..registrationEnd];

        Assert.True(
            registration.Contains("TimeSpan.FromMinutes(15)", StringComparison.Ordinal),
            "PractitionerCalendarPullSyncWorker's registered interval is no longer TimeSpan.FromMinutes(15) — " +
            "the 15-minute cadence is Q3-resolved MVP policy (#4435), not an incidental default.");
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
