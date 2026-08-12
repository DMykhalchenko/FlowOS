using System.Reflection;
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

    // #4009 — four of the seven admin-catalogued templates are explicitly not keyed to a business
    // entity (a broadcast schedule/booking-list nudge), so the UI legitimately sends "". Before this
    // fix, NotificationRequest.Create demanded a non-blank CorrelationKey unconditionally — the domain's
    // own guard disagreed with the UI's RequiresCorrelationKey flag, and the domain won, so none of
    // those four templates could ever be sent through the admin form.
    [Fact]
    public void Create_WithEmptyCorrelationKey_Succeeds()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Telegram,
            "telegram.schedule.no_slots",
            "client:42",
            string.Empty,
            channelConfigured: true,
            duplicateRequest: false);

        Assert.Equal(string.Empty, notification.CorrelationKey);
        Assert.Equal(NotificationDeliveryStatus.Requested, notification.Status);
    }

    // The control for the fix above: a genuinely missing argument must still fail loudly rather than
    // silently persisting a null into a NOT NULL column.
    [Fact]
    public void Create_WithNullCorrelationKey_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            NotificationRequest.Create(
                TenantId.New(),
                NotificationChannel.Telegram,
                "telegram.schedule.no_slots",
                "client:42",
                null!,
                channelConfigured: true,
                duplicateRequest: false));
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

    // #3915 — a captured recipient address is personal data carried for one job: reaching someone whose
    // account may not exist by send time. These three tests are the whole retention bound. They are
    // written against the OBSERVABLE state (the key is gone / still there) rather than against the
    // private method, so deleting the call and keeping the method still fails them.
    [Fact]
    public void MarkSent_ForgetsTheCapturedAddress()
    {
        var notification = ANotificationCarrying("olena@example.com");

        notification.MarkSent("attempt:1", "provider:1", DateTimeOffset.UtcNow);

        Assert.DoesNotContain(NotificationParameterKeys.RecipientAddress, notification.Parameters.Keys);
    }

    [Fact]
    public void MarkFailed_WithNoRetryComing_ForgetsTheCapturedAddress()
    {
        var notification = ANotificationCarrying("olena@example.com");

        notification.MarkFailed("attempt:1", "smtp_permanent", DateTimeOffset.UtcNow, willRetry: false);

        Assert.DoesNotContain(NotificationParameterKeys.RecipientAddress, notification.Parameters.Keys);
    }

    [Fact]
    public void MarkFailed_WithARetryStillComing_KeepsTheCapturedAddress()
    {
        // Dropping it here would strand the very delivery the capture exists for: the next attempt would
        // fall back to a send-time lookup against an account that may already be gone.
        var notification = ANotificationCarrying("olena@example.com");

        notification.MarkFailed("attempt:1", "smtp_transient", DateTimeOffset.UtcNow, willRetry: true);

        Assert.Equal("olena@example.com", notification.Parameters[NotificationParameterKeys.RecipientAddress]);
    }

    [Fact]
    public void ForgettingTheAddress_LeavesEveryOtherParameterAlone()
    {
        // Every other key is template data, and a notification re-read later must still render.
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Email,
            "privacy.deletion_completed",
            "actor:42",
            "privacy:42",
            channelConfigured: true,
            duplicateRequest: false,
            parameters: new Dictionary<string, string>
            {
                [NotificationParameterKeys.RecipientAddress] = "olena@example.com",
                ["Name"] = "Olena",
            });

        notification.MarkSent("attempt:1", "provider:1", DateTimeOffset.UtcNow);

        Assert.Equal("Olena", notification.Parameters["Name"]);
        Assert.DoesNotContain(NotificationParameterKeys.RecipientAddress, notification.Parameters.Keys);
    }

    [Fact]
    public void TheRequestedEvent_CarriesNoRecipientAddress()
    {
        // The scrub bounds the copy on the ROW. This event goes to the outbox in the same transaction and
        // nothing purges outbox payloads, so an address left in it would outlive the scrub indefinitely —
        // the retention bound would hold everywhere except the one table that keeps everything.
        var notification = ANotificationCarrying("olena@example.com");

        var requested = Assert.Single(notification.DomainEvents.OfType<NotificationRequested>());
        Assert.DoesNotContain(NotificationParameterKeys.RecipientAddress, requested.Parameters.Keys);
    }

    // #3942 — reproduces the exact shape of the production defect, not a constructed approximation of it.
    // EF Core does not invoke a value converter for a NULL provider column by default, so a row whose
    // "parameters" column is NULL materializes with the backing field left at CLR default (null), never
    // going through the constructor or any setter this test could otherwise drive. Setting the backing
    // field directly is what actually happened to the entity that broke TelegramNotificationDispatchWorker
    // on staging — going through the public API instead would test a state EF never produces.
    private static void SimulateEfMaterializationWithNullParametersColumn(NotificationRequest notification)
    {
        var field = typeof(NotificationRequest).GetField(
            "<Parameters>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException(
                "Parameters backing field not found by convention — the auto-property shape changed; " +
                "update this reflection target to match.");

        field.SetValue(notification, null);
        Assert.Null(notification.Parameters); // control: the injection actually landed before we assert the fix
    }

    [Fact]
    public void MarkFailed_WithNoRetryComing_WhenParametersColumnWasNull_DoesNotThrow()
    {
        var notification = NewRequest();
        SimulateEfMaterializationWithNullParametersColumn(notification);

        var result = notification.MarkFailed("attempt:1", "notification.recipient_not_resolved", DateTimeOffset.UtcNow, willRetry: false);

        Assert.True(result);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.NotNull(notification.Parameters);
        Assert.Empty(notification.Parameters);
    }

    // The row this bug actually hit kept retrying (willRetry: true never reaches ForgetRecipientAddress in
    // the old code path — it's the willRetry: false branch that crashed), but MarkSent unconditionally
    // calls ForgetRecipientAddress too, so the same null must not crash a delivery that eventually succeeds.
    [Fact]
    public void MarkSent_WhenParametersColumnWasNull_DoesNotThrow()
    {
        var notification = NewRequest();
        SimulateEfMaterializationWithNullParametersColumn(notification);

        var result = notification.MarkSent("attempt:1", "provider:1", DateTimeOffset.UtcNow);

        Assert.True(result);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.NotNull(notification.Parameters);
        Assert.Empty(notification.Parameters);
    }

    private static NotificationRequest ANotificationCarrying(string address) =>
        NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Email,
            "privacy.deletion_completed",
            "actor:42",
            "privacy:42",
            channelConfigured: true,
            duplicateRequest: false,
            parameters: new Dictionary<string, string> { [NotificationParameterKeys.RecipientAddress] = address });
}
