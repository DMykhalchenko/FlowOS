// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// DEC-305 / DEC-306 (#7559) — «Повторити зараз» and «Відкинути» on a failed delivery, each with the operator's reason.
public sealed class NotificationRequestOperatorActionTests
{
    private static readonly DateTimeOffset FailedAt = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = FailedAt.AddMinutes(30);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private static NotificationRequest Failed(
        NotificationChannel channel = NotificationChannel.Telegram, bool willRetry = false, IReadOnlyDictionary<string, string>? parameters = null)
    {
        var n = NotificationRequest.Create(
            TenantId.New(), channel, "booking.reminder", "client:" + Guid.NewGuid(), "slot:1:" + channel,
            channelConfigured: true, duplicateRequest: false, parameters: parameters);
        n.MarkFailed("attempt-1", "telegram.bot_blocked", FailedAt, willRetry);
        n.ClearDomainEvents();
        return n;
    }

    [Fact]
    public void RetryByOperator_PutsTheDeliveryBackForOneMoreAttemptNow_KeepingTheCount()
    {
        var n = Failed();

        n.RetryByOperator(Operator, "  Номер виправлено власником  ", Now);

        Assert.Equal(NotificationDeliveryStatus.Requested, n.Status);
        Assert.True(n.IsDeliveryInFlight);
        Assert.Null(n.DeferUntilUtc);
        Assert.Equal(1, n.RetryCount);
        var e = Assert.Single(n.DomainEvents.OfType<NotificationRetriedByOperator>());
        Assert.Equal(Operator, e.OperatorId);
        Assert.Equal("Номер виправлено власником", e.Reason);
        Assert.Equal(n.Id, e.NotificationId);
    }

    [Fact]
    public void DiscardByOperator_StopsTheDeliveryForGood_AndStampsIt()
    {
        var n = Failed(willRetry: true);

        n.DiscardByOperator(Operator, "Клієнт видалив акаунт", Now);

        Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
        Assert.False(n.WillRetry);
        Assert.False(n.IsDeliveryInFlight);
        Assert.Equal(Now, n.DiscardedAtUtc);
        var e = Assert.Single(n.DomainEvents.OfType<NotificationDiscardedByOperator>());
        Assert.Equal("Клієнт видалив акаунт", e.Reason);
    }

    [Fact]
    public void DiscardByOperator_DropsTheCapturedAddress_AsAnyTerminalFailureDoes()
    {
        var n = Failed(NotificationChannel.Email, willRetry: true,
            parameters: new Dictionary<string, string> { [NotificationParameterKeys.RecipientAddress] = "a@example.com", ["Name"] = "Олена" });

        n.DiscardByOperator(Operator, "Скринька не існує", Now);

        Assert.False(n.Parameters.ContainsKey(NotificationParameterKeys.RecipientAddress));
        Assert.Equal("Олена", n.Parameters["Name"]);
    }

    [Theory]
    [InlineData(OperatorAction.Retry)]
    [InlineData(OperatorAction.Discard)]
    public void WithoutAReason_NothingChanges(OperatorAction action)
    {
        var n = Failed();

        var ex = Assert.Throws<InvalidOperationException>(() => Act(n, action, "   "));

        Assert.Equal("notification.operator_reason_required", ex.Message);
        Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
        Assert.Null(n.DiscardedAtUtc);
        Assert.Empty(n.DomainEvents);
    }

    [Theory]
    [InlineData(OperatorAction.Retry)]
    [InlineData(OperatorAction.Discard)]
    public void ADeliveredRow_IsRefused(OperatorAction action)
    {
        var n = Failed(willRetry: true);
        n.MarkSent("attempt-2", "msg-1", Now);
        n.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => Act(n, action, "reason"));

        Assert.Equal("notification.not_failed", ex.Message);
        Assert.Empty(n.DomainEvents);
    }

    [Theory]
    [InlineData(OperatorAction.Retry)]
    [InlineData(OperatorAction.Discard)]
    public void ADiscardedRow_IsRefused(OperatorAction action)
    {
        var n = Failed();
        n.DiscardByOperator(Operator, "first", Now);
        n.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => Act(n, action, "second"));

        Assert.Equal("notification.not_failed", ex.Message);
        Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
        Assert.Empty(n.DomainEvents);
    }

    [Fact]
    public void ARowStillWaitingToGo_IsRefused()
    {
        var n = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.reminder", "actor:" + Guid.NewGuid(), "slot:1:email",
            channelConfigured: true, duplicateRequest: false);

        var ex = Assert.Throws<InvalidOperationException>(() => n.RetryByOperator(Operator, "reason", Now));

        Assert.Equal("notification.not_failed", ex.Message);
    }

    // The push lines are dropped with the address once no attempt is coming (#3915): a retry would send an empty push.
    [Fact]
    public void RetryByOperator_OfAPushWhoseLinesAreGone_IsRefused()
    {
        var n = Failed(NotificationChannel.WebPush, willRetry: false,
            parameters: new Dictionary<string, string> { [NotificationParameterKeys.PushTitle] = "T", [NotificationParameterKeys.PushBody] = "B" });

        var ex = Assert.Throws<InvalidOperationException>(() => n.RetryByOperator(Operator, "reason", Now));

        Assert.Equal("notification.retry_content_gone", ex.Message);
        Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
    }

    [Fact]
    public void RetryByOperator_OfAPushThatStillHasItsLines_IsAllowed()
    {
        var n = Failed(NotificationChannel.WebPush, willRetry: true,
            parameters: new Dictionary<string, string> { [NotificationParameterKeys.PushTitle] = "T", [NotificationParameterKeys.PushBody] = "B" });

        n.RetryByOperator(Operator, "reason", Now);

        Assert.Equal(NotificationDeliveryStatus.Requested, n.Status);
    }

    // After a retry the dispatcher records the next attempt as usual: a new key, the count moves on.
    [Fact]
    public void AfterARetry_TheNextFailureIsRecordedLikeAnyOther()
    {
        var n = Failed();
        n.RetryByOperator(Operator, "reason", Now);

        Assert.True(n.MarkFailed("attempt-2", "telegram.bot_blocked", Now.AddMinutes(1), willRetry: false));

        Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
        Assert.Equal(2, n.RetryCount);
    }

    public enum OperatorAction
    {
        Retry,
        Discard,
    }

    private static void Act(NotificationRequest n, OperatorAction action, string reason)
    {
        if (action == OperatorAction.Retry)
            n.RetryByOperator(Operator, reason, Now);
        else
            n.DiscardByOperator(Operator, reason, Now);
    }
}
