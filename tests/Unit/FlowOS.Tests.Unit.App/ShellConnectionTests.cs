// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #14129 — when the app says «Немає інтернету», and when what failed is read again.
public sealed class ShellConnectionTests
{
    private sealed class Network : IShellNetwork
    {
        public bool IsGone { get; private set; }

        public event Action? Changed;

        public Network Gone(bool gone = true, bool told = true)
        {
            IsGone = gone;
            if (told)
                Changed?.Invoke();
            return this;
        }
    }

    private sealed class Clock : TimeProvider
    {
        private Action _tick = () => { };

        public TimeSpan Due { get; private set; } = Timeout.InfiniteTimeSpan;

        public void Tick()
        {
            Due = Timeout.InfiniteTimeSpan;
            _tick();
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _tick = () => callback(state);
            return new Ticker(this);
        }

        private sealed class Ticker(Clock clock) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                clock.Due = dueTime;
                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private readonly Network _network = new();
    private readonly Clock _clock = new();
    private int _returns;

    private ShellConnection Start()
    {
        var connection = new ShellConnection(_network, _clock);
        connection.Returned += () => _returns++;
        return connection;
    }

    [Fact]
    public void StartedWithNoNetwork_SaysItAtOnce()
    {
        _network.Gone();

        Assert.True(Start().IsLost);
    }

    [Fact]
    public void ADrop_IsSaidAfterTheDelay()
    {
        var connection = Start();

        _network.Gone();
        Assert.False(connection.IsLost);
        Assert.Equal(ShellConnection.Delay, _clock.Due);

        _clock.Tick();
        Assert.True(connection.IsLost);
    }

    [Fact]
    public void AShortDrop_SaysNothing_AndReadsNothingAgain()
    {
        var connection = Start();

        _network.Gone();
        _network.Gone(false);

        Assert.Equal(Timeout.InfiniteTimeSpan, _clock.Due);
        _clock.Tick();
        Assert.False(connection.IsLost);
        Assert.False(connection.IsReturning);
        Assert.Equal(0, _returns);
    }

    [Fact]
    public void TheReturn_IsSeenAtOnce_AndWhatFailedIsReadTwice()
    {
        _network.Gone();
        var connection = Start();

        _network.Gone(false);
        Assert.False(connection.IsLost);
        Assert.True(connection.IsReturning);
        Assert.Equal(0, _returns);

        _clock.Tick();
        Assert.Equal(1, _returns);
        Assert.True(connection.IsReturning);

        _clock.Tick();
        Assert.Equal(2, _returns);
        Assert.False(connection.IsReturning);

        _clock.Tick();
        Assert.Equal(2, _returns);
    }

    [Fact]
    public void LostAgainWhileItWasReturning_ReadsNothing()
    {
        _network.Gone();
        var connection = Start();
        _network.Gone(false);

        _network.Gone();
        Assert.False(connection.IsReturning);
        _clock.Tick();

        Assert.True(connection.IsLost);
        Assert.Equal(0, _returns);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AShortDropRightAfterTheReturn_DoesNotCancelWhatIsStillToBeRead(int alreadyRead)
    {
        _network.Gone();
        var connection = Start();
        _network.Gone(false);
        for (var i = 0; i < alreadyRead; i++)
            _clock.Tick();

        _network.Gone();
        _network.Gone(false);

        Assert.False(connection.IsLost);
        Assert.True(connection.IsReturning);
        Assert.Equal(ShellConnection.ReadAgainAfter[0], _clock.Due);
        _clock.Tick();
        _clock.Tick();
        Assert.Equal(alreadyRead + 2, _returns);
        Assert.False(connection.IsReturning);
    }

    [Fact]
    public void AChangeThePhoneDidNotTell_IsFoundWhenAsked()
    {
        _network.Gone();
        var connection = Start();
        var told = 0;
        connection.Changed += () => told++;

        _network.Gone(false, told: false);
        connection.Check();
        connection.Check();

        Assert.False(connection.IsLost);
        Assert.Equal(1, told);
    }
}
