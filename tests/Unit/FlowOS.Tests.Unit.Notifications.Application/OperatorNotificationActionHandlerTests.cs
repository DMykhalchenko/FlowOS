// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// DEC-305 / DEC-306 (#7559) — the handler finds the delivery, applies the operator's action at the clock's instant and saves once.
public sealed class OperatorNotificationActionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 11, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private readonly IPlatformAdminNotificationRepository _repository = Substitute.For<IPlatformAdminNotificationRepository>();

    private OperatorNotificationActionHandler Handler() => new(_repository, new FixedClock(Now));

    private NotificationRequest Stored()
    {
        var n = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.reminder", "actor:" + Guid.NewGuid(), "slot:1:email",
            channelConfigured: true, duplicateRequest: false);
        n.MarkFailed("attempt-1", "email.mailbox_rejected", Now.AddHours(-1), willRetry: false);
        n.ClearDomainEvents();
        _repository.FindForOperatorAsync(n.Id, Arg.Any<CancellationToken>()).Returns(n);
        return n;
    }

    [Fact]
    public async Task Discard_StampsAtTheClocksInstant_AndSavesOnce()
    {
        var n = Stored();

        await Handler().HandleAsync(new OperatorNotificationActionCommand(n.Id.Value, OperatorNotificationAction.Discard, Operator, "reason"), default);

        Assert.Equal(Now, n.DiscardedAtUtc);
        Assert.Equal(Now, Assert.Single(n.DomainEvents.OfType<NotificationDiscardedByOperator>()).OccurredAtUtc);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_PutsTheDeliveryBack_AndSavesOnce()
    {
        var n = Stored();

        await Handler().HandleAsync(new OperatorNotificationActionCommand(n.Id.Value, OperatorNotificationAction.RetryNow, Operator, "reason"), default);

        Assert.Equal(NotificationDeliveryStatus.Requested, n.Status);
        Assert.Single(n.DomainEvents.OfType<NotificationRetriedByOperator>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnknownDelivery_IsRefused_AndNothingIsSaved()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(
            new OperatorNotificationActionCommand(Guid.NewGuid(), OperatorNotificationAction.RetryNow, Operator, "reason"), default));

        Assert.Equal("notification.not_found", ex.Message);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefusedAction_SavesNothing()
    {
        var n = Stored();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(
            new OperatorNotificationActionCommand(n.Id.Value, OperatorNotificationAction.Discard, Operator, " "), default));

        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
