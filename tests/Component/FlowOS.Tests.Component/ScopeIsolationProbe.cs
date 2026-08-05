using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Shared harness for the ADR-0014 scope-isolation tests (#3586). It existed three times, byte for byte,
// in ScheduleAdminClientScopeIsolationTests, TeacherFeedSourceScopeIsolationTests and the feed-source
// tests added by #3586 — and the three subtle parts (the 5s rendezvous timeout, the
// RunContinuationsAsynchronously flag, and the ReleaseAll-on-detection deadlock escape) had to be changed
// in lockstep in all three or the odd one out becomes an intermittent red that reads as a product flake.
//
// It stands in for EF's ConcurrencyDetector: a second operation starting on the SAME instance while one is
// in flight throws with the same message shape the live incidents produced (#3396).
internal sealed class ScopeIsolationProbe
{
    // Always the two overlapped operations under test. It is not a knob: the rendezvous is between exactly
    // the pair of calls a scope-isolation test overlaps, and a third participant would deadlock the wait.
    public const int Participants = 2;

    private readonly TaskCompletionSource _allArrived =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;

    public int InstancesCreated;
    public int ConcurrentUseDetected;

    // Holds each caller until every expected participant has entered, so the operations genuinely overlap
    // rather than merely being started together.
    public async Task RendezvousAsync()
    {
        if (Interlocked.Increment(ref _arrived) >= Participants)
            _allArrived.TrySetResult();

        await _allArrived.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // In the control case the second caller is rejected before it ever arrives, so the first would wait for
    // a participant that is never coming. Releasing on detection keeps that test's failure the one it is
    // about — the concurrency violation — instead of a timeout that merely looks like one.
    public void ReleaseAll() => _allArrived.TrySetResult();
}

// One gate per dependency INSTANCE. Constructing it is what counts an instance, which is what makes
// Assert.Equal(2, probe.InstancesCreated) mean "each load got its own scope" rather than merely "nothing
// threw" — the part most likely to be dropped by whoever copies this next.
internal sealed class ConcurrencyGate
{
    private readonly ScopeIsolationProbe _probe;
    private int _inFlight;

    public ConcurrencyGate(ScopeIsolationProbe probe)
    {
        _probe = probe;
        Interlocked.Increment(ref probe.InstancesCreated);
    }

    public async Task<IReadOnlyList<T>> EnterAsync<T>()
    {
        if (Interlocked.Increment(ref _inFlight) > 1)
        {
            Interlocked.Increment(ref _probe.ConcurrentUseDetected);
            Interlocked.Decrement(ref _inFlight);
            _probe.ReleaseAll();
            throw new InvalidOperationException(
                "A second operation was started on this context instance before a previous operation completed.");
        }

        try
        {
            await _probe.RendezvousAsync();
            return [];
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }
}

internal static class ScopeIsolationRegistration
{
    // The Singleton branch is not incidental — it is what DEFINES the control case (one dependency instance
    // shared by both operations, the pre-fix shape). Three spellings of it invited a fourth author to
    // reproduce it slightly differently and get a control that passes for the wrong reason.
    public static void AddWithLifetime<T>(
        this IServiceCollection services, ServiceLifetime lifetime, Func<T> factory)
        where T : class
        => services.Add(new ServiceDescriptor(typeof(T), _ => factory(), lifetime));
}
