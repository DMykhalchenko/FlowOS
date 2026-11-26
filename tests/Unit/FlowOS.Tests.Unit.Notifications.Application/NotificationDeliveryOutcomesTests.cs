// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

/// <summary>#7553 / D34-O2 — the share of notifications delivered. No traffic is no figure, never 100 %.</summary>
public sealed class NotificationDeliveryOutcomesTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Share_IsDeliveredOverDeliveredPlusFinalFailures()
    {
        Assert.Equal(0.99m, new NotificationDeliveryOutcomes(99, 1).DeliveredShare);
    }

    [Fact]
    public void NothingSentAndNothingFailed_HasNoShare()
    {
        Assert.Null(new NotificationDeliveryOutcomes(0, 0).DeliveredShare);
    }

    [Fact]
    public void OnlyFailures_IsAKnownZeroShare()
    {
        Assert.Equal(0m, new NotificationDeliveryOutcomes(0, 4).DeliveredShare);
    }

    [Fact]
    public async Task Handler_ForwardsTheWindowToTheRepository()
    {
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        var expected = new NotificationDeliveryOutcomes(10, 2);
        notifications.CountDeliveryOutcomesAsync(Anchor.AddDays(-7), Anchor, default).ReturnsForAnyArgs(expected);

        var result = await new GetNotificationDeliveryOutcomesForOperatorHandler(notifications)
            .HandleAsync(new GetNotificationDeliveryOutcomesForOperatorQuery(Anchor.AddDays(-7), Anchor), CancellationToken.None);

        Assert.Equal(expected, result);
        await notifications.Received(1).CountDeliveryOutcomesAsync(Anchor.AddDays(-7), Anchor, Arg.Any<CancellationToken>());
    }
}
