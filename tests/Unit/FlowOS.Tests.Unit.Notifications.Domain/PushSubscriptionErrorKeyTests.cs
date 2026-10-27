// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// Audit #8612, Stage 4 — the exact keys and the exact boundary of PushSubscription's two domain errors, which PushSubscriptionTests asserts
// only by exception type. Endpoint validity (AUD-NOTI-003) is deliberately NOT here: that fix will change Register.
public sealed class PushSubscriptionErrorKeyTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("0f1c2d3e-4a5b-4c6d-8e7f-90a1b2c3d4e5"));
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
    private const string Endpoint = "https://push.example/ep-A";

    [Fact]
    public void Register_WithoutAnActor_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PushSubscription.Register(new PlatformActorId(Guid.Empty), Endpoint, "p", "a", null, Now));

        Assert.Equal("push_subscription.actor_required", ex.Message);
    }

    [Theory]
    [InlineData("endpoint")]
    [InlineData("p256dh")]
    [InlineData("auth")]
    [InlineData("device")]
    public void Register_WithAFieldOneOverItsLimit_ThrowsStableErrorCode(string field)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => RegisterWith(field, OverLimit(field)));

        Assert.Equal("push_subscription.field_too_long", ex.Message);
    }

    [Theory]
    [InlineData("endpoint")]
    [InlineData("p256dh")]
    [InlineData("auth")]
    [InlineData("device")]
    public void Register_WithAFieldExactlyAtItsLimit_IsAccepted(string field)
    {
        // The endpoint must also pass PushEndpointPolicy, so it is a real https URL padded out to the limit.
        const string prefix = "https://push.example/";
        var value = field == "endpoint"
            ? prefix + new string('x', PushSubscription.EndpointMaxLength - prefix.Length)
            : new string('x', LimitOf(field));
        var subscription = RegisterWith(field, value);

        Assert.NotNull(subscription);
    }

    [Fact]
    public void Refresh_WithAnOverlongKey_ThrowsStableErrorCode_AndKeepsTheStoredTransport()
    {
        var subscription = PushSubscription.Register(Actor, Endpoint, "old", "oldauth", "iPhone", Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => subscription.Refresh(new string('x', PushSubscription.KeyMaxLength + 1), "newauth", "iPad", Now.AddDays(1)));

        Assert.Equal("push_subscription.field_too_long", ex.Message);
        Assert.Equal("old", subscription.P256dh);
        Assert.Equal("oldauth", subscription.Auth);
        Assert.Equal("iPhone", subscription.Device);
        Assert.Equal(Now, subscription.LastSeenAtUtc);
    }

    private static int LimitOf(string field) => field switch
    {
        "endpoint" => PushSubscription.EndpointMaxLength,
        "device" => PushSubscription.DeviceMaxLength,
        _ => PushSubscription.KeyMaxLength,
    };

    private static string OverLimit(string field) => new('x', LimitOf(field) + 1);

    private static PushSubscription RegisterWith(string field, string value) => PushSubscription.Register(
        Actor,
        field == "endpoint" ? value : Endpoint,
        field == "p256dh" ? value : "p",
        field == "auth" ? value : "a",
        field == "device" ? value : null,
        Now);
}
