// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

/// <summary>#5988 — a thin pass-through: pins the window it forwards, not the repository's own grouping.</summary>
public sealed class ListFailedNotificationsForOperatorHandlerTests
{
    [Fact]
    public async Task ReturnsWhateverTheRepositoryGroups()
    {
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        var from = DateTimeOffset.UtcNow.AddDays(-30);
        var to = DateTimeOffset.UtcNow;
        var groups = new List<NotificationFailureGroup>
        {
            new(Guid.NewGuid(), NotificationChannel.Telegram, "chat_not_found", 3, to),
        };
        notifications.ListFailureGroupsAsync(from, to, default).ReturnsForAnyArgs(groups);

        var result = await new ListFailedNotificationsForOperatorHandler(notifications)
            .HandleAsync(new ListFailedNotificationsForOperatorQuery(from, to), CancellationToken.None);

        Assert.Same(groups, result);
        await notifications.Received(1).ListFailureGroupsAsync(from, to, Arg.Any<CancellationToken>());
    }
}
