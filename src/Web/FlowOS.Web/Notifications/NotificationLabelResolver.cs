// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

/// Resolves a notification's template key to its HUMAN label, so a raw dotted key never reaches the UI
/// (page-canon §8). Single source of truth for the personal inbox (NotificationsPage, #2907) — before this, the inbox
/// title-cased the raw key («booking.confirmed» → «Booking · Confirmed»), leaking a dotted key to the user.
///
/// Three tiers, matching #2835: the types the product actually dispatches map to the shared
/// `Notifications.Type.*` vocabulary (the SAME names the preferences surface shows); the admin send-form
/// keys (telegram.*) map through NotificationTemplateDescriptor; anything else degrades to a generic title,
/// never its raw key.
internal interface INotificationLabelResolver
{
    string Label(string templateKey, IReadOnlyDictionary<string, string>? parameters = null);
}

internal sealed class NotificationLabelResolver : INotificationLabelResolver
{
    private static readonly IReadOnlyDictionary<string, string> DispatchedTypeLabelKeys =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["collaboration.invited"] = "Notifications.Type.CollaborationInvited",
            // D49-D7a / #9546 — registered with the handler that dispatches it.
            [OwnDisciplineTakenDownNotificationHandler.TemplateKey] = "Notifications.Type.OwnDisciplineTakenDown",
            // #12717 — the notice of a sign-in from a new device.
            [NewSignInNotificationHandler.TemplateKey] = "Notifications.Type.NewSignIn",
            // #5953 — registered WITH the handler that dispatches it, for the reason every entry here
            // states: an unmapped key does not fail, it degrades to the generic title.
            [HostLeaseProposedNotificationHandler.TemplateKey] = "Notifications.Type.LeaseProposed",
            [HallRentalConfirmedNotificationHandler.TemplateKey] = "Notifications.Type.RentalConfirmed",
            [HallRentalDeclinedNotificationHandler.TemplateKey] = "Notifications.Type.RentalDeclined",
            // D52-X39e (#11551) — the buyer's notice that their gift was activated.
            [MembershipGiftActivatedNotificationHandler.TemplateKey] = "Notifications.Type.GiftActivated",
            [RewardDiscountGrantedNotificationHandler.TemplateKey] = "Notifications.Type.RewardDiscount",
            [MembershipGiftIssuedNotificationHandler.TemplateKey] = "Notifications.Type.GiftReady",
            [TeacherGiftLapsedNotificationHandler.TemplateKey] = "Notifications.Type.TeacherGiftLapsed",
            // #6233 — registered with the handler that dispatches it, for the reason every entry here states.
            [SessionInterestRequestedNotificationHandler.TemplateKey] = "Notifications.Type.InterestRequested",
            // #6796 — registered with the handler that dispatches it, for the reason every entry here states.
            [SessionInterestAcknowledgedNotificationHandler.TemplateKey] = "Notifications.Type.InterestAcknowledged",
            [SeekMatchNotificationHandler.TemplateKey] = "Notifications.Type.SeekMatch",
            [DemandNotificationTemplateKeys.NewGroupNearby] = "Notifications.Type.DemandNearby",
            [HallSeekHallAvailableNotificationHandler.Key] = "Notifications.Type.HallSeek",
            [HallSeekOfferMadeNotificationHandler.Key] = "Notifications.Type.HallSeekOffer",
            // #6777 — registered with the handler that dispatches it, for the reason every entry here states.
            [CollaborationRecommendedNotificationHandler.TemplateKey] = "Notifications.Type.CollaborationRecommended",
            ["booking.confirmed"] = "Notifications.Type.BookingConfirmed",
            [BookingConfirmedNotificationHandler.StudioLessTemplateKey] = "Notifications.Type.BookingConfirmed",
            ["telegram.waitlist.promoted"] = "Notifications.Type.WaitlistPromoted",
            ["attendance.class.closed"] = "Notifications.Type.ClassClosed",
            ["attendance.participant_added_after_close"] = "Notifications.Type.ParticipantAddedAfterClose",
            ["attendance.participant_removed_after_close"] = "Notifications.Type.ParticipantRemovedAfterClose",
            // #5624 — the studio-side counterpart: a class that ended but was never closed.
            ["attendance.occurrence_needs_closing"] = "Notifications.Type.OccurrenceNeedsClosing",
            ["attendance.occurrence_needs_closing_escalation"] = "Notifications.Type.OccurrenceNeedsClosingEscalation",

