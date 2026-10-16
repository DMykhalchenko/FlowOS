// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// The drain's «something was committed» signal (#7839, D24-A0-9). The drain still ticks on its interval — that is the
// safety net for a lost NOTIFY, a dropped connection and a restart — and this lets it tick EARLIER: the listener calls
// Notify() when PostgreSQL says a row went into the outbox, and the worker's wait returns at once.
//
// A wake that arrives while a drain is running is not lost: it is held (one, not a queue) and the next wait returns
// immediately, so rows committed after the drain read its batch are drained next, not five seconds later. Many wakes
// are one wake — a drain reads the log, it does not count notifications.
public sealed class OutboxWake : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Notify()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // A wake is already held; this one is the same wake.
        }
    }

    // True when woken, false when the interval ran out. Either way the caller drains: the difference is only how soon.
    public Task<bool> WaitAsync(TimeSpan interval, CancellationToken cancellationToken) =>
        _signal.WaitAsync(interval, cancellationToken);

    public void Dispose() => _signal.Dispose();
}
