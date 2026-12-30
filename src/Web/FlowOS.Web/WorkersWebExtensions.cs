// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Options;
using FlowOS.Web.Notifications;

namespace FlowOS.Web;

/// <summary>Hosted services and heartbeat workers start in registration order, and registrations of other hosted services (the modules' Infrastructure, the outbox wake, the analytics projection) are interleaved with them, so the block is several methods called at their original places (#11377).</summary>
public static class WorkersWebExtensions
{
    public static IServiceCollection AddWorkersWebPart1(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHeartbeatWorker<TelegramNotificationDispatchWorker>(
            "notifications-telegram-dispatch", TelegramNotificationDispatchWorker.PollInterval);

        // #3710 — the Messenger channel's dispatcher. Registered here rather than in the module, like Telegram's:
        // composing Notifications with Messenger is a Web-layer job, since module Application projects never
        // reference each other directly.
        services.AddHeartbeatWorker<FlowOS.Web.Notifications.MessengerNotificationDispatchWorker>(
            "notifications-messenger-dispatch", FlowOS.Web.Notifications.MessengerNotificationDispatchWorker.PollInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.EmailNotificationDispatchWorker>(
            "notifications-email-dispatch", FlowOS.Web.Notifications.EmailNotificationDispatchWorker.CycleInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.WebPushNotificationDispatchWorker>(
            "notifications-webpush-dispatch", FlowOS.Web.Notifications.WebPushNotificationDispatchWorker.CycleInterval);

        // #2862 — batches digest-flagged notifications into one email per recipient (the per-item workers skip them).
        services.AddHeartbeatWorker<FlowOS.Web.Notifications.DigestDispatchWorker>(
            "notifications-digest-dispatch", FlowOS.Web.Notifications.DigestDispatchWorker.CycleInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.DemandDigestLineWorker>(
            "notifications-demand-digest-line", FlowOS.Web.Notifications.DemandDigestLineWorker.CycleInterval);

        // #2602 — the clock behind the waitlist: a promotion that lapses must free its seat for the next person,
        // and nobody opening a page is what makes that happen.
        services.AddHeartbeatWorker<FlowOS.Web.Booking.WaitlistPromotionExpiryWorker>(
            "booking-waitlist-promotion-expiry", FlowOS.Web.Booking.WaitlistPromotionExpiryWorker.SweepInterval);

        // #7349 — «Потребує дії»: an item whose deadline passed closes as Expired.
        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.ActionItemExpiryWorker>(
            "notifications-action-item-expiry", FlowOS.Web.Notifications.ActionItems.ActionItemExpiryWorker.SweepInterval);

        // #7422 / DEC-255 D21-K11 — a hosting request left Pending past the class start is moved to Expired.
        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.SlotHostingRequestExpirySweeper>(
            "scheduling-slot-hosting-request-expiry", FlowOS.Web.Notifications.ActionItems.SlotHostingRequestExpirySweeper.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.SubstitutionRequestExpirySweeper>(
            "scheduling-substitution-request-expiry", FlowOS.Web.Notifications.ActionItems.SubstitutionRequestExpirySweeper.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.JoinOnlineHostItemService>(
            "notifications-join-online-host-item", FlowOS.Web.Notifications.ActionItems.JoinOnlineHostItemService.SweepInterval);

        // #5394 — an unconditional proof-of-life line for the log pipeline itself, so its absence in
        // Loki/podman logs is the signal rather than something inferred from the silence of business workers.
        services.AddHeartbeatWorker<FlowOS.Web.Observability.LoggingHeartbeatWorker>(
            "logging-heartbeat", FlowOS.Web.Observability.LoggingHeartbeatWorker.HeartbeatInterval);

        return services;
    }

    public static IServiceCollection AddWorkersWebPart2(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHeartbeatWorker<FlowOS.Web.Seeding.StandGenerationPurgeService>("stand-generation-purge", FlowOS.Web.Seeding.StandGenerationPurgeService.CheckInterval);

        // #6234 — an unanswered request whose window has passed stops counting against the spam cap.
        services.AddHeartbeatWorker<FlowOS.Web.Relationships.SessionInterestExpiryWorker>(
            "relationships-session-interest-expiry", FlowOS.Web.Relationships.SessionInterestExpiryWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.TeacherSeekExpiryWorker>(
            "relationships-teacher-seek-expiry", FlowOS.Web.Relationships.TeacherSeekExpiryWorker.SweepInterval);

        // #12320 — a teacher's «Шукаю зал» request nobody withdrew stops showing to hosts after its 30 days.
        services.AddHeartbeatWorker<FlowOS.Web.Leasing.HallSeekExpiryWorker>(
            "leasing-hall-seek-expiry", FlowOS.Web.Leasing.HallSeekExpiryWorker.SweepInterval);

        // #7558 — an announced legal version becomes the one in force at its date.
        services.AddHeartbeatWorker<FlowOS.Web.Legal.LegalDocumentActivationWorker>(
            "legal-document-activation", FlowOS.Web.Legal.LegalDocumentActivationWorker.SweepInterval);

        // #13859 — new and changed addresses of the sitemap, announced to the search engines.
        services.AddHeartbeatWorker<FlowOS.Web.SEO.IndexNow.IndexNowSitemapWorker>(
            "indexnow-sitemap", FlowOS.Web.SEO.IndexNow.IndexNowSitemapWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Memberships.MembershipGiftExpiryWorker>(
            "memberships-gift-expiry", FlowOS.Web.Memberships.MembershipGiftExpiryWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.CollaborationRecommendationExpiryWorker>(
            "relationships-collaboration-recommendation-expiry", FlowOS.Web.Relationships.CollaborationRecommendationExpiryWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.ContactRequestExpiryWorker>(
            "relationships-contact-request-expiry", FlowOS.Web.Relationships.ContactRequestExpiryWorker.SweepInterval);

        // #12603 (D52-X88) — a teacher gift order nobody confirmed lapses after seven days.
        services.AddHeartbeatWorker<FlowOS.Web.Memberships.TeacherGiftOrderLapseWorker>(
            "memberships-teacher-gift-order-lapse", FlowOS.Web.Memberships.TeacherGiftOrderLapseWorker.SweepInterval);

        // #9392 (DEC-445) — a shop order nobody paid lapses after three days.
        services.AddHeartbeatWorker<FlowOS.Web.Payments.ShopOrderPaymentLapseWorker>(
            "shop-order-payment-lapse", FlowOS.Web.Payments.ShopOrderPaymentLapseWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Memberships.TeacherGiftExpiryWorker>(
            "memberships-teacher-gift-expiry", FlowOS.Web.Memberships.TeacherGiftExpiryWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.SeekMatchWorker>(
            "relationships-seek-match", FlowOS.Web.Relationships.SeekMatchWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.TeacherSeekMatchWorker>(
            "relationships-teacher-seek-match", FlowOS.Web.Relationships.TeacherSeekMatchWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.ContactOfferWorker>(
            "relationships-contact-offer", FlowOS.Web.Relationships.ContactOfferWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Relationships.TeacherInvitationRetentionWorker>(
            "relationships-teacher-invitation-retention", FlowOS.Web.Relationships.TeacherInvitationRetentionWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.NotificationRetentionWorker>(
            "notifications-retention", FlowOS.Web.Notifications.NotificationRetentionWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.RefundOwedActionItemBackfillWorker>(
            "refund-owed-action-item-backfill", FlowOS.Web.Notifications.ActionItems.RefundOwedActionItemBackfillWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Scheduling.ConfidentialDefaultBackfillWorker>(
            "confidential-default-backfill", FlowOS.Web.Scheduling.ConfidentialDefaultBackfillWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Media.PublicPagePhotoRepublishWorker>(
            "public-page-photo-republish", FlowOS.Web.Media.PublicPagePhotoRepublishWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Scheduling.AlarmConsumerService>(
            "scheduling-alarm-consumer",
            sp => sp.GetRequiredService<IOptions<FlowOS.Modules.Integrations.Infrastructure.AirAlarm.AirAlarmOptions>>().Value.ConsumerInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Scheduling.AlarmTransferService>(
            "scheduling-alarm-transfer",
            sp => sp.GetRequiredService<IOptions<FlowOS.Web.Scheduling.AlarmTransferOptions>>().Value.PollInterval);

        // The interval is resolved from options, not from a literal here: ClassLifecycleOptions.PollInterval is
        // configurable, and a staleness threshold derived from the default would be wrong wherever it is overridden.
        services.AddHeartbeatWorker<FlowOS.Web.Attendance.ClassLifecycleService>(
            "attendance-class-lifecycle",
            sp => sp.GetRequiredService<IOptions<FlowOS.Web.Attendance.ClassLifecycleOptions>>().Value.PollInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Attendance.UnclosedOccurrenceReminderService>(
            "attendance-unclosed-occurrence-reminder",
            FlowOS.Web.Attendance.UnclosedOccurrenceReminderService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ParticipantReminderService>(
            "notifications-participant-reminder", FlowOS.Web.Notifications.ParticipantReminderService.SweepInterval);

        services.AddHostedService<FlowOS.Web.WhatsNew.ReleasePublicationWorker>();

        services.AddHeartbeatWorker<OutboxDrainWorker>("outbox-drain", OutboxDrainWorker.DrainInterval);

        return services;
    }

    public static IServiceCollection AddWorkersWebPart3(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHeartbeatWorker<PersonalDataProjectionWorker>(
            "personal-data-projection", PersonalDataProjectionWorker.ResolutionInterval);

        return services;
    }

    public static IServiceCollection AddWorkersWebPart4(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.ClassPlaceItemService>(
            "notifications-class-place-item", FlowOS.Web.Notifications.ActionItems.ClassPlaceItemService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.WalkInUnmarkedItemService>(
            "notifications-walk-in-unmarked-item", FlowOS.Web.Notifications.ActionItems.WalkInUnmarkedItemService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Scheduling.MinBookingsCancelService>(
            "scheduling-min-bookings-cancel", FlowOS.Web.Scheduling.MinBookingsCancelService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Scheduling.LowAttendanceWarningService>(
            "scheduling-low-attendance-warning", FlowOS.Web.Scheduling.LowAttendanceWarningService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.PaymentAwaitingPastClassService>(
            "notifications-payment-awaiting-past-class", FlowOS.Web.Notifications.ActionItems.PaymentAwaitingPastClassService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.PractitionerMoneySpaceItemService>(
            "notifications-practitioner-money-space-items", FlowOS.Web.Notifications.ActionItems.PractitionerMoneySpaceItemService.SweepInterval);

        services.AddHeartbeatWorker<SessionInterestEmailFallbackService>(
            "notifications-session-interest-email-fallback", SessionInterestEmailFallbackService.SweepInterval);

        services.AddHeartbeatWorker<CollaborationRecommendationEmailFallbackService>(
            "notifications-collaboration-recommendation-email-fallback", CollaborationRecommendationEmailFallbackService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Payments.PaymentReminderService>(
            "payment-checkout-abandoned-reminder", FlowOS.Web.Payments.PaymentReminderService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Privacy.UnansweredPrivacyRequestSweepWorker>(
            "privacy-unanswered-request-sweep", FlowOS.Web.Privacy.UnansweredPrivacyRequestSweepWorker.SweepInterval);

        // #4678 — begins assembly for a DataExport request the outbox never delivered to a subscriber.
        services.AddHeartbeatWorker<FlowOS.Web.Privacy.OrphanedDataExportRequestSweepWorker>(
            "privacy-orphaned-export-request-sweep", FlowOS.Web.Privacy.OrphanedDataExportRequestSweepWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Integrations.CalendarSyncRetryWorker>(
            "calendar-sync-retry", FlowOS.Web.Integrations.CalendarSyncRetryWorker.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Practitioner.PractitionerCalendarPullSyncWorker>(
            "practitioner-calendar-pull-sync", TimeSpan.FromMinutes(15));

        services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.ReplyDeadlineReminderService>(
            "notifications-reply-deadline-reminder", FlowOS.Web.Notifications.ActionItems.ReplyDeadlineReminderService.SweepInterval);

        services.AddHeartbeatWorker<FlowOS.Web.Billing.ProCardMissingReminderService>(
            "platform-pro-card-missing-reminder", FlowOS.Web.Billing.ProCardMissingReminderService.SweepInterval);

        services.AddHostedService(sp => sp.GetRequiredService<DeferredWorkQueue>());

        return services;
    }
}
