// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.LiveSignals;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// The in-process broker behind ILiveSignals (ADR-0026, #7452): a singleton, because a signal is published by an
// outbox handler in one DI scope and received by a component in another — the circuit's.
//
// One `web` container is the production topology on purpose (ADR-0008: a circuit is pinned to the process that
// opened it), so an in-memory map is the whole of it today. With several processes a signal would have to cross
// them; that relay is the LISTEN/NOTIFY backplane (#7453) and sits behind this same interface.
//
// Nothing here is persisted and nothing is replayed: a signal published while nobody listens is gone, and that is
// the contract (D22-L4) — a component re-reads everything after a reconnect instead of waiting for what it missed.
internal sealed class LiveSignalBroker(ILogger<LiveSignalBroker> logger, TimeSpan? publishWait = null) : ILiveSignals
{
    // How long a publisher waits for the subscribers before it goes on. The publisher is an outbox handler, and
    // OutboxDrainer runs handlers one after another with no timeout of its own: a screen whose reload is slow or hung
    // would otherwise hold the WHOLE outbox — every notification, every projection — for as long as it hangs. The
    // subscribers are not cancelled when the wait ends; they finish in the background, and a signal is best-effort
    // anyway. Two seconds is long enough for a healthy handler and short enough to be noise in a drain.
    internal static readonly TimeSpan DefaultPublishWait = TimeSpan.FromSeconds(2);

    private readonly TimeSpan _publishWait = publishWait ?? DefaultPublishWait;

    private readonly object _gate = new();
    private readonly Dictionary<LiveSignalScope, List<Subscription>> _subscriptions = [];

    // For tests and for the day someone asks how many screens are listening.
    internal int SubscriptionCount
    {
        get
        {
            lock (_gate)
                return _subscriptions.Values.Sum(list => list.Count);
        }
    }

    public IDisposable Subscribe(LiveSignalScope scope, Func<LiveSignal, Task> onSignal)
    {
        ArgumentNullException.ThrowIfNull(onSignal);

        var subscription = new Subscription(this, scope, onSignal);
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(scope, out var list))
                _subscriptions[scope] = list = [];
            list.Add(subscription);
        }

        return subscription;
    }

    public async ValueTask PublishAsync(LiveSignalScope scope, LiveSignal signal, CancellationToken cancellationToken)
    {
        // A snapshot, taken under the lock and run outside it: a subscriber that subscribes or disposes from
        // inside its own handler (a component re-rendering) must not deadlock the broker or change the list
        // being walked.
        Subscription[] targets;
        lock (_gate)
            targets = _subscriptions.TryGetValue(scope, out var list) ? [.. list] : [];

        if (targets.Length == 0)
            return;

        var all = Task.WhenAll(targets.Select(target => InvokeAsync(target, signal)));

        using var stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var finished = await Task.WhenAny(all, Task.Delay(_publishWait, stopWaiting.Token)).ConfigureAwait(false);
        await stopWaiting.CancelAsync().ConfigureAwait(false);

        if (finished == all)
            return;

        cancellationToken.ThrowIfCancellationRequested();
        logger.LogWarning(
            "Live-signal subscribers of {Kind} were still running after {Wait}; the publisher goes on and they finish in the background",
            signal.Kind, _publishWait);
    }

    // One broken screen never stops the others, and never reaches the publisher: the publisher is an outbox
    // handler, and an exception from it would mark the message failed for EVERY other subscriber of the same
    // event too (OutboxDrainer wraps all of one message's subscribers in a single try/catch).
    private async Task InvokeAsync(Subscription target, LiveSignal signal)
    {
        // Disposed between the snapshot and now: its component is gone, calling it would only throw.
        if (target.IsDisposed)
            return;

        try
        {
            await target.OnSignal(signal).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "A live-signal subscriber failed on {Kind}; the others were not affected", signal.Kind);
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(subscription.Scope, out var list))
                return;

            list.Remove(subscription);
            if (list.Count == 0)
                _subscriptions.Remove(subscription.Scope);
        }
    }

    private sealed class Subscription(LiveSignalBroker owner, LiveSignalScope scope, Func<LiveSignal, Task> onSignal) : IDisposable
    {
        private int _disposed;

        public LiveSignalScope Scope { get; } = scope;

        public Func<LiveSignal, Task> OnSignal { get; } = onSignal;

        public bool IsDisposed => Volatile.Read(ref _disposed) == 1;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;

            owner.Remove(this);
        }
    }
}
