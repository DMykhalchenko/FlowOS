// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13892 — when a screen of messages is told to read again.
public sealed class ShellLiveSignalsTests
{
    private sealed class Clock : TimeProvider
    {
        private TimeSpan _period = Timeout.InfiniteTimeSpan;
        private Action _tick = () => { };

        public bool Runs => _period != Timeout.InfiniteTimeSpan;

        public void Tick() => _tick();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _tick = () => callback(state);
            return new Ticker(this);
        }

        private sealed class Ticker(Clock clock) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                clock._period = period;
                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static readonly LiveSignalScope Maria = LiveSignalScope.ForActor(new PlatformActorId(Guid.NewGuid()));
    private readonly Clock _clock = new();
    private readonly List<LiveSignalKind> _heard = [];

    private Task Hear(LiveSignal signal)
    {
        _heard.Add(signal.Kind);
        return Task.CompletedTask;
    }

    [Fact]
    public void AnOpenScreen_IsToldOnEveryTick_AndNobodyIsAskedForAfterItCloses()
    {
        using var live = new ShellLiveSignals(_clock);
        Assert.False(_clock.Runs);

        var screen = live.Subscribe(Maria, Hear);
        Assert.True(_clock.Runs);
        _clock.Tick();
        _clock.Tick();
        screen.Dispose();
        _clock.Tick();

        Assert.False(_clock.Runs);
        Assert.Equal([LiveSignalKind.ConversationMessage, LiveSignalKind.ConversationMessage], _heard);
    }

    [Fact]
    public void BehindOtherApps_NothingIsAsked_AndTheReturnAsksAtOnce()
    {
        using var live = new ShellLiveSignals(_clock);
        var told = 0;
        live.Told += () => told++;
        using var screen = live.Subscribe(Maria, Hear);

        live.ToBack();
        Assert.False(_clock.Runs);
        _clock.Tick();
        Assert.Empty(_heard);

        live.ToFront();
        Assert.True(_clock.Runs);
        Assert.Single(_heard);
        Assert.Equal(1, told);
    }

    [Fact]
    public void AScreenOpenedBehind_WaitsForTheReturn()
    {
        using var live = new ShellLiveSignals(_clock);
        live.ToBack();

        using var screen = live.Subscribe(Maria, Hear);

        Assert.False(_clock.Runs);
        live.ToFront();
        Assert.Single(_heard);
    }

    [Fact]
    public async Task ASignalForAnotherPerson_IsNotHeard()
    {
        using var live = new ShellLiveSignals(_clock);
        using var screen = live.Subscribe(Maria, Hear);
        var signal = new LiveSignal(LiveSignalKind.ConversationMessage, Guid.NewGuid());

        await live.PublishAsync(LiveSignalScope.ForActor(new PlatformActorId(Guid.NewGuid())), signal, CancellationToken.None);
        Assert.Empty(_heard);
        await live.PublishAsync(Maria, signal, CancellationToken.None);
        Assert.Single(_heard);
    }
}
