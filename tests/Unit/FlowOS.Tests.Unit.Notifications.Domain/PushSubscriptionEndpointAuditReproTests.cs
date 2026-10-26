// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// Regression guard, fixed by #8653 — reproduction from the Notifications audit (#8612, docs/audit/notifications-audit.md).
// See NotificationRequestAuditReproTests for the convention: [Trait("KnownDefect", ...)] was written to fail before the fix,
// is never skipped or deleted, and the un-tagged test is a control that passes today.
public sealed class PushSubscriptionEndpointAuditReproTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("0f1c2d3e-4a5b-4c6d-8e7f-90a1b2c3d4e5"));
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    // AUD-NOTI-003 — the endpoint is a URL the server later POSTs to (VapidWebPushSender). Register checks only its
    // length, so a person can store a cleartext, loopback, link-local or private-network target.
    [Theory]
    [Trait("KnownDefect", "AUD-NOTI-003")]
    [InlineData("http://push.example/ep-A")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://127.0.0.1:8080/hook")]
    [InlineData("https://localhost/hook")]
    [InlineData("https://10.0.0.5/internal")]
    [InlineData("ftp://push.example/ep-A")]
    [InlineData("not a url")]
    public void Register_RefusesAnEndpointThatIsNotAnHttpsPushServiceUrl(string endpoint)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PushSubscription.Register(Actor, endpoint, "p256dh-key", "auth-secret", "iPhone", Now));

        Assert.StartsWith("push_subscription.", ex.Message);
    }

    // Control: a plausible push-service endpoint is accepted, so the theory above cannot be failing merely
    // because Register refuses every input.
    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc123")]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc123")]
    [InlineData("https://push.example/ep-A")]
    public void Control_Register_AcceptsAnHttpsPushServiceUrl(string endpoint)
    {
        var subscription = PushSubscription.Register(Actor, endpoint, "p256dh-key", "auth-secret", "iPhone", Now);

        Assert.Equal(endpoint, subscription.Endpoint);
    }
}
