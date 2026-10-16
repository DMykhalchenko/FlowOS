using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.LiveSignals;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7452 (A3) — what a COMPONENT sees of live signals. The point of the facade is that a screen can only listen for
// its own person: no method takes an id, the scope comes from the signed-in claims, and nobody signed in listens to
// nothing. Without that, a data-free signal still tells a screen THAT SOMETHING HAPPENED TO SOMEONE ELSE.
public sealed class CircuitLiveSignalsTests
{
    private static readonly Guid OlenaActor = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TarasActor = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid StudioId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static (LiveSignalBroker Broker, CircuitLiveSignals Live) Circuit(Guid? actor, Guid? tenant = null)
    {
        var broker = new LiveSignalBroker(NullLogger<LiveSignalBroker>.Instance);
        var claims = new List<Claim>();
        if (actor is { } a) claims.Add(new Claim("platform_actor_id", a.ToString()));
        if (tenant is { } t) claims.Add(new Claim("tenant_id", t.ToString()));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, actor is null && tenant is null ? null : "test"));
        return (broker, new CircuitLiveSignals(broker, new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(user)))));
    }

    private static LiveSignalScope Actor(Guid id) => LiveSignalScope.ForActor(new PlatformActorId(id));

    [Fact]
    public async Task ASubscription_HearsTheSignedInPersonsOwnSignals_OfItsKind()
    {
        var (broker, live) = Circuit(OlenaActor);
        var heard = 0;
        using var _ = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => { heard++; return Task.CompletedTask; });

        await broker.PublishAsync(Actor(OlenaActor), new LiveSignal(LiveSignalKind.InboxChanged, Guid.NewGuid()), CancellationToken.None);
        await broker.PublishAsync(Actor(OlenaActor), new LiveSignal(LiveSignalKind.SlotChanged, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(1, heard); // the kind it asked for, not the other
    }

    // The control of the rule above: a circuit that is Olena's must not hear Taras's signals.
    [Fact]
    public async Task ASubscription_NeverHearsAnotherPersonsSignals()
    {
        var (broker, live) = Circuit(OlenaActor);
        var heard = 0;
        using var _ = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => { heard++; return Task.CompletedTask; });

        await broker.PublishAsync(Actor(TarasActor), new LiveSignal(LiveSignalKind.InboxChanged, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(0, heard);
    }

    [Fact]
    public async Task WithNobodySignedIn_TheSubscriptionListensToNothing_AndStillDisposes()
    {
        var (broker, live) = Circuit(actor: null);
        var heard = 0;

        var handle = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => { heard++; return Task.CompletedTask; });
        await broker.PublishAsync(Actor(OlenaActor), new LiveSignal(LiveSignalKind.InboxChanged, Guid.NewGuid()), CancellationToken.None);
        handle.Dispose();

        Assert.Equal(0, heard);
        Assert.Equal(0, broker.SubscriptionCount);
    }

    // Host screens: the studio in the person's OWN tenant claim, and no other.
    [Fact]
    public async Task ATenantSubscription_IsOnlyForTheSignedInPersonsOwnStudio()
    {
        var (broker, live) = Circuit(OlenaActor, StudioId);
        var heard = 0;
        using var _ = await live.SubscribeToOwnTenantAsync(LiveSignalKind.SlotChanged, () => { heard++; return Task.CompletedTask; });

        await broker.PublishAsync(LiveSignalScope.ForTenant(new TenantId(StudioId)), new LiveSignal(LiveSignalKind.SlotChanged, Guid.NewGuid()), CancellationToken.None);
        await broker.PublishAsync(LiveSignalScope.ForTenant(new TenantId(Guid.NewGuid())), new LiveSignal(LiveSignalKind.SlotChanged, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(1, heard);
    }

    [Fact]
    public async Task APersonWithNoStudio_HasNoTenantSubscription()
    {
        var (broker, live) = Circuit(OlenaActor);

        using var _ = await live.SubscribeToOwnTenantAsync(LiveSignalKind.SlotChanged, () => Task.CompletedTask);

        Assert.Equal(0, broker.SubscriptionCount);
    }

    // D22-L4: signals published during an outage are lost and not replayed, so a reconnect runs every live handler
    // once — «re-read everything».
    [Fact]
    public async Task AfterAReconnect_EveryLiveSubscriptionRunsOnce()
    {
        var (_, live) = Circuit(OlenaActor);
        int inbox = 0, slot = 0;
        using var a = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => { inbox++; return Task.CompletedTask; });
        using var b = await live.SubscribeAsync(LiveSignalKind.SlotChanged, () => { slot++; return Task.CompletedTask; });

        await live.NotifyReconnectedAsync();

        Assert.Equal((1, 1), (inbox, slot));
    }

    [Fact]
    public async Task AfterAReconnect_ADisposedSubscriptionDoesNotRun()
    {
        var (_, live) = Circuit(OlenaActor);
        var runs = 0;
        var handle = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => { runs++; return Task.CompletedTask; });
        handle.Dispose();

        await live.NotifyReconnectedAsync();

        Assert.Equal(0, runs);
    }

    // The circuit closing takes its subscriptions with it, or the broker keeps calling components that are gone.
    [Fact]
    public async Task WhenTheCircuitCloses_EverySubscriptionIsRemoved_AndNoneIsMadeAfterwards()
    {
        var (broker, live) = Circuit(OlenaActor);
        using var a = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => Task.CompletedTask);
        using var b = await live.SubscribeAsync(LiveSignalKind.SlotChanged, () => Task.CompletedTask);
        Assert.Equal(2, broker.SubscriptionCount);

        live.Dispose();
        using var late = await live.SubscribeAsync(LiveSignalKind.InboxChanged, () => Task.CompletedTask);

        Assert.Equal(0, broker.SubscriptionCount);
    }
}
