using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Outbox;

// #7839 (D24-A0-9) — the drain's wake signal. What the worker depends on is small: a wake is never lost, many wakes are
// one, and a wait that is not woken ends at its interval (the fallback that keeps the drain alive without a listener).
public sealed class OutboxWakeTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task AWakeBeforeTheWait_IsNotLost()
    {
        using var wake = new OutboxWake();
        wake.Notify();

        Assert.True(await wake.WaitAsync(Long, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task AWakeDuringTheWait_EndsItAtOnce()
    {
        using var wake = new OutboxWake();
        var waiting = wake.WaitAsync(Long, CancellationToken.None);

        wake.Notify();

        Assert.True(await waiting.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    // A drain reads the log, it does not count notifications: a burst is one wake, not N drains.
    [Fact]
    public async Task ManyWakes_AreOneWake()
    {
        using var wake = new OutboxWake();
        for (var i = 0; i < 50; i++)
            wake.Notify();

        Assert.True(await wake.WaitAsync(Long, CancellationToken.None));
        Assert.False(await wake.WaitAsync(TimeSpan.FromMilliseconds(100), CancellationToken.None));
    }

    // The control of the above and the fallback of the whole design: nothing wakes it, so it ends at its interval.
    [Fact]
    public async Task WithoutAWake_TheWaitEndsAtItsInterval()
    {
        using var wake = new OutboxWake();

        Assert.False(await wake.WaitAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None));
    }

    [Fact]
    public async Task ACancelledWait_Throws()
    {
        using var wake = new OutboxWake();
        using var cts = new CancellationTokenSource();
        var waiting = wake.WaitAsync(Long, cts.Token);

        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }
}
