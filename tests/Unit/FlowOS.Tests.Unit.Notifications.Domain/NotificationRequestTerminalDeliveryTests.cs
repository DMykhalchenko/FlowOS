// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #12074 — a late provider confirmation or a dispatcher retry does not reopen a delivery that is over.
public sealed class NotificationRequestTerminalDeliveryTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static NotificationRequest Requested() =>
        NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Telegram, "booking.reminder", "client:" + Guid.NewGuid(), "slot:1:telegram",
            channelConfigured: true, duplicateRequest: false);

    private static NotificationRequest Undeliverable()
    {
        var n = Requested();
        n.MarkUndeliverable("attempt-1", "telegram.not_linked", At);
        n.ClearDomainEvents();
        return n;
    }

    private static NotificationRequest Discarded()
    {
        var n = Requested();
        n.MarkFailed("attempt-1", "telegram.bot_blocked", At, willRetry: false);
        n.DiscardByOperator(PlatformActorId.New(), "Клієнт видалив акаунт", At.AddMinutes(5));
        n.ClearDomainEvents();
        return n;
    }

    private static NotificationRequest ErasedAfterFailure()
    {
        var n = Requested();
        n.MarkFailed("attempt-1", "telegram.bot_blocked", At, willRetry: false);
        Assert.True(n.Anonymise());
        n.ClearDomainEvents();
        return n;
    }

    private static NotificationRequest ErasedAfterSent()
    {
        var n = Requested();
        n.MarkSent("attempt-1", "provider-1", At);
        Assert.True(n.Anonymise());
        n.ClearDomainEvents();
        return n;
    }

    public static TheoryData<string> ClosedRows() => new() { "undeliverable", "discarded", "erased-failed", "erased-sent" };

    private static NotificationRequest Closed(string kind) => kind switch
    {
        "undeliverable" => Undeliverable(),
        "discarded" => Discarded(),
        "erased-failed" => ErasedAfterFailure(),
        "erased-sent" => ErasedAfterSent(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(ClosedRows))]
    public void MarkSent_OnAClosedDelivery_ChangesNothingAndRaisesNothing(string kind)
    {
        var n = Closed(kind);
        var status = n.Status;
        var failureCode = n.FailureCode;

        Assert.False(n.MarkSent("attempt-late", "provider-late", At.AddHours(1)));

        Assert.Equal(status, n.Status);
        Assert.Equal(failureCode, n.FailureCode);
        Assert.NotEqual("provider-late", n.ProviderMessageId);
        Assert.Empty(n.DomainEvents);
    }

    [Theory]
    [MemberData(nameof(ClosedRows))]
    public void MarkFailed_OnAClosedDelivery_ChangesNothingAndRaisesNothing(string kind)
    {
        var n = Closed(kind);
        var status = n.Status;
        var retries = n.RetryCount;

        Assert.False(n.MarkFailed("attempt-late", "telegram.timeout", At.AddHours(1), willRetry: true));

        Assert.Equal(status, n.Status);
        Assert.Equal(retries, n.RetryCount);
        Assert.False(n.WillRetry);
        Assert.Empty(n.DomainEvents);
    }

    [Theory]
    [MemberData(nameof(ClosedRows))]
    public void MarkUndeliverable_OnAClosedDelivery_ChangesNothingAndRaisesNothing(string kind)
    {
        var n = Closed(kind);
        var status = n.Status;
        var failureCode = n.FailureCode;

        Assert.False(n.MarkUndeliverable("attempt-late", "telegram.not_linked_again", At.AddHours(1)));

        Assert.Equal(status, n.Status);
        Assert.Equal(failureCode, n.FailureCode);
        Assert.Empty(n.DomainEvents);
    }

    [Fact]
    public void MarkSent_OnAFailureNobodyActedOn_StillRecordsTheLateDelivery()
    {
        var n = Requested();
        n.MarkFailed("attempt-1", "telegram.timeout", At, willRetry: false);
        n.ClearDomainEvents();

        Assert.True(n.MarkSent("attempt-2", "provider-2", At.AddMinutes(1)));

        Assert.Equal(NotificationDeliveryStatus.Sent, n.Status);
        Assert.Null(n.FailureCode);
    }
}