            // #5623 — the upcoming-class reminder (24h/2h before start), registered with the handler that
            // dispatches it, same reason every entry here is: an unmapped key degrades silently to the
            // generic title.
            ["booking.reminder.upcoming"] = "Notifications.Type.BookingReminderUpcoming",
            ["booking.reminder.leader"] = "Notifications.Type.BookingReminderLeader",

            // The studio-facing booking types. `booking.host_notified` was dispatched from #3645 but never
            // added here, so the one notification a host actually receives arrived in their own feed and
            // inbox under the generic fallback title — the exact "a dotted key or a meaningless title
            // reaches the user" failure this resolver exists to prevent (page-canon §8), just from the
            // silent end: it degrades, so nothing looks broken. Its two cancellation siblings (#3871) are
            // registered alongside it rather than repeating the omission.
            ["booking.host_notified"] = "Notifications.Type.BookingHostNotified",
            ["booking.host_cancelled"] = "Notifications.Type.BookingHostCancelled",
            ["class.cancelled_min_bookings"] = "Notifications.Type.ClassCancelledMinBookings",
            [FlowOS.Web.Scheduling.LowAttendanceWarningSweeper.TemplateKey] = "Notifications.Type.LowAttendance",
            // #6126 — the roster analogue of the two booking-host keys above, registered with the handler
            // that dispatches it for the same reason every entry here is.
            [AttendanceHostRegisteredParticipantNotificationHandler.TemplateKey] = "Notifications.Type.AttendanceHostRegisteredParticipant",
            ["payment.host_received"] = "Notifications.Type.PaymentHostReceived",
            [PaymentPayerNotificationHandler.TemplateKey] = "Notifications.Type.PaymentPayerReceived",
            ["payment.host_over_settled"] = "Notifications.Type.PaymentHostOverSettled",
            // #5886 — the refund-owed twin of the two entries above.
            ["payment.host_refund_owed"] = "Notifications.Type.PaymentHostRefundOwed",
            [PaymentRefundOverpaidNotificationHandler.TemplateKey] = "Notifications.Type.PaymentRefundOverpaid",
            ["booking.host_seat_released"] = "Notifications.Type.BookingHostSeatReleased",
            // #6553 — the participant's own half of BookingCancelled.
            [BookingParticipantCancellationNotificationHandler.TemplateKey] = "Notifications.Type.BookingParticipantCancelled",
            // #7902 — the class a person booked in a hall was moved online.
            [ClassMovedOnlineNotificationHandler.TemplateKey] = "Notifications.Type.ClassMovedOnline",
            // #9279 / DEC-394 — the teacher's two quiet rows when an invitation is declined or lapses.
            [BookingInvitationDeclinedNotificationHandler.Key] = "Notifications.Type.InvitationDeclined",
            // D52-X69 item 5 (#12188) — the space that proposed a move: the person kept the booking, or did not answer.
            [BookingTransferProposedNotificationHandler.TemplateKey] = "Notifications.Type.TransferProposed",
            [BookingTransferDeclinedNotificationHandler.Key] = "Notifications.Type.TransferDeclined",
            [BookingTransferExpiredNotificationHandler.Key] = "Notifications.Type.TransferExpired",
            // #7786 (D50-S2) — the queue is told quietly that the class was cancelled.
            [WaitlistClassCancelledNotificationHandler.TemplateKey] = "Notifications.Type.WaitlistClassCancelled",
            [ConversationMessagePushHandler.Key] = "Notifications.Type.ConversationMessage",
            [TeamMentionPushHandler.Key] = "Notifications.Type.TeamMention",
            [TeamMessagePushHandler.Key] = "Notifications.Type.TeamMessage",
            [BookingInvitationExpiredNotificationHandler.Key] = "Notifications.Type.InvitationExpired",
            // #7427 — the leader of a class a person booked was replaced.
            [SlotLeaderReplacedNotificationHandler.TemplateKey] = "Notifications.Type.LeaderReplaced",
            // #7347 — the class a person booked was moved after an alarm; its new time.
            [ClassMovedPendingNotificationHandler.TemplateKey] = "Notifications.Type.ClassMovedPending",
            [ClassNewTimeChosenNotificationHandler.TemplateKey] = "Notifications.Type.ClassNewTime",
            // #8129 — the time, place or price of a class a person booked changed.
            [ClassTermsChangedNotificationHandler.TemplateKey] = "Notifications.Type.ClassTermsChanged",

