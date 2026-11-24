using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.LiveSignals;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X32 — a listener acts when a signal ARRIVES. Unlike a screen it must not run again after a reconnect: a signal lost in an outage that played late would sound like a new event.
public sealed class CircuitLiveSignalsListenTests : IDisposable
{
    private static readonly Guid Person = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly CircuitLiveSignals _live;

    public CircuitLiveSignalsListenTests()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("platform_actor_id", Person.ToString())], "test"));
        _live = new CircuitLiveSignals(_broker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user))), NullLogger<CircuitLiveSignals>.Instance);
    }

    public void Dispose() => _live.Dispose();

    private ValueTask Publish(LiveSignalKind kind, Guid refId) => _broker.PublishAsync(
        LiveSignalScope.ForActor(new PlatformActorId(Person)), new LiveSignal(kind, refId), CancellationToken.None);

    [Fact]
    public async Task AListener_GetsTheSignalItself_AndOnlyOfItsKind()
    {
        var heard = new List<LiveSignal>();
        using var _ = await _live.ListenAsync(LiveSignalKind.SoundPayment, s => { heard.Add(s); return Task.CompletedTask; });
        var id = Guid.NewGuid();

        await Publish(LiveSignalKind.SoundPayment, id);
        await Publish(LiveSignalKind.SoundBooking, Guid.NewGuid());

        Assert.Equal([new LiveSignal(LiveSignalKind.SoundPayment, id)], heard);
    }

    [Fact]
    public async Task AListener_IsNotRunAgain_AfterAReconnect()
    {
        var runs = 0;
        using var _ = await _live.ListenAsync(LiveSignalKind.SoundPayment, _ => { runs++; return Task.CompletedTask; });
        await Publish(LiveSignalKind.SoundPayment, Guid.NewGuid());

        await _live.NotifyReconnectedAsync();

        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task ADisposedListener_HearsNothing_AndDisposingTheCircuitDisposesIt()
    {
        var runs = 0;
        var one = await _live.ListenAsync(LiveSignalKind.SoundPayment, _ => { runs++; return Task.CompletedTask; });
        await _live.ListenAsync(LiveSignalKind.SoundBooking, _ => { runs++; return Task.CompletedTask; });

        one.Dispose();
        await Publish(LiveSignalKind.SoundPayment, Guid.NewGuid());
        Assert.Equal(0, runs);

        _live.Dispose();
        await Publish(LiveSignalKind.SoundBooking, Guid.NewGuid());
        Assert.Equal(0, runs);
    }
}
