// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Web.Payments;
using FlowOS.Web.Notifications;

namespace FlowOS.Web;

/// <summary>The host-only registrations of the OutboxHandlers area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class OutboxHandlersWebExtensions
{
    public static IServiceCollection AddOutboxHandlersWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // Registered in the two-argument form and not by factory: the consumer census in docs/architecture/domain-event-outbox.md starts from exactly that form, so a handler registered any other way is one it cannot count.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Hiding.SubjectHidingChangedPractitionerHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Hiding.SubjectHidingChangedSchedulingHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsOnStudentEnrolledHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsOnStepCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsOnEnrollmentCompletedHandler>();

        // #6571 — the fourth LearningPaths consumer: a withdrawn enrollment's points are reversed (linked entries, ledger append-only).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsReversedOnEnrollmentWithdrawnHandler>();

        services.AddScoped<FlowOS.BuildingBlocks.Infrastructure.Outbox.IOutboxEventHandler, FlowOS.Web.Scheduling.ConfidentialClassAudienceHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.SEO.IndexNow.TenantContentPagePublishedIndexNowHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.SEO.IndexNow.PlatformContentPagePublishedIndexNowHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.SEO.IndexNow.PractitionerProfileActivatedIndexNowHandler>();

        services.AddScoped<IOutboxEventHandler, BookingConfirmedNotificationHandler>();

        // D24 / #7349 — «Потребує дії»: the events that create and close an ActionItem.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ActOccurrenceOpenedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OccurrenceSealedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OccurrenceAbandonedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ParticipantMarkedPresentActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundOwedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentMonobankSettledAfterFailureActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentLiqPaySettledAfterFailureActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LateSettlementCreditedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundedManuallyActionItemHandler>();

        // #10937 H6 — the over-settled order's item closes when its balance reads zero again (a refund recorded for the difference).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundConfirmedOverSettledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentMovedToOrderOnMergeActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotionExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotionAcceptedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestConfirmedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestCancelledActionItemHandler>();

        // #7422 — the studio's «Підтвердити заняття» ActionItem across the hosting request's lifecycle, and the
        // teacher's in-app note of the outcome (confirmed / declined / expired).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestSentActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestConfirmedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionRequestedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionAcceptedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceAdministratorInvitedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceInvitationAcceptedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceInvitationWithdrawnActionItemHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceOwnershipOfferedActionItemHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceOwnershipTransferredActionItemHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceOwnershipOfferDeclinedActionItemHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceOwnershipOfferWithdrawnActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskOpenedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestAcknowledgedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestWithdrawnActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestBookedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SeekMatchActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.TeacherSeekRespondedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferMadeActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferBookedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferClosedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestWithdrawnOfferItemsHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestExpiredOfferItemsHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekHallAvailableActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestWithdrawnMatchItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestExpiredMatchItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestBookedMatchItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekClosedByRentalHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekReopenedByRefusalHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.TeacherSeekWithdrawnActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.TeacherSeekExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SeekMatchNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallSeekHallAvailableNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekOnHallOpenedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekOnRentalCancelledHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallSeekOfferMadeNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.SeekMatchBookedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferMadeActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferOpenedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingConfirmedClassInvitationActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitationDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitationWithdrawnActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitationExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferProposedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingConfirmedTransferProposalActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferWithdrawnActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferExpiredActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotLeaderReplacedActionItemHandler>();

        // #10876 — a Wallet pass is marked changed when what it shows changes.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Wallet.WalletPassOnBookingCancelledHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Wallet.WalletPassOnScheduleUpdatedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Wallet.WalletPassOnWhatToBringChangedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Wallet.WalletPassOnSlotInstructorAssignedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotLeaderCannotComeActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotHostingRequestConfirmedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotHostingRequestDeclinedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotHostingRequestExpiredNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotionDeclinedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingConfirmedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.JoinOnlineOnBookingConfirmedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.JoinOnlineOnBookingCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.JoinOnlineOnClassCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LeaderChangedOnSlotLeaderReplacedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LeaderChangedOnBookingCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LeaderChangedOnClassCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LowAttendanceOnClassCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LowAttendanceOnBookingConfirmedActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MovedClassOnClassMovedPendingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MovedClassOnNewTimeChosenActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MovedClassOnClassCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ClassPlaceOnPlaceSetActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ClassPlaceOnClassCancelledActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OrderCreatedPaymentAwaitingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentCompletedPaymentAwaitingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MonobankPaymentCompletedPaymentAwaitingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PosChargeCompletedPaymentAwaitingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentAcceptedPaymentAwaitingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OrderVoidedPaymentAwaitingActionItemHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.InboxChangedOnNotificationRequestedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.EventSoundOnNotificationRequestedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.ActionItemChangedOnActionItemChangedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.ConversationMessageOnMessageSentHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ConversationMessagePushHandler>();

        // #9400 — the team chat's own push: only to a person the author mentioned.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeamMentionPushHandler>();

        // #9400 — and for a person who chose «усі»: every team message.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeamMessagePushHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.TeamMessagePostedSignalHandler>();

        // #3645 — the studio side of the same event: nobody on the host/instructor side was told a booking
        // happened until this. Second subscriber to BookingCreated, alongside the client's own receipt.
        services.AddScoped<IOutboxEventHandler, BookingHostNotifiedNotificationHandler>();

        // DEC-133 (#5894) — a phone-keyed account books without an email and is then asked, once, to add one.
        services.AddScoped<IOutboxEventHandler, AddEmailNudgeOnBookingHandler>();

        // #2559 — a cancelled booking offers its seat to the queue, and the person it went to is told. Two
        // reactions, not one: a failed message must not un-promote them, and must not promote the next one.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.WaitlistPromotionOnCancellationHandler>();

        services.AddScoped<IOutboxEventHandler, WaitlistPromotedNotificationHandler>();

        // #5953 — HostLeaseProposed had ZERO consumers: a practitioner offered a hall was told nowhere.
        services.AddScoped<IOutboxEventHandler, HostLeaseProposedNotificationHandler>();

        // #11645 — the teacher is told a rental they asked for is confirmed (the offer notification above is for a real proposal only).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallRentalConfirmedNotificationHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallRentalDeclinedNotificationHandler>();

        // #6233 — SessionInterestRequested had ZERO consumers: a practitioner asked for a session was told nowhere.
        // InApp on the event; Email is the delayed fallback for a notification nobody read (owner ruling 2026-09-25).
        services.AddScoped<IOutboxEventHandler, SessionInterestRequestedNotificationHandler>();

        // #6796 — SessionInterestAcknowledged had ZERO consumers: the student whose proposal was accepted heard nothing. InApp
        // only — an answered request has no open question for a delayed Email to chase.
        services.AddScoped<IOutboxEventHandler, SessionInterestAcknowledgedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, CollaborationRecommendedNotificationHandler>();

        // #3250 — audit trail for trial-policy create/change (money-adjacent governance), the first consumer of
        // TrialClassPolicySet.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.TrialClassPolicyAuditHandler>();

        // DEC-069 (#3415) — cancelling a paid booking now records a refund-owed obligation instead of leaving
        // the money silently kept. Second subscriber to BookingCancelled, alongside the waitlist promotion.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnBookingCancellationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.OneClassMembershipOnBookingCancellationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.LateCancelVisitOnBookingCancellationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.TeacherLateCancelVisitOnBookingCancellationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.FreeClassMembershipOnRewardRuleGrantedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.DiscountCouponOnRewardRuleGrantedHandler>();

        // After the line above: it reads the coupon that one makes.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.RewardDiscountGrantedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.DiscountCouponOnOrderVoidedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentReminderRequestedHandler>();

        // #3871 — the studio side of BookingCancelled: until this, a seat was seen to be taken and never seen to
        // come back.
        //
        // Used to be registered last of the three BookingCancelled subscribers, and that order used to be
        // load-bearing: OutboxDrainer ran every subscriber for one message inside a single try, so a throwing
        // handler skipped every handler registered after it. OutboxDrainer now isolates each subscriber's
        // failure (#5262) — a throwing handler no longer denies the event to a co-subscriber — so registration
        // order here is no longer a correctness requirement, only reading order.
        services.AddScoped<IOutboxEventHandler, BookingHostCancellationNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, MinBookingsCancelledNotificationHandler>();

        // #6553 — the fourth subscriber to BookingCancelled: the person the booking was FOR, who until this had no
        // consumer addressing them at all.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingParticipantCancellationNotificationHandler>();

        // #7902 — the people booked into a class that was moved online are told (ScheduleUpdated reaches no person).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassMovedOnlineNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingInvitationDeclinedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingInvitationExpiredNotificationHandler>();

        // D52-X69 item 5 (#12188) — the space that proposed to move a person is told once when the person kept the booking or did not answer.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingTransferProposedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingTransferDeclinedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingTransferExpiredNotificationHandler>();

        // #7786 (D50-S2) — a class cancelled tells its queue quietly, in the app only.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.WaitlistClassCancelledNotificationHandler>();

        // D52-X39e (#11551) — the buyer of a gift is told in the app that it was activated.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.MembershipGiftActivatedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeacherGiftActivatedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.MembershipGiftIssuedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeacherGiftLapsedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotLeaderReplacedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassMovedPendingNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassNewTimeChosenNotificationHandler>();

        // #8129 — the time, place or price of a class changed: every person booked before the change is told once per channel (in-app + e-mail).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassTermsChangedNotificationHandler>();

        // #6126 — the notification half of epic #6122: a host-added walk-in (linked or DEC-057 surrogate) who
        // carries a phone number is a roster change the studio would not otherwise see until the class closed.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.AttendanceHostRegisteredParticipantNotificationHandler>();

        // #8656 — the studio hears that a present student's visit was not drawn at seal.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.VisitDrawFailedHostAlertHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ReleaseNotePublishedNotificationHandler>();

        // #3699 — the race-independent twin of the handler above: fires after Order.Void's own commit and
        // re-reads settlements fresh, so it catches a payment that settled between the void's read and its
        // commit (and every other future path that voids an order), not only the cancellation-vs-callback race
        // this was found from.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnOrderVoidedHandler>();

        // #9392 — the host dismissed the debt of a shop order still waiting for it: the order goes too, and its stock comes back.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.ShopOrderCancelOnDebtDismissedHandler>();

        // #3821 — the mirror of the line above, and the half it cannot cover. That handler sweeps the settlements
        // an order ALREADY had when it was voided; these fire when money lands AFTERWARDS, which nothing re-read.
        // Registered for every settlement event because the window belongs to the ORDER's state, not to how the
        // money was collected: cash recorded against a voided order strands a client as thoroughly as a late card
        // callback does.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentCompletedOnVoidedOrderHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentAcceptedOnVoidedOrderHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MonobankPaymentCompletedOnVoidedOrderHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PosChargeCompletedOnVoidedOrderHandler>();

        // #8657 — the same question for a membership purchase that was cancelled while its order stayed standing: the
        // voided-order handlers above pass such a settlement, and the grant handler refuses to grant it.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentCompletedOnCancelledMembershipPurchaseHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentAcceptedOnCancelledMembershipPurchaseHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PosChargeCompletedOnCancelledMembershipPurchaseHandler>();

        // #3872 — the studio side of the same four settlement events, and the last leg of epic #3647: until this,
        // a client could pay and nobody at the studio was told. Fanned out over all four rather than one, so cash
        // is announced exactly as reliably as a card (see PaymentHostNotificationHandler for the decision).
        //
        // Used to be registered after the money handlers above, and that order used to be load-bearing — same
        // rule as the three BookingCancelled subscribers: OutboxDrainer ran every subscriber for one message
        // inside a single try with no per-handler isolation, so a throwing handler skipped every handler after
        // it. OutboxDrainer now isolates each subscriber's failure (#5262), so this order is no longer a
        // correctness requirement, only reading order.
        services.AddScoped<IOutboxEventHandler, PaymentCompletedHostNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, PaymentAcceptedHostNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, MonobankPaymentCompletedHostNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, PosChargeCompletedHostNotificationHandler>();

        // #10568 — the payer's side of the same four settlement events (flag-gated).
        services.AddScoped<IOutboxEventHandler, PaymentCompletedPayerNotificationHandler>();
        services.AddScoped<IOutboxEventHandler, PaymentAcceptedPayerNotificationHandler>();
        services.AddScoped<IOutboxEventHandler, MonobankPaymentCompletedPayerNotificationHandler>();
        services.AddScoped<IOutboxEventHandler, PosChargeCompletedPayerNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, OverSettledOrderOnPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PaidGuestBookingLinkSmsOnPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PaidGuestBookingLinkSmsOnMonobankPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, OverSettledOrderOnPaymentAcceptedHandler>();

        services.AddScoped<IOutboxEventHandler, OverSettledOrderOnMonobankPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, OverSettledOrderOnPosChargeCompletedHandler>();

        // #5886 — the mirror-image alert: money is owed BACK to the payer and nobody was told. PaymentRefundOwed
        // had no consumer at all, and MonobankPaymentSettledAfterFailure/LiqPayPaymentSettledAfterFailure (the
        // late-success-after-a-failure case, on each rail) land the row in RefundOwed without ever raising
        // PaymentRefundOwed — see PaymentRefundOwedHostAlertHandler's class remarks.
        services.AddScoped<IOutboxEventHandler, PaymentRefundOwedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, MonobankPaymentSettledAfterFailureHostAlertHandler>();

        services.AddScoped<IOutboxEventHandler, LiqPayPaymentSettledAfterFailureHostAlertHandler>();

        // D52-X73 п. 1 (#12415) — the bank returned more than was asked: one line in the space's «Події».
        services.AddScoped<IOutboxEventHandler, PaymentRefundOverpaidNotificationHandler>();

        // #3478 — the order exists from the moment the obligation does (a confirmed booking on a priced,
        // non-membership class), not from the first attempt to pay it.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.OrderOnBookingConfirmedHandler>();

        // #6088 / #5950 (owner ruling) — the shop-order twin: a placed shop order provisions a Payments order the
        // same way a confirmed booking does, and cancelling it records a refund-owed obligation if it was already
        // settled, mirroring PaymentRefundOwedOnBookingCancellationHandler above.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.OrderPlacedProvisionsPaymentsOrderHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnShopOrderCancellationHandler>();

        // #4626 / DEC-098 — Scheduling's local projection of Leasing's live host grants, the read slot creation
        // consults instead of asking Leasing at request time.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.LeasedHostGrantOnLeaseActivatedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.LeasedHostGrantOnLeaseEndedHandler>();

        // #4647 / DEC-094 rule 5 — the rent a rented occurrence owes the venue. The raiser reads the grant the
        // projection above keeps, so it never asks Leasing anything at drain time; the canceller is its other
        // half, because a cancelled occurrence never happened and so was never owed for (DEC-096).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnScheduleCreatedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnClassCancelledHandler>();

        // #7387 / DEC-237 — a rental is billed once, for its window, at confirmation; the free-cancel rule runs on the rental's cancellation.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnHallRentalConfirmedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnHallRentalCancelledHandler>();

        // #3639 — the first Payments-to-Booking reaction: an expired online payment (tenant policy Required +
        // ReleaseOnExpiry) releases the seat it was holding instead of leaving it occupied forever.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.ReleaseSeatOnPaymentExpiryHandler>();

        // #6591 — a cancelled class cancels its bookings, which is what fires the refund and the participant notice.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.CancelBookingsOnClassCancelledHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.HoldOccurrenceOnClassAlarmEnteredHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.MarkOccurrenceMovedOnClassMovedPendingHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.AbandonActOnClassCancelledHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.ReleaseOccurrenceOnClassAlarmEndedHandler>();

        // #8668 — and its queue closes, so the expiry sweep never re-offers a seat of a class that will not happen.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.CloseWaitlistOnClassCancelledHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.CloseSubstitutionsOnClassCancelledHandler>();

        // #8667 — a client who books a slot directly leaves its queue, so the next seat is not offered to someone who holds one.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.CloseWaitlistEntryOnBookingConfirmedHandler>();

        // #7369 (DEC-233) — a participant who opened an online class through FlowOS has self-attested their presence.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.SelfAttestOnOnlineJoinedHandler>();

        // #3832 — the timeout was only one of the ways an attempt ends with no money. A REFUSED card raised its own
        // event and reached nobody here, and the timer could not rescue it either: Payment.Expire() requires
        // Pending, so a Failed row never became Expired and the seat stayed held against class capacity forever.
        // Per the owner ruling on #3845 the refusal itself is NOT subscribed — it starts a grace window instead,
        // and LapseFailedPaymentsHandler raises PaymentAbandonmentLapsed when that window runs out.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.ReleaseSeatOnAbandonmentLapseHandler>();

        // #5566 — and the case NEITHER of the two above can reach, because both key on a Payment row's transition:
        // a confirmed seat whose checkout never started, so no payment row exists for either sweep to predicate on.
        // Measured live on production: a Confirmed booking, an order owing the class price, zero payment rows, and
        // nothing in the system that would ever look at it again. LapseUnattemptedOrdersCommand (#3988) is the one
        // sweep that starts from the ORDER and can therefore see an absence; this acts on what it announces.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.ReleaseSeatOnOrderUnattemptedHandler>();

        // #3727 — the /bring-flowos conversion form's ConversionLeadCaptured had zero subscribers: a visitor's
        // contact was collected and read by nobody. #3922/#3912 — alerts whoever HOLDS a platform admin role now
        // (PlatformAdminAlerter → IPlatformAdminResolver) through the notification pipeline, not the addresses in
        // `Platform:Admins`: that key is the seeder's grant-only input, so it records who was once granted the role.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.ConversionLeadNotificationHandler>();

        // #4171 — the public /feedback form's FeedbackSubmissionCaptured had zero subscribers: a visitor's
        // message was collected and read by nobody. Same PlatformAdminAlerter fan-out as the conversion lead
        // directly above.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackSubmissionNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackReceivedSubmitterNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackStartedSubmitterNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackIssueLinkedSubmitterNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackResolvedSubmitterNotificationHandler>();

        // #6977 released leg — consumes the Releases event ReleaseNotePublished (not a FeedbackSubmission event).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackReleasedSubmitterNotificationHandler>();

        // #6995 / DEC-161 — a SECOND, independent subscriber on the same event: a structured Information line the
        // Grafana/Loki rule (flowos-ops#2255) routes to #ops-attention. Separate from the admin alerter above so
        // the capture signal fires whether or not any admin was reached; the drainer runs both independently.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackCapturedObservabilityLogHandler>();

        // #4008 — the per-discipline mastery counter behind the avatar aura. OccurrenceSealed is the FIRST
        // Attendance event to have any subscriber at all; every occurrence event before this was drained and
        // marked handled-with-no-subscriber.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.OccurrenceSealedMasteryHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LearningPaths.OccurrenceSealedPlanStepHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.DisciplineAddedMasteryHandler>();

        // DEC-097 — a second, independent subscriber on OccurrenceSealed: appends the append-only
        // TeacherClientAct chain a teacher's portable client relationships are derived from (#4546).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.OccurrenceSealedTeacherClientActHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnOccurrenceSealedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnParticipantMarkedPresentHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnOccurrencePresenceCorrectedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnParticipantRemovedAfterSealHandler>();

        // #14053 — the drawn visit goes back when «came» is taken off a closed class.
        services.AddScoped<FlowOS.Web.Memberships.TakenOffVisitReturn>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.ReturnVisitOnPresenceCorrectedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.ReturnVisitOnParticipantRemovedHandler>();

        // #5160 / DEC-118 / INV-REL-002 — a second, independent subscriber on BookingConfirmed (alongside
        // Payments' OrderOnBookingConfirmedHandler): the no-studio ClientBase write for a venue-less booking.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.AddEventParticipantOnVenuelessBookingConfirmedHandler>();

        // #4377 — DEC-031/DEC-032: accepting a StudioCollaboration must create/link the StudioInstructor roster
        // row the practitioner just consented to. CollaborationActivated had zero subscribers before this.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.CollaborationActivatedInstructorRosterHandler>();

        // #4390 — the mirror on the way out: StudioCollaboration.End() raised CollaborationEnded with zero
        // subscribers, so a departed teacher's roster row stayed linked/selectable indefinitely.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.CollaborationEndedInstructorUnlinkHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportRequestedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.AccountDeletionRequestedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataCorrectionRequestedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestCompletedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestRejectedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestCancelledNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Legal.LegalVersionAnnouncedNotificationHandler>();

        // DEC-326 (#7594) — a person withdrew their own request: one entry in the operator trail, the person as its actor.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestCancelledAuditHandler>();

        // #5971 / ADR-0022 — legal publish and practitioner suspend live in modules whose DbContext is not the
        // Platform one, so their operator audit entry is written from the event they commit, not in their transaction.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.LegalDocumentPublishedAuditHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.DeveloperVerifiedAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.DeveloperSuspendedAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.DeveloperReinstatedAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.AppVersionApprovedAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.AppVersionRejectedAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.AppSecurityReportAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.AppComplaintFiledAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.AppReportRevokedAuditHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.AppReportClosedAuditHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.NotificationRetriedByOperatorAuditHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.NotificationDiscardedByOperatorAuditHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.OwnDisciplineTakenDownAuditHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.OwnDisciplineTakenDownNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NewSignInNotificationHandler>();

        // #5975 — the Telegram-binding revoke (action B) lives in the Telegram module's own DbContext.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.PlatformTelegramBindingRevokedAuditHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.BeginDataExportPackageAssemblyHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageDeliveredHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageUndeliverableHandler>();

        // #6412 — the no-address shape of the same outcome: NotificationUndeliverable, not NotificationFailed.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageUndeliverableViaNoAddressHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.CompletePrivacyRequestOnPackageDeliveryHandler>();

        // #4417 — the GDPR-erasure-triggered half of the Practitioner Google Calendar revoke flow: reacts to the
        // same PrivacyRequestCompleted event above, filtered to AccountDeletion.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.PractitionerIntegrationGdprErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.CollaborationRecommendationErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.ContactRequestErasureHandler>();

        // DEC-303 (#7556) — the person's own account: passkeys, tokens, then the tombstone.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PlatformAccountErasureHandler>();

        // Zoom Z1 (#10373) — a person Zoom connection and meeting requests go with their account.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ZoomGdprErasureHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.AdsConversionsGdprErasureHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.SpaceAdsConversionsDisconnectedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.TeacherAdsConversionsDisconnectedHandler>();

        // DEC-377 / #8294 — the person · occurrence read model, Scheduling's side (slice 1).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ScheduleCreatedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ScheduleUpdatedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ClassCancelledOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.SlotInstructorAssignedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.SlotClaimedByPractitionerOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.InstructorActorLinkedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.InstructorActorUnlinkedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.PlatformAccountsMergedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.OccurrenceRelationAccountErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.BookingConfirmedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.BookingCancelledOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistEntryCreatedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistEntryRemovedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotionAcceptedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotionDeclinedOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotionExpiredOccurrenceRelationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ClientInvitationAcceptedOccurrenceRelationHandler>();

        // #7675 — the student's booking note goes with the client (ClientDataErased) and with the account (AccountDeletion).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.BookingStudentNoteClientErasureHandler>();

        // #7481 — the teacher's one-time copy of the client's first name goes with the client (INV-REL-004).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.TeacherClientProfileErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Crm.ClientsMergedMoveRowsHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.BookingStudentNoteAccountErasureHandler>();

        // #7845 — a deleted account takes its messages: the texts are redacted and the threads become read-only (D24-Q7, D38-D1).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Conversations.ConversationsAccountErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.TelegramAccountErasureHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Messenger.MessengerAccountErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.MembershipsAccountErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.PractitionerProfileAccountErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerGiftWordsOnActivated>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerGiftWordsOnExpired>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerGiftWordsOnRefunded>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnGiftPurchaseCancelled>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftActivated>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftExpired>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftRefunded>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftOrderClosed>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NotificationsAccountErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NotificationsDeviceSessionRevokedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NotificationsClientErasureHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.CollaborationInvitedSupersedeRecommendationsHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.CollaborationActivatedSupersedeRecommendationsHandler>();

        // #4666 — the same event, filtered the same way, for the data-export archive: an erasure collects it right
        // away rather than waiting out its delivery link.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageGdprErasureHandler>();

        // #4412 — the studio shared Google Calendar sync's outbox consumers: creates a Google event on
        // ScheduleCreated, removes it on ClassCancelled. Last of the #4397 tree's four composed inputs
        // (#4408/#4409/#4410/#4411).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ScheduleCreatedGoogleCalendarSyncHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ClassCancelledGoogleCalendarSyncHandler>();

        // #4438 — ScheduleCreated/ClassCancelled's sibling for an edit: re-pushes a rescheduled/relocated session
        // to the same Google event UpdateEventAsync targets via TenantCalendarSyncRecord.GoogleEventId.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ScheduleUpdatedGoogleCalendarSyncHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.SlotInstructorAssignedPractitionerCalendarSyncHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.ScheduleCreatedStudioLessPractitionerCalendarSyncHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.ClassCancelledPractitionerCalendarSyncHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.BookingOpenedStudioAnnouncementHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.ScheduleUpdatedStudioAnnouncementHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.ClassCancelledStudioAnnouncementHandler>();

        // #4599 — a multi-occurrence series's own batch event: one message per series instead of one per
        // occurrence (CreateSlotSeriesHandler now opens every occurrence silently and raises this once).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.SlotSeriesOpenedStudioAnnouncementHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.BookingCancelledStudioAnnouncementHandler>();

        // #6113 — the Telegram-side re-pointing of an account merge, behind the outbox like every other module
        // PlatformAccountsMerged reaches (#6090-6095), closing the one deviation flagged in review of PR #6105.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.PlatformAccountsMergedTelegramBindingHandler>();

        // #6090 — the Practitioner module's own step of the same merge: move the retired account's
        // PractitionerProfile onto the survivor, or refuse as a conflict if both hold one (DEC-137 §4/§5).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.PlatformAccountsMergedPractitionerProfileHandler>();

        // DEC-315 item 3 (#7579) — the one SMS to the surviving account's phone after a merge.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.PlatformAccountsMergedSurvivorSmsHandler>();

        // #6091 — the CRM module's own step of the same merge: re-point every linked_actor_id row from
        // the retired account onto the survivor, per tenant (DEC-137 §4/§6).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.CRM.PlatformAccountsMergedClientLinkHandler>();

        // #6093 — the Payments module's own step of the same merge: re-point every order and settlement row
        // billed under the retired account's PaymentClientId onto the survivor (DEC-137 §4).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PlatformAccountsMergedPaymentRecordsHandler>();

        // #6092 — the Booking module's own step of the same merge: re-point a venue-less (PlatformActor-
        // subject) booking's Subject onto the survivor. Client-subject bookings are untouched (#6091 moves
        // the CRM Client link they reference; the booking's ClientId never changes).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.PlatformAccountsMergedBookingSubjectHandler>();

        // #6092 — the Attendance module's own step of the same merge: re-point every ParticipantPart the
        // retired account holds on a still-open (Open/Closing) occurrence onto the survivor. Sealed
        // occurrences are out of scope — a sealed act is a published record.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.PlatformAccountsMergedAttendanceParticipantHandler>();

        // #6095 — the Notifications module's own step of the same merge: drop the retired account's
        // "actor:<guid>" notification-preference rows outright; the survivor's own preferences are left
        // exactly as they were (DEC-137 §4 — the one record type that is neither moved nor conflict-checked).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PlatformAccountsMergedNotificationPreferenceHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PlatformAccountsMergedNotificationRecordsHandler>();

        // #6305 — the LearningPaths module's own step of the same merge (DEC-146 ended its exemption): move the
        // retired account's teacher plans, their enrolments' owner snapshot, and its actor-subject enrolments.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.LearningPaths.PlatformAccountsMergedLearningPathsHandler>();

        // DEC-154 item 2 — the Gamification module's own step of the same merge (its exemption ended with the
        // GamificationSubject): move the retired actor's achievements, points, grants and a teacher's rewards.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PlatformAccountsMergedGamificationHandler>();

        // #11580 — the teacher's plans and packages and the gifts a person bought or activated follow them to the surviving account.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.PlatformAccountsMergedMembershipsHandler>();

        // #3736 — the membership-purchase twin of OrderOnBookingConfirmedHandler: the order exists from the
        // moment the client asks to buy a plan, priced from the purchase's frozen snapshot rather than the live
        // plan, which can be repriced or withdrawn before the payment lands.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.OrderOnMembershipPurchaseRequestedHandler>();

        // #3738 — the other end of the same purchase: an expired payment abandons the attempt AND voids the
        // order it opened, so a cancelled purchase never leaves a live debt behind (owner ruling on #3642).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipPurchaseOnPaymentExpiredHandler>();

        // #6426 — a REFUSED charge (LiqPay/#3738, Monobank/PrivatBank-terminal POS/#3830) no longer cancels on the
        // refusal itself: it starts the same grace window Booking's ReleaseSeatOnAbandonmentLapseHandler gives a
        // declined card, so the desk can retry a wrong PIN without a new purchase. Cancelling on the refusal would
        // void the order, and a voided order reads as settled — the retry this exists to allow would itself be
        // refused with payment.order_already_settled.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipPurchaseOnAbandonmentLapsedHandler>();

        // #3988 — and the case neither of the two above can reach, because both key on a Payment row's
        // transition: a tap whose checkout was REFUSED before any payment row existed (a studio with no usable
        // connection). No payment to fail, none to expire, so the purchase stayed Requested and its order live
        // with nothing watching either. LapseUnattemptedOrdersCommand announces it; this acts on it.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipPurchaseOnOrderUnattemptedHandler>();

        // #3737 — the success end: the money landed, so the client gets an ordinary Membership built from the
        // purchase's frozen snapshot. The FIRST consumer of PaymentCompleted in the codebase (#3639).
        //
        // #3820 — and it is FOUR registrations, not one, because "the money landed" is four events. PaymentCompleted
        // is the LiqPay settlement alone; Monobank, staff-recorded cash/comps and the in-person POS charge each
        // raise their own, and while only this one was registered those purchases stayed Requested forever with the
        // money on the books. Adding a settlement transition to Payment without a line here is that bug again — the
        // drainer marks an event with no subscriber handled and says nothing.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnMonobankPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnLateSettlementCreditedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnPaymentAcceptedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnPosChargeCompletedHandler>();
        // #9392 — a shop order waiting for payment is confirmed by whichever way the money lands.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.ShopOrderConfirmOnPaymentCompletedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.ShopOrderConfirmOnMonobankPaymentCompletedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.ShopOrderConfirmOnPaymentAcceptedHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.ShopOrderConfirmOnPosChargeCompletedHandler>();

        // D52-X39d (#11551) — the way back of an unactivated gift: its expiry records the money owed to the buyer, and money actually returned makes the gift Refunded.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnMembershipGiftExpiredHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipGiftOnPaymentRefundedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipGiftOnPaymentRefundedManuallyHandler>();

        // #9826 (D52-M5) — the payment of a membership EXTENSION: four registrations for the same reason as the four above (a settlement transition without a line here is the bug again).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnLiqPayHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnMonobankHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnAcceptedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnPosChargeHandler>();

        // DEC-148 rule 2 (#6362) — a walk-in's own provider-settled payment stamps their part. THREE registrations, not
        // four: PaymentAccepted is the desk marker (cash/comp), the conductor's word, and never wakes a walk-in.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.WalkInOwnPaymentOnPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.WalkInOwnPaymentOnMonobankPaymentCompletedHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.WalkInOwnPaymentOnPosChargeCompletedHandler>();

        // #4631 — the subscription subject's own lifecycle notices, the identical defect shape as #3871/#3872
        // (Booking/Payments) found a month later in Platform: until this, the only place a subject learned their
        // charge failed, they entered the PastDue grace, or they were suspended was by opening Settings and reading
        // SubscriptionSettingsBody.razor's state — a pull, never a push.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionChargeFailedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionSuspendedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionTrialExpiredNotificationHandler>();

        // #12093 — a paid period that ended for lack of a card says what a lapsed trial says; three days before, the space is reminded once.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionEndedWithoutCardNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionDiscountExpiredNotificationHandler>();

        // #5985/DEC-140 — the operator lifecycle actions' own notices, same SubscriptionSubjectNotificationHandler
        // shape as the four above. CancellationScheduled also covers the pre-existing self-service cancel path
        // (RequestSubscriptionCancellationHandler), which raises the identical event and had no notice until now.
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionTrialExtendedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionGraceGrantedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionChargeRetryRequestedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionDunningStoppedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionDunningRestartedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionSuspensionLiftedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.TenantSuspendedNotificationHandler>();
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacySpacesRemindedNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionCancellationScheduledNotificationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionInvoiceSettlementConfirmedNotificationHandler>();

        // #6036 — opens the signing requests #6035's renderer/store exist to serve: the recurring Акт per
        // confirmed invoice settlement, and the licence contract on activation (payment follows, never gates,
        // the signature — owner ruling on #4507).
        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.PeriodActSigningRequestOnSettlementHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.LicenceContractSigningRequestOnActivationHandler>();

        services.AddScoped<IOutboxEventHandler, FlowOS.Web.Analytics.Ga4PurchaseOnSubscriptionCheckoutPaidHandler>();

        return services;
    }
}