            // #5625 — the client-facing counterpart: an online checkout started and never completed.
            ["payment.client_checkout_abandoned"] = "Notifications.Type.PaymentCheckoutAbandoned",
            ["payment.client_payment_reminder"] = "Notifications.Type.PaymentReminder",

            // #3883 — the privacy request types. Registered with the handlers that dispatch them rather
            // than after the fact: an unmapped key does not fail, it degrades to the generic title, which
            // is how booking.host_notified spent a release arriving as "Сповіщення".
            [PrivacyNotificationTemplateKeys.ExportRequested] = "Notifications.Type.PrivacyExportRequested",
            [PrivacyNotificationTemplateKeys.DeletionRequested] = "Notifications.Type.PrivacyDeletionRequested",
            [PrivacyNotificationTemplateKeys.ExportReady] = "Notifications.Type.PrivacyExportReady",
            [PrivacyNotificationTemplateKeys.ExportCompleted] = "Notifications.Type.PrivacyExportCompleted",
            [PrivacyNotificationTemplateKeys.DeletionCompleted] = "Notifications.Type.PrivacyDeletionCompleted",
            [PrivacyNotificationTemplateKeys.ExportRejected] = "Notifications.Type.PrivacyExportRejected",
            [PrivacyNotificationTemplateKeys.DeletionRejected] = "Notifications.Type.PrivacyDeletionRejected",
            [PrivacyNotificationTemplateKeys.DeletionCancelled] = "Notifications.Type.PrivacyDeletionCancelled",
            [LegalNotificationTemplateKeys.VersionAnnounced] = "Notifications.Type.LegalVersionAnnounced",
            [PrivacyNotificationTemplateKeys.ExportPendingReminder] = "Notifications.Type.PrivacyExportPendingReminder",
            [PrivacyNotificationTemplateKeys.DeletionPendingReminder] = "Notifications.Type.PrivacyDeletionPendingReminder",
            [PrivacyNotificationTemplateKeys.ExportOverdueEscalation] = "Notifications.Type.PrivacyExportOverdueEscalation",
            [PrivacyNotificationTemplateKeys.DeletionOverdueEscalation] = "Notifications.Type.PrivacyDeletionOverdueEscalation",
            [PrivacyNotificationTemplateKeys.CorrectionRequested] = "Notifications.Type.PrivacyCorrectionRequested",
            [PrivacyNotificationTemplateKeys.CorrectionCompleted] = "Notifications.Type.PrivacyCorrectionCompleted",
            [PrivacyNotificationTemplateKeys.CorrectionRejected] = "Notifications.Type.PrivacyCorrectionRejected",
            [PrivacyNotificationTemplateKeys.CorrectionPendingReminder] = "Notifications.Type.PrivacyCorrectionPendingReminder",
            [PrivacyNotificationTemplateKeys.CorrectionOverdueEscalation] = "Notifications.Type.PrivacyCorrectionOverdueEscalation",

            // #3922 — the conversion lead arrival, registered with the handler that dispatches it.
            [ConversionNotificationTemplateKeys.LeadCaptured] = "Notifications.Type.ConversionLeadCaptured",

            // #4171 — the public /feedback form's submission, registered with the handler that dispatches
            // it, same reason as the conversion lead directly above.
            [FeedbackNotificationTemplateKeys.SubmissionCaptured] = "Notifications.Type.FeedbackSubmissionCaptured",

