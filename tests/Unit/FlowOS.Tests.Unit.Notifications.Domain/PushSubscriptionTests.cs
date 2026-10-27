// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #7454 — the person-owned Web-Push subscription for one device.
public sealed class PushSubscriptionTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Register_KeepsTheTransport_StampsBothClocks_AndRaisesTheFact()
    {
        var sub = PushSubscription.Register(Actor, "https://push.example/ep1", "p256", "auth", "iPhone", Now);

        Assert.Equal(Actor, sub.ActorId);
        Assert.Equal("https://push.example/ep1", sub.Endpoint);
        Assert.Equal("p256", sub.P256dh);
        Assert.Equal("auth", sub.Auth);
        Assert.Equal("iPhone", sub.Device);
        Assert.Equal(Now, sub.CreatedAtUtc);
        Assert.Equal(Now, sub.LastSeenAtUtc);
        var ev = Assert.IsType<PushSubscriptionRegistered>(Assert.Single(sub.DomainEvents));
        Assert.Equal(Actor, ev.ActorId);
    }

    [Fact]
    public void Refresh_KeepsTheEndpoint_RotatesTheKeys_AndMovesLastSeenOnly()
    {
        var sub = PushSubscription.Register(Actor, "https://push.example/ep1", "old", "oldauth", "iPhone", Now);
        var later = Now.AddDays(3);

        sub.Refresh("new", "newauth", "iPad", later);

        Assert.Equal("https://push.example/ep1", sub.Endpoint);
        Assert.Equal("new", sub.P256dh);
        Assert.Equal("newauth", sub.Auth);
        Assert.Equal("iPad", sub.Device);
        Assert.Equal(Now, sub.CreatedAtUtc);
        Assert.Equal(later, sub.LastSeenAtUtc);
    }

    [Theory]
    [InlineData("", "p", "a")]
    [InlineData("https://push.example/e", "", "a")]
    [InlineData("https://push.example/e", "p", "")]
    public void Register_RefusesAMissingTransportField(string endpoint, string p256, string auth)
        => Assert.Throws<System.ArgumentException>(() => PushSubscription.Register(Actor, endpoint, p256, auth, null, Now));

    [Fact]
    public void Register_RefusesAnOverlongEndpoint()
        => Assert.Throws<InvalidOperationException>(
            () => PushSubscription.Register(Actor, new string('x', PushSubscription.EndpointMaxLength + 1), "p", "a", null, Now));

    [Fact]
    public void Register_BlankDeviceBecomesNull()
        => Assert.Null(PushSubscription.Register(Actor, "https://push.example/e", "p", "a", "  ", Now).Device);
}
