// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.LiveSignals;

namespace FlowOS.App.PlatformServices;

// The live signals of the app (#13892). On the web the server says «a message came» over the open circuit; the app has no such line, so while a screen listens and the app is in front, it is told to read again every
// few seconds, and at once when the app comes back to the front. A signal carries no data (ADR-0026), so a screen cannot tell the two apart.
internal sealed class ShellLiveSignals : ILiveSignals, IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(15);

    private readonly object _gate = new();
    private readonly List<Subscription> _listeners = [];
    private readonly ITimer _timer;
    private bool _behind;

    public ShellLiveSignals(TimeProvider clock) => _timer = clock.CreateTimer(_ => Tell(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    /// <summary>The screens were told to read again: whoever counts the same things counts them too.</summary>
    public event Action? Told;

    public IDisposable Subscribe(LiveSignalScope scope, Func<LiveSignal, Task> onSignal)
    {
        var listener = new Subscription(this, scope, onSignal);
        lock (_gate)
        {
            _listeners.Add(listener);
            if (_listeners.Count == 1 && !_behind)
                _timer.Change(Every, Every);
        }

        return listener;
    }

    public async ValueTask PublishAsync(LiveSignalScope scope, LiveSignal signal, CancellationToken cancellationToken)
    {
        foreach (var listener in Listeners().Where(l => l.Scope == scope))
            await listener.OnSignal(signal).ConfigureAwait(false);
    }

    public void ToFront()
    {
        lock (_gate)
        {
            _behind = false;
            if (_listeners.Count == 0)
                return;

            _timer.Change(Every, Every);
        }

        Tell();
    }

    // Nobody looks at the screen: nothing is asked for.
    public void ToBack()
    {
        lock (_gate)
        {
            _behind = true;
            Rest();
        }
    }

    public void Dispose() => _timer.Dispose();

    private void Tell()
    {
        // A tick that was already on its way when the app went behind.
        lock (_gate)
        {
            if (_behind)
                return;
        }

        var listeners = Listeners();
        if (listeners.Length == 0)
            return;

        foreach (var listener in listeners)
            _ = listener.OnSignal(new LiveSignal(LiveSignalKind.ConversationMessage, Guid.Empty));

        Told?.Invoke();
    }

    private Subscription[] Listeners()
    {
        lock (_gate)
            return [.. _listeners];
    }

    private void Rest() => _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    private void Forget(Subscription listener)
    {
        lock (_gate)
        {
            if (_listeners.Remove(listener) && _listeners.Count == 0)
                Rest();
        }
    }

    private sealed class Subscription(ShellLiveSignals owner, LiveSignalScope scope, Func<LiveSignal, Task> onSignal) : IDisposable
    {
        public LiveSignalScope Scope => scope;

        public Func<LiveSignal, Task> OnSignal => onSignal;

        public void Dispose() => owner.Forget(this);
    }
}