            // #6977 — the five submitter-facing status notes. Static labels (no parameters), so they appear
            // here but not in RequiredParameters below; registered with the handlers that dispatch them for
            // the same reason as every entry here — an unmapped key degrades silently to the generic title.
            [FeedbackNotificationTemplateKeys.Received] = "Notifications.Type.FeedbackReceived",
            [FeedbackNotificationTemplateKeys.InProgress] = "Notifications.Type.FeedbackInProgress",
            [FeedbackNotificationTemplateKeys.IssueCreated] = "Notifications.Type.FeedbackIssueCreated",
            [FeedbackNotificationTemplateKeys.Reviewed] = "Notifications.Type.FeedbackReviewed",
            // #6977 released leg — the terminal note for a linked-issue submission whose issue shipped.
            [FeedbackNotificationTemplateKeys.Released] = "Notifications.Type.FeedbackReleased",

            // #7586 — passed on to the space. The number is always present, so the title can name the message.
            [FeedbackNotificationTemplateKeys.HandedOver] = "Notifications.Type.FeedbackHandedOver",

            // #6976 — the role-scoped "what's new" release note. Static label (the window and audience live
            // in the deep-link TargetRoute, not the title), so it is absent from RequiredParameters below;
            // registered with the handler that dispatches it, same reason as every entry here.
            [ReleaseNotificationTemplateKeys.ReleasePublished] = "Notifications.Type.ReleasePublished",

            // #7422 — the teacher's outcome notes for a hosting request they sent a studio, registered with
            // the handlers that dispatch them for the reason every entry here states.
            [SlotHostingNotificationTemplateKeys.Confirmed] = "Notifications.Type.SlotHostingConfirmed",
            [SlotHostingNotificationTemplateKeys.Declined] = "Notifications.Type.SlotHostingDeclined",
            [SlotHostingNotificationTemplateKeys.Expired] = "Notifications.Type.SlotHostingExpired",

            // #4631 — the subscription subject's own lifecycle notices, registered with the handlers that
            // dispatch them for the same reason as every entry above: an unmapped key degrades silently to
            // the generic title rather than failing loudly.
            [SubscriptionNotificationTemplateKeys.ChargeFailed] = "Notifications.Type.SubscriptionChargeFailed",
            [SubscriptionNotificationTemplateKeys.Suspended] = "Notifications.Type.SubscriptionSuspended",
            [SubscriptionNotificationTemplateKeys.TrialExpired] = "Notifications.Type.SubscriptionTrialExpired",
            [SubscriptionNotificationTemplateKeys.CardMissing] = "Notifications.Type.SubscriptionCardMissing",
            [ReplyDeadlineReminder.TemplateKey] = "Notifications.Type.ReplyDeadlineReminder",
            [SubscriptionNotificationTemplateKeys.EndedWithoutCard] = "Notifications.Type.SubscriptionEndedWithoutCard",
            [SubscriptionNotificationTemplateKeys.DiscountExpired] = "Notifications.Type.SubscriptionDiscountExpired",

            // #5985/DEC-140 — the operator lifecycle actions' own notices, registered for the same reason.
            [SubscriptionNotificationTemplateKeys.TrialExtended] = "Notifications.Type.SubscriptionTrialExtended",
            [SubscriptionNotificationTemplateKeys.GraceGranted] = "Notifications.Type.SubscriptionGraceGranted",
            [SubscriptionNotificationTemplateKeys.ChargeRetryRequested] = "Notifications.Type.SubscriptionChargeRetryRequested",
            [SubscriptionNotificationTemplateKeys.DunningStopped] = "Notifications.Type.SubscriptionDunningStopped",
            [SubscriptionNotificationTemplateKeys.DunningRestarted] = "Notifications.Type.SubscriptionDunningRestarted",
            [SubscriptionNotificationTemplateKeys.SuspensionLifted] = "Notifications.Type.SubscriptionSuspensionLifted",
            [TenantNotificationTemplateKeys.Suspended] = "Notifications.Type.TenantSuspended",
            [PrivacyNotificationTemplateKeys.DeletionSpaceReminder] = "Notifications.Type.PrivacyDeletionSpaceReminder",
            [SubscriptionNotificationTemplateKeys.CancellationScheduled] = "Notifications.Type.SubscriptionCancellationScheduled",
            [SubscriptionNotificationTemplateKeys.InvoiceSettlementConfirmed] = "Notifications.Type.SubscriptionInvoiceSettlementConfirmed",

