// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Component;

/// <summary>A clock whose waits are over as soon as <see cref="Run"/> is called, and not before.</summary>
internal sealed class InstantClock : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly List<Action> _waiting = [];
    private bool _running;

    public int Waits { get; private set; }

    public void Run()
    {
        Action[] due;
        lock (_gate)
        {
            _running = true;
            due = [.. _waiting];
            _waiting.Clear();
        }

        foreach (var wait in due)
            wait();
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_gate)
        {
            Waits++;
            if (_running)
                ThreadPool.QueueUserWorkItem(_ => callback(state));
            else
                _waiting.Add(() => callback(state));
        }

        return new Timer();
    }

    private sealed class Timer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
