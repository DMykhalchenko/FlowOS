using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class NotificationRequestTests
{
    [Fact]
    public void Create_WithValidConfiguration_EmitsRequestedEvent()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Telegram,
            "booking.confirmation",
            "client:42",
            "booking:42:telegram",
            channelConfigured: true,
            duplicateRequest: false);

        Assert.Equal(NotificationDeliveryStatus.Requested, notification.Status);
        Assert.Single(notification.DomainEvents.OfType<NotificationRequested>());
    }

    // #3890 — never null, even when the caller passes nothing: callers (resolvers, dispatch workers)
    // must be able to trust Parameters without a null check.
    [Fact]
    public void Create_WithNoParametersSupplied_ExposesAnEmptyDictionaryRatherThanNull()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Telegram,
            "booking.confirmation",
            "client:42",
            "booking:42:telegram",
            channelConfigured: true,
            duplicateRequest: false);

        Assert.NotNull(notification.Parameters);
        Assert.Empty(notification.Parameters);
    }

    // Captured at REQUEST time, not resolved later: the entity carries exactly what Create was given, and
    // the domain event mirrors the same dictionary so a consumer of NotificationRequested sees it too.
    [Fact]
    public void Create_WithParameters_CapturesThemOnTheEntityAndTheEvent()
    {
        var parameters = new Dictionary<string, string> { ["Name"] = "Олена", ["ClassName"] = "Йога" };

        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Email,
            "booking.host_notified",
            "actor:" + Guid.NewGuid(),
            "booking:42:email",
            channelConfigured: true,
            duplicateRequest: false,
            parameters: parameters);

        Assert.Equal(parameters, notification.Parameters);
        var raised = Assert.Single(notification.DomainEvents.OfType<NotificationRequested>());
        Assert.Equal(parameters, raised.Parameters);
    }

    [Fact]
    public void Create_WhenChannelMissing_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            NotificationRequest.Create(
                TenantId.New(),
                NotificationChannel.Email,
                "booking.confirmation",
                "client:42",
                "booking:42:email",
                channelConfigured: false,
                duplicateRequest: false));

        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    [Fact]
    public void MarkFailed_ThenRetryMarkSent_RecordsBothEventsSafely()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Messenger,
            "attendance.no_show",
            "client:7",
            "attendance:7:messenger",
            channelConfigured: true,
            duplicateRequest: false);

        var failed = notification.MarkFailed("attempt-1", "provider.timeout", DateTimeOffset.UtcNow, willRetry: true);
        var sent = notification.MarkSent("attempt-2", "provider-message-123", DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.True(failed);
        Assert.True(sent);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal(1, notification.RetryCount);
        Assert.Single(notification.DomainEvents.OfType<NotificationFailed>());
        Assert.Single(notification.DomainEvents.OfType<NotificationSent>());
    }

    [Fact]
    public void MarkFailed_WithSameAttemptKey_IsIdempotent()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Email,
            "membership.expiring",
            "client:100",
            "membership:100:email",
            channelConfigured: true,
            duplicateRequest: false);

        var first = notification.MarkFailed("attempt-1", "provider.unavailable", DateTimeOffset.UtcNow, willRetry: true);
        var second = notification.MarkFailed("attempt-1", "provider.unavailable", DateTimeOffset.UtcNow.AddSeconds(5), willRetry: true);

        Assert.True(first);
        Assert.False(second);
        Assert.Single(notification.DomainEvents.OfType<NotificationFailed>());
    }

    // #3672 — the row must say whether another attempt is coming, because Status cannot: MarkFailed sets
    // Failed on EVERY failed attempt. Before this, `willRetry` was passed in, announced in the event, and
    // dropped — so a reader (including the person the notification is for) could not tell a dead delivery
    // from a live one, and the notification centre showed both as ordinary notifications.
    //
    // The two cases are asserted together on purpose. Either alone passes for a flag that is stuck: with
    // only the true case, `WillRetry = true` always would pass; with only the false case, so would a field
    // that is never written at all.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MarkFailed_KeepsTheDispatchersRetryVerdictOnTheRow(bool willRetry)
    {
        var notification = NewRequest();

        notification.MarkFailed("attempt-1", "notification.recipient_not_resolved", DateTimeOffset.UtcNow, willRetry);

        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(willRetry, notification.WillRetry);
    }

    // A delivery that failed and then succeeded must not leave a flag claiming an attempt is still owed —
    // MarkSent already clears FailedAtUtc and FailureCode, and this belongs with them.
    [Fact]
    public void MarkSent_AfterAFailedAttempt_ClearsTheRetryVerdict()
    {
        var notification = NewRequest();
        notification.MarkFailed("attempt-1", "provider.timeout", DateTimeOffset.UtcNow, willRetry: true);

        // Control: the flag really was set, so the assertion below cannot pass on a field that was never
        // written in the first place.
        Assert.True(notification.WillRetry);

        notification.MarkSent("attempt-2", "provider-message-123", DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.False(notification.WillRetry);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
    }

    // A row that never failed is not "not retrying" in any interesting sense — it simply has no verdict.
    // Pinned so the terminal question stays `Status == Failed && !WillRetry` rather than `!WillRetry`,
    // which would read every freshly created notification as a failed delivery.
    [Fact]
    public void ANewRequest_HasNoRetryVerdict_AndIsNotFailed()
    {
        var notification = NewRequest();

        Assert.False(notification.WillRetry);
        Assert.NotEqual(NotificationDeliveryStatus.Failed, notification.Status);
    }

    private static NotificationRequest NewRequest() => NotificationRequest.Create(
        TenantId.New(),
        NotificationChannel.Telegram,
        "booking.confirmed",
        "client:7",
        "booking:7:telegram",
        channelConfigured: true,
        duplicateRequest: false);

    // #3679 — an in-app notification is delivered by EXISTING: no transport, no dispatcher, nothing that
    // could ever advance it later. Leaving it Requested is what made the old Messenger channel a row that
    // no status could reach, and after #3672 the centre would render it as «Sending…» forever.
    [Fact]
    public void ANewInAppRequest_IsAlreadyDelivered()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.InApp, "onboarding.first_booking",
            "actor:9", "first-run", channelConfigured: true, duplicateRequest: false);

        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.NotNull(notification.DeliveredAtUtc);
    }

    // The control that makes the case above mean something: a DISPATCHED channel must still start at
    // Requested and wait for its worker. Without this, marking every channel Sent on creation would pass.
    [Theory]
    [InlineData(NotificationChannel.Telegram)]
    [InlineData(NotificationChannel.Email)]
    [InlineData(NotificationChannel.Messenger)]
    public void ANewRequestOnADispatchedChannel_StillWaitsForItsWorker(NotificationChannel channel)
    {
        var notification = NotificationRequest.Create(
            TenantId.New(), channel, "booking.confirmed",
            "client:9", "booking:9", channelConfigured: true, duplicateRequest: false);

        Assert.Equal(NotificationDeliveryStatus.Requested, notification.Status);
        Assert.Null(notification.DeliveredAtUtc);
    }

    // The ordinal trap, pinned. `channel` is persisted as the integer, so inserting a value in the middle
    // silently relabels rows already in the database — no exception, no migration to point at (AGENTS.md;
    // it cost us OccurrenceStatus, #3087). This asserts the NUMBERS, not the order of declaration, so a
    // reordering that looks harmless in the source fails here instead of in production data.
    [Fact]
    public void NotificationChannelOrdinals_AreFixed()
    {
        Assert.Equal(1, (int)NotificationChannel.Telegram);
        Assert.Equal(2, (int)NotificationChannel.Email);
        Assert.Equal(3, (int)NotificationChannel.Messenger);
        Assert.Equal(4, (int)NotificationChannel.InApp);
    }
}