            // #2876 — first-run nudge labels. The card renders only this label (no body), so each reads as
            // the action to take. host/teacher create-class share one label (same step, different facet).
            [NudgeTemplateKeys.StudentCompleteProfile] = "Notifications.Nudge.CompleteProfile",
            [NudgeTemplateKeys.StudentFindClass] = "Notifications.Nudge.FindClass",
            [NudgeTemplateKeys.StudentAddEmail] = "Notifications.Nudge.AddEmail",
            [NudgeTemplateKeys.TeacherSetDisciplines] = "Notifications.Nudge.SetDisciplines",
            [NudgeTemplateKeys.TeacherCreateClass] = "Notifications.Nudge.CreateClass",
            [NudgeTemplateKeys.HostCreateClass] = "Notifications.Nudge.CreateClass",
            [NudgeTemplateKeys.HostInviteClients] = "Notifications.Nudge.InviteClients",
        };

    // #5502 — the labels above that say «Хтось»/"Someone" and can name the subject instead once the
    // notification carries the parameter(s) — mirrors `EmailTemplateResolver.RequiredParameters` exactly:
    // present substitutes through `<sharedKey>.Templated`, missing (or, for the one caller that may write
    // the "—" unknown-sender sentinel, that sentinel itself) degrades to the static label above. A raw
    // dotted key still never reaches the UI (§8) — this only ever swaps one localized string for another.
    private static readonly IReadOnlyDictionary<string, string[]> RequiredParameters =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["booking.host_notified"] = ["Name", "ClassName"],
            [SessionInterestRequestedNotificationHandler.TemplateKey] = ["Name", "Window"],
            [SessionInterestAcknowledgedNotificationHandler.TemplateKey] = ["Name"],
            [CollaborationRecommendedNotificationHandler.TemplateKey] = ["Name", "Subject"],
            ["booking.host_cancelled"] = ["Name", "ClassName"],
            ["class.cancelled_min_bookings"] = ["ClassName", "Booked", "Min"],
            [FlowOS.Web.Scheduling.LowAttendanceWarningSweeper.TemplateKey] = ["ClassName", "When", "Booked", "Capacity"],
            [AttendanceHostRegisteredParticipantNotificationHandler.TemplateKey] = ["Name", "ClassName"],
            // #5729 — BookingConfirmedNotificationHandler has carried ClassName/When since #5599, but this
            // resolver never listed the key, so the in-app card fell straight through to the static
            // "Бронювання підтверджено" label and the class/time it already had went unread.
            ["booking.confirmed"] = ["ClassName", "When"],
            [BookingConfirmedNotificationHandler.StudioLessTemplateKey] = ["ClassName", "When"],
            [BookingParticipantCancellationNotificationHandler.TemplateKey] = ["ClassName"],
            // #8129 — the in-app card names the class: «Зміни в занятті «…»».
            [ClassTermsChangedNotificationHandler.TemplateKey] = ["ClassName"],
            // #9279 / DEC-394 — the teacher's row names who did not take the seat and which class: «Марія Б. відхилила запрошення · …».
            [BookingInvitationDeclinedNotificationHandler.Key] = ["Name", "ClassName", "When"],
            [BookingInvitationExpiredNotificationHandler.Key] = ["Name", "ClassName", "When"],
            [BookingTransferProposedNotificationHandler.TemplateKey] = ["ClassName"],
            [BookingTransferDeclinedNotificationHandler.Key] = ["Name", "ClassName", "When"],
            [BookingTransferExpiredNotificationHandler.Key] = ["Name", "ClassName", "When"],
            [WaitlistClassCancelledNotificationHandler.TemplateKey] = ["ClassName", "When"],
            [OwnDisciplineTakenDownNotificationHandler.TemplateKey] = ["Discipline", "Reason"],
            [NewSignInNotificationHandler.TemplateKey] = ["Device", "When"],
            [PaymentRefundOverpaidNotificationHandler.TemplateKey] = ["Returned", "Asked"],
            [MembershipGiftActivatedNotificationHandler.TemplateKey] = ["Name", "Plan", "Space"],
            [RewardDiscountGrantedNotificationHandler.TemplateKey] = ["Percent", "Space", "Until"],
            [MembershipGiftIssuedNotificationHandler.TemplateKey] = ["Name", "Plan", "Space"],
            [TeacherGiftLapsedNotificationHandler.TemplateKey] = ["Name", "Plan"],
            [HallRentalConfirmedNotificationHandler.TemplateKey] = ["Name", "Window", "Price"],
            [HallRentalDeclinedNotificationHandler.TemplateKey] = ["Name", "Window"],
            [PrivacyNotificationTemplateKeys.ExportRequested] = ["Name"],
            [PrivacyNotificationTemplateKeys.DeletionRequested] = ["Name"],
            [PrivacyNotificationTemplateKeys.CorrectionRequested] = ["Name"],

            // #4171 — Name is ALWAYS present here (FeedbackSubmissionNotificationHandler writes "—" for an
            // anonymous submitter, so the structured email details block never loses a row), which is
            // exactly why the "—" sentinel below is checked rather than mere presence: an anonymous
            // submission must still read as the generic label, not "— sent feedback".
            [FeedbackNotificationTemplateKeys.SubmissionCaptured] = ["Name"],
            // D52-N13 — «Що нового · змін: N»: the number of changes of the window for this person.
            [ReleaseNotificationTemplateKeys.ReleasePublished] = ["Count"],
            [FeedbackNotificationTemplateKeys.HandedOver] = ["Number"],
        };

    private readonly IStringLocalizer<SharedResource> _shared;
    private readonly IStringLocalizer<AdminResource> _admin;

    public NotificationLabelResolver(
        IStringLocalizer<SharedResource> shared,
        IStringLocalizer<AdminResource> admin)
    {
        _shared = shared;
        _admin = admin;
    }

    public string Label(string templateKey, IReadOnlyDictionary<string, string>? parameters = null)
    {
        if (string.IsNullOrWhiteSpace(templateKey))
            return _shared["Notifications.GenericTitle"].Value;

        if (DispatchedTypeLabelKeys.TryGetValue(templateKey, out var sharedKey))
            return Substitute(sharedKey, templateKey, parameters);

        var descriptor = NotificationTemplates.All.FirstOrDefault(t => t.Key == templateKey);
        if (descriptor is not null)
            return _admin[descriptor.LabelKey].Value;

        return _shared["Notifications.GenericTitle"].Value;
    }

    private string Substitute(string sharedKey, string templateKey, IReadOnlyDictionary<string, string>? parameters)
    {
        var label = _shared[sharedKey].Value;

        if (!RequiredParameters.TryGetValue(templateKey, out var required))
            return label;

        if (parameters is null || required.Any(key => !HasRealValue(parameters, key)))
            return label;

        // A separate key rather than overwriting the label above — that string must stay parameter-free
        // forever, because it is exactly what a missing key or an unmapped culture falls back to.
        var templated = _shared[$"{sharedKey}.Templated"];
        if (templated.ResourceNotFound)
            return label;

        var text = templated.Value;
        foreach (var key in required)
            text = text.Replace("{" + key + "}", parameters[key], StringComparison.Ordinal);

        return text;
    }

    // "—" is the same unknown-sender placeholder FeedbackSubmissionNotificationHandler writes for an
    // anonymous submitter — treated as absent here, never as a name to render.
    private static bool HasRealValue(IReadOnlyDictionary<string, string> parameters, string key) =>
        parameters.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) && value != "—";
}
