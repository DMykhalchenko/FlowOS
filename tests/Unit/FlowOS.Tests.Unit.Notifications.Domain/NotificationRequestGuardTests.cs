// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// Audit #8612, Stage 4 — guards the aggregate states that no domain test named by key or by outcome. Each assertion is on the exact
// error key or on what the row keeps, never on "something threw".
public sealed class NotificationRequestGuardTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static NotificationRequest NewEmail(TenantId? tenant) => NotificationRequest.Create(
        tenant, NotificationChannel.Email, "booking.confirmed", $"actor:{Guid.NewGuid()}", "booking:gap-1",
        channelConfigured: true, duplicateRequest: false);

    [Fact]
    public void Create_WhenTheRequestIsADuplicate_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.confirmed", $"actor:{Guid.NewGuid()}", "booking:gap-1",
            channelConfigured: true, duplicateRequest: true));

        Assert.Equal("notification.duplicate_request", ex.Message);
    }

    [Fact]
    public void TenantId_OnARequestWithNoStudio_ThrowsStableErrorCode_WhileTheNullableViewAnswersNull()
    {
        var request = NewEmail(tenant: null);

        var ex = Assert.Throws<InvalidOperationException>(() => request.TenantId);

        Assert.Equal("notification.tenant_id_not_applicable_for_studioless_request", ex.Message);
        Assert.Null(request.TenantIdOrNull);
    }

    [Fact]
    public void TenantId_OnARequestWithAStudio_ReturnsThatStudio()
    {
        var tenant = TenantId.New();

        Assert.Equal(tenant, NewEmail(tenant).TenantId);
    }

    [Fact]
    public void MarkFailed_OnASentRow_IsRefused_AndTheDeliveryStands()
    {
        var request = NewEmail(TenantId.New());
        request.MarkSent("attempt-1", "provider-1", Now);

        var changed = request.MarkFailed("attempt-2", "email.smtp_error", Now.AddMinutes(1), willRetry: true);

        Assert.False(changed);
        Assert.Equal(NotificationDeliveryStatus.Sent, request.Status);
        Assert.Null(request.FailureCode);
        Assert.False(request.WillRetry);
        Assert.Equal(0, request.RetryCount);
        Assert.Empty(request.DomainEvents.OfType<NotificationFailed>());
    }

    [Fact]
    public void MarkSent_OnASentRow_WithAnotherAttemptKey_IsRefused_AndKeepsTheFirstDelivery()
    {
        var request = NewEmail(TenantId.New());
        request.MarkSent("attempt-1", "provider-1", Now);

        var changed = request.MarkSent("attempt-2", "provider-2", Now.AddMinutes(1));

        Assert.False(changed);
        Assert.Equal("provider-1", request.ProviderMessageId);
        Assert.Equal(Now, request.DeliveredAtUtc);
        Assert.Single(request.DomainEvents.OfType<NotificationSent>());
    }

    [Fact]
    public void MarkSent_WithTheSameAttemptKeyTwice_IsIdempotent()
    {
        var request = NewEmail(TenantId.New());

        var first = request.MarkSent("attempt-1", "provider-1", Now);
        var second = request.MarkSent("attempt-1", "provider-1", Now.AddSeconds(5));

        Assert.True(first);
        Assert.False(second);
        Assert.Single(request.DomainEvents.OfType<NotificationSent>());
    }

    // The attempt-key set is shared by all three outcomes, so a key already spent on a failed attempt is dead for a later send.
    // Pinned because DigestDispatchWorker reuses one constant key per row ("{Id}:digest") and works only while this set is not
    // persisted across loads (audit AUD-NOTI-020): a change here is a change to that worker, and this test is where it shows.
    [Fact]
    public void MarkSent_WithTheKeyOfAnEarlierFailedAttempt_IsIgnored_ByTheSharedKeySet()
    {
        var request = NewEmail(TenantId.New());
        request.MarkFailed("attempt-1", "email.smtp_error", Now, willRetry: true);

        var changed = request.MarkSent("attempt-1", "provider-1", Now.AddMinutes(1));

        Assert.False(changed);
        Assert.Equal(NotificationDeliveryStatus.Failed, request.Status);
        Assert.Empty(request.DomainEvents.OfType<NotificationSent>());
    }
}
