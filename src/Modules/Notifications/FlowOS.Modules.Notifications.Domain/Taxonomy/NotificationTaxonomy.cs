// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// The single source of truth mapping each notification TemplateKey to its NotificationClassification
// (Category + Priority). Platform-defined and tenant-agnostic (blueprint §Taxonomy, #2859): the preference
// matrix (#2860), quiet hours (#2861) and digest batching (#2862) all read THIS catalog rather than
// re-deciding the classification per feature.
//
// Only the REGISTERED keys — the notification types the product actually sends, mirrored one-for-one by
// the Email.<key>.* templates — are classified explicitly. An unregistered key (the admin "send" tool and
// the POST /notifications/request API both accept an arbitrary string) falls back to Operational/Normal:
// delivered and opt-out-able — exactly today's behaviour — so this feature changes no delivery outcome. A
// safe default matters: an unknown key must never become silently opt-in-only (suppressed) or always-on.
public static class NotificationTaxonomy
{
    private static readonly NotificationClassification Default =
        new(NotificationCategory.Operational, NotificationPriority.Normal);

    /// <summary>
    /// The templates of a MESSAGE — a personal one, a team-chat mention, a team-chat message pushed to a person who chose «усі» (#9400). Their entrance is the envelope with the unread counter and
    /// «Повідомлення»; the bell keeps events (bookings, payments, changes, cancellations), never the messages (D52-X30, owner 2026-11-24, #11384). The row still exists, because it IS the push that
    /// is delivered; the bell's list and its badge simply do not read it.
    /// </summary>
    public static readonly IReadOnlyList<string> MessageTemplateKeys =
        ["conversations.message_received", "conversations.team_mention", "conversations.team_message"];

    /// <summary>True for a template the bell does not show or count (<see cref="MessageTemplateKeys"/>).</summary>
    public static bool StaysOutOfTheBell(string templateKey) => MessageTemplateKeys.Contains(templateKey, StringComparer.Ordinal);

    private static readonly Dictionary<string, NotificationClassification> Catalog = new(StringComparer.Ordinal)
    {
        // A booking you made is confirmed — a receipt of your own action. The one true always-on receipt of
        // today's three: you should not be able to book a class and then not be told it went through.
        ["booking.confirmed"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #11647 — the same fact for a person whose booking has no studio: the letter also names what the teacher set for the session (its place and price).
        ["booking.confirmed_solo"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // #3645 — a booking on your class, addressed to the studio side (instructor if linked, else the
        // Host-role account). Useful, not a receipt of the host's own action, so Operational (opt-out-able)
        // like the other studio-facing pings, not Transactional like the client's own booking.confirmed.
        ["booking.host_notified"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #3871 — the other half of the studio's picture: a seat given back. Two keys because the two
        // reasons ask different things of a host (see BookingHostCancellationNotificationHandler): someone
        // LEFT a class that may be worth refilling, versus an unpaid hold that lapsed on its own. Both are
        // Operational/Normal, matching booking.host_notified — a studio that opts out of being told a seat
        // was taken should not keep being told seats were freed.
        ["booking.host_cancelled"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        ["booking.host_seat_released"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D52-B1 (#10300) — the teacher and the space are told a class was cancelled by the «мало записів» rule, with the numbers. Operational/Normal like the host pair above.
        ["class.cancelled_min_bookings"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #7677 (D50-S4) — six hours before a class that is below its own minimum, the leader and the owner of the space are told: a quiet in-app row (push and «Потребує дії» are the next layer).
        ["class.low_attendance"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6553 — the participant's own half of BookingCancelled: someone ELSE removed a booking that was
        // theirs. Transactional like booking.confirmed above rather than Operational like the host pair:
        // a person cannot be allowed to opt out of hearing their own booking no longer exists, or they show
        // up to a class that has closed to them.
        ["booking.participant_cancelled"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // #7902 — the class a person booked in a hall is now online. Transactional like the cancellation beside it: a person cannot be allowed to opt
        // out of hearing that what they booked is no longer what they booked, or they turn up to a room that is empty.
        // D50-E9 (#7678): the space asks to move the person's booking and waits for an answer until a deadline.
        ["booking.transfer_proposed"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        ["booking.class_moved_online"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #9279 / DEC-394 — a teacher's invitation was declined or lapsed unanswered: a quiet fact for the teacher, useful but never urgent, so it may be muted like the other host-side rows.
        ["booking.invitation_declined"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #9400 — a push on every personal message (D22-M1). Operational/Normal: a person may mute messages on a channel for themselves, and quiet hours may hold one.
        ["conversations.message_received"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #9400 — a person mentioned in the team chat of a space (DEC-397 item 6): the only thing the team chat pushes. Operational/Normal, like the personal-message push.
        ["conversations.team_mention"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #9400 — a team-chat message pushed to a person who chose «усі» (board NotifSettingsTeam). Operational/Low: the loudest setting is the one the person asked for, and it is the one a quiet-hours window should hold back first.
        ["conversations.team_message"] = new(NotificationCategory.Operational, NotificationPriority.Low),
        ["booking.invitation_expired"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D52-X69 item 5 (#12188) — the space that proposed to move a person is told the person kept the booking or did not answer: a quiet fact, never urgent.
        ["booking.transfer_declined"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        ["booking.transfer_expired"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #7786 (D50-S2) — the class a person queued for was cancelled: a quiet in-app row, never a push; the booked get the loud notice from the booking side.
        ["booking.waitlist_class_cancelled"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #7427 / DEC-255 D21-S5 — the leader of a class a person booked was replaced: who they will practise with is part of what they booked, and the notice is what lets them
        // leave free, so it cannot be opted out of.
        ["booking.leader_replaced"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #7347 / DEC-385 — the class a person booked was moved after an alarm, and later got its new time: what they booked is not what it was, so neither notice can be opted out of.
        ["booking.class_moved_pending"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        ["booking.class_new_time"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #8129 — the time, place or price of a class a person booked changed: what they agreed to moved, so (as for class_moved_online and the cancellation notice) it cannot
        // be opted out of. Owner 2026-10-20: e-mail mandatory.
        ["booking.terms_changed"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // #3872 — money arrived, told to the studio side. Fanned out over all four settlement events, so
        // one key covers card, Monobank, in-person terminal and hand-recorded cash alike. Operational/Normal
        // like the three booking host keys above: useful, not a receipt of the host's own action, and a
        // studio that mutes being told a seat was taken should not keep being told it was paid for.
        // #10568 / DEC-336 item 2, DEC-337 — the payer's own «Оплату отримано»: the confirmation of a payment, so Transactional (mandatory, cannot be switched off), unlike its Operational host sibling.
        ["payment.payer_received"] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        ["payment.host_received"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #3782 — an order was just over-settled (a double-collected credit). Operational/Normal, same as
        // its payment.host_received sibling: useful for the studio to know, not a legal deadline, so a
        // studio that mutes payment pings should not keep hearing about this one either.
        ["payment.host_over_settled"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #5886 — the mirror-image alert: money the studio holds is owed back to the payer (a cancellation
        // settled after the fact, an order voided out from under a settlement, or a late success arriving
        // after the payment was already marked Failed on either rail). Operational/Normal, matching its
        // payment.host_received/payment.host_over_settled siblings for the same reason — useful, not a
        // legal deadline, and a studio that mutes payment pings should not keep hearing about this one
        // either.
        ["payment.host_refund_owed"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // D52-X73 п. 1 (#12415) — the bank returned more than a refund asked: a quiet fact in the app, like its payment siblings.
        ["payment.host_refund_overpaid"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #5625 — the third of three reminders in epic #5591: an online checkout was started and never
        // completed, so the booking stands unpaid while the seat is held. A prompt to act, not a receipt,
        // so Operational (opt-out-able) at Normal urgency — same reasoning as attendance.class.closed
        // above, whose payment-side counterpart this is.
        ["payment.client_checkout_abandoned"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #7329 (A7) - the host pressed «Нагадати»: one reminder to the payer of an order that is still owed. A prompt to act, not a receipt, so
        // Operational (opt-out-able) at Normal urgency, like the automatic checkout reminders it sits beside. NOT a one-shot template
        // (OneShotReminderTemplates): a second reminder a day later is a legitimate new request, and its correlation key carries the request's time.
        ["payment.client_payment_reminder"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // You were invited to collaborate — addressed to you, but a person may reasonably mute collaboration
        // invites, so it is Operational (opt-out-able), not a non-negotiable receipt. (#2860 split ruling.)
        ["collaboration.invited"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D49-D7a / #9546 — a platform operator took the teacher's OWN discipline off /p; the in-app notice carries the reason.
        // Operational/Normal: a notice to one person about their own page, with no legal deadline.
        // #12717 / DEC-337 — a sign-in from a device the account has not been seen on: a security notice the person cannot switch off, and one that must not wait for the morning.
        ["account.new_sign_in"] = new(NotificationCategory.Transactional, NotificationPriority.Critical),
        ["practitioner.own_discipline_taken_down"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D52-X39e (#11551) — the buyer of a gift is told it was activated: a quiet fact («Інфо»), in the app only, so Operational at Normal urgency.
        ["memberships.gift_activated"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D52-X39g (#11551) — and that the gift they paid for is ready: the same quiet in-app fact.
        ["memberships.gift_ready"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #13818 — a rule of the space gave the student a discount on one class: the same quiet in-app fact.
        ["gamification.discount_granted"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D52-X88 (#12603) — the teacher did not confirm the money in seven days and the gift order lapsed: one quiet fact to the buyer, in the app.
        ["memberships.teacher_gift_lapsed"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #5953 — a studio has offered you a hall. The mirror of collaboration.invited directly above and
        // classified the same way: addressed to you and asking for an answer, but a person may reasonably
        // mute lease offers, so Operational (opt-out-able) at Normal urgency rather than a non-negotiable
        // receipt. Unanswered it costs the venue an unfilled hall, not the recipient a missed commitment.
        ["lease.proposed"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #11645 — the rental the teacher asked for was confirmed: a quiet fact, in the app only.
        ["lease.rental_confirmed"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #13163 — the rental the teacher asked for was refused: the same quiet fact, in the app only.
        ["lease.rental_declined"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6233 — a student asked you for a session. Addressed to you and asking for an answer, but a person
        // may reasonably mute session requests, so Operational (opt-out-able) at Normal urgency — the same
        // classification as lease.proposed directly above, whose shape (an ask from someone outside your
        // studio) it shares.
        ["interest.requested"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #7422 — the outcome of a hosting request the teacher sent a studio (confirmed, declined, or expired
        // unanswered). News about something the teacher asked for, carrying no legal deadline and with the
        // state visible in their own list either way, so Operational (opt-out-able) at Normal urgency — the
        // same classification as interest.acknowledged, whose shape (the answer to an ask you made) it shares.
        [SlotHostingNotificationTemplateKeys.Confirmed] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [SlotHostingNotificationTemplateKeys.Declined] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [SlotHostingNotificationTemplateKeys.Expired] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6796 — the practitioner accepted your session request. News about something you asked for, with no
        // deadline and nothing lost by muting it (the answer is in your own «Інтерес» list either way), so
        // Operational at Normal urgency — the same classification as the request it answers, directly above.
        ["interest.acknowledged"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // D52-X63q — a class matching your own «Шукаю» request: news you asked for, mutable.
        ["seek.match"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // D52-X63c/X63d (#12156) — a space looks for a teacher of your discipline in your city: an offer with no deadline of its own, mutable. Today it is the «Потребує дії» row only; the key is the switch the person holds it by.
        [PushSettingsCatalog.SpaceSeekKey] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // D52-X63u (#12320) — a hall fitting your «Шукаю зал» request exists / a host offered you one: news you asked for, mutable. The offer's «Потребує дії» row stays when the switch is off.
        [PushSettingsCatalog.HallSeekKey] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [PushSettingsCatalog.HallSeekOfferKey] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6777 — a student recommends a studio to you (or a practitioner to your studio). A third party's
        // suggestion that grants nothing and asks for nothing by a deadline, so Operational (opt-out-able) at Normal
        // urgency — the same classification as interest.requested directly above, which it follows in shape.
        ["collaboration.recommended"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // You moved off the waitlist into the class — useful, but a person may reasonably mute waitlist
        // pings, so it too is Operational, not always-on. (#2860 split ruling.) The key still carries the
        // telegram. prefix it was first sent under; renaming it is delivery-affecting and out of scope.
        ["telegram.waitlist.promoted"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #5623 — a class you're booked on starts soon (24h and 2h before). Owner ruling (2026-09-14):
        // Operational (opt-out-able) and Normal — quiet hours may defer it, matching every other reminder
        // in this catalog; a person may reasonably mute this like any other useful-not-mandatory ping.
        ["booking.reminder.upcoming"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // D52-X25 / #11364 — the leader of the class is reminded once, by push, at the countdown; a key of its own so «Нагадування про початок» is a switch apart from the student's «Нагадування про заняття».
        ["booking.reminder.leader"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #3145 — a class you took part in has closed; go confirm you were there and move trust (the
        // closing form, #3144). A prompt to reflect, not a receipt of your own action, so Operational
        // (opt-out-able) at Normal urgency — quiet hours may defer it and a digest may batch it.
        ["attendance.class.closed"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #9161 / DEC-390 — a person told that the conductor added or withdrew their mark on a class that had already closed. Neither is a
        // receipt of the recipient's own action, so Operational (opt-out-able) at Normal urgency, like attendance.class.closed above.
        ["attendance.participant_added_after_close"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        ["attendance.participant_removed_after_close"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #5624 — a class that ended but was never closed reminds the teacher (2h), then teacher+host
        // (24h, escalation) before OccurrenceTimeoutService silently resolves it. A prompt to act, not a
        // receipt of the recipient's own action, so Operational (opt-out-able) — same reasoning as
        // attendance.class.closed above, whose reflection prompt this is the studio-side counterpart to.
        ["attendance.occurrence_needs_closing"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        ["attendance.occurrence_needs_closing_escalation"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6126 — a host added a walk-in (linked or DEC-057 surrogate) who carries a phone number, told to
        // the studio side via BookingHostRecipientResolver's chain — the roster analogue of
        // booking.host_notified/booking.host_cancelled above. Operational/Normal, same reasoning: useful,
        // not a receipt of the recipient's own action, and a studio that mutes roster pings should not keep
        // hearing about this one either.
        ["attendance.host_registered_participant"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #8656 — a visit owed to the studio that was not drawn at seal. Operational/Normal like its payment.host_* siblings.
        ["attendance.host_visit_not_drawn"] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        ["attendance.teacher_visit_not_drawn"] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #3883 — the GDPR request notifications, all six Transactional/Normal.
        //
        // TRANSACTIONAL IS "NON-NEGOTIABLE", not merely "a receipt of your own action" — the subject half
        // is both, but the operator half is only the first, and it is classified here on that ground. A
        // request the person made about their own data is the plainest receipt there is; the arrival
        // alert to the platform administrators is the mechanism enforcing a legal deadline (GDPR Art.
        // 12(3), one month), and an obligation the law places on the platform must not be silenceable by
        // the individual who happens to hold the role. Operational would let one preference toggle put
        // the product back in the state #3883 exists to end — a request nobody is told about.
        //
        // Normal, not Critical: quiet hours may hold any of these until morning, which costs hours of a
        // one-month clock and spares a person a 3 a.m. alert. Critical is for urgency this does not have.
        [PrivacyNotificationTemplateKeys.ExportRequested] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.DeletionRequested] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.ExportCompleted] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.DeletionCompleted] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.ExportRejected] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #4619 — the export-ready handover. Transactional for a reason the six above only half share: it
        // is not merely a receipt, it is the DELIVERY of a legal obligation, and an opt-out that silenced
        // it would leave the platform owing a dossier it has assembled and cannot hand over.
        [PrivacyNotificationTemplateKeys.ExportReady] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.DeletionRejected] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.DeletionCancelled] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // DEC-324 / DEC-336 (D42-C2) — documents are one of the few things e-mail carries by default and cannot be unsubscribed from: a person is bound by the version that takes effect.
        [LegalNotificationTemplateKeys.VersionAnnounced] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // #3915 — the reminder is Transactional for the same reason its arrival twin is: it is the
        // mechanism enforcing a legal deadline, and Operational would put it one preference toggle away
        // from the silence this whole slice exists to end.
        [PrivacyNotificationTemplateKeys.ExportPendingReminder] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.DeletionPendingReminder] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // #4621 — the day-21 escalation. Transactional for the same reason as the reminder pair above, and
        // Normal rather than Critical deliberately: Critical bypasses quiet hours, and waking somebody at
        // 3 a.m. buys hours out of the nine days this signal exists to leave them. The urgency is carried
        // by the message being DIFFERENT and arriving once, not by the hour it arrives at.
        [PrivacyNotificationTemplateKeys.ExportOverdueEscalation] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.DeletionOverdueEscalation] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #10541 — the correction obligation: Transactional for the same reasons as its export and deletion twins.
        [PrivacyNotificationTemplateKeys.CorrectionRequested] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.CorrectionCompleted] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.CorrectionRejected] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.CorrectionPendingReminder] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [PrivacyNotificationTemplateKeys.CorrectionOverdueEscalation] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // #3922 — a locale-density conversion lead arrived, addressed to the platform administrators.
        // Operational/Normal, deliberately NOT Transactional like its privacy neighbour: the privacy pair
        // is classified Transactional because it is the mechanism enforcing a legal deadline that the
        // individual holding the role must not be able to silence. A sales lead carries no such obligation
        // — losing one is a real loss and not a breach — so an administrator who mutes platform pings is
        // entitled to mute this one.
        [ConversionNotificationTemplateKeys.LeadCaptured] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #4171 — a public /feedback submission arrived, addressed to the platform administrators. Same
        // reasoning as the conversion lead directly above: Operational, not Transactional — a feedback
        // message carries no legal deadline, so an administrator who mutes platform pings is entitled to
        // mute this one too.
        [FeedbackNotificationTemplateKeys.SubmissionCaptured] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6977 — the four SUBMITTER-facing status notes (received, in-progress, issue-created, reviewed).
        // Operational/Normal, same family as collaboration.invited: addressed to the submitter and useful,
        // but carrying no legal deadline, so an opted-in person who mutes platform pings is entitled to mute
        // these too. Deliberately NOT Transactional — none is a receipt the person cannot be allowed to miss.
        [FeedbackNotificationTemplateKeys.Received] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [FeedbackNotificationTemplateKeys.InProgress] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [FeedbackNotificationTemplateKeys.IssueCreated] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [FeedbackNotificationTemplateKeys.Reviewed] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [FeedbackNotificationTemplateKeys.Released] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        // #7586 — a message about this space, passed on by the platform. Operational: news with no deadline a host may mute.
        [FeedbackNotificationTemplateKeys.HandedOver] = new(NotificationCategory.Operational, NotificationPriority.Normal),

        // #6976 — a release window's changelog was published for an audience you belong to. Operational/Low:
        // helpful news about the product, never a receipt and carrying no deadline, so it must be opt-out-able
        // (Operational) and the lowest urgency (Low) — quiet hours may defer it and a digest may batch it, the
        // same classification as the first-run nudges below. In-app only (no Email.* template — see
        // EmailLetterComposerTests.IsInAppOnly).
        [ReleaseNotificationTemplateKeys.ReleasePublished] = new(NotificationCategory.Operational, NotificationPriority.Low),

        // D52-X63v (5) — Operational/Low, so a daily digest batches it and it is never a letter of its own.
        [DemandNotificationTemplateKeys.NewGroupNearby] = new(NotificationCategory.Operational, NotificationPriority.Low),

        // #2876 — first-run "next step" nudges. Operational/Low, uniformly: onboarding guidance is helpful
        // but never a receipt, so it must be opt-outable (Operational) and the lowest-urgency class (Low),
        // so quiet hours defer it and a digest may batch it. NudgeTemplateKeys is the shared key source.
        [NudgeTemplateKeys.StudentCompleteProfile] = new(NotificationCategory.Operational, NotificationPriority.Low),
        [NudgeTemplateKeys.StudentFindClass] = new(NotificationCategory.Operational, NotificationPriority.Low),
        [NudgeTemplateKeys.StudentAddEmail] = new(NotificationCategory.Operational, NotificationPriority.Low),
        [NudgeTemplateKeys.TeacherSetDisciplines] = new(NotificationCategory.Operational, NotificationPriority.Low),
        [NudgeTemplateKeys.TeacherCreateClass] = new(NotificationCategory.Operational, NotificationPriority.Low),
        [NudgeTemplateKeys.HostCreateClass] = new(NotificationCategory.Operational, NotificationPriority.Low),
        [NudgeTemplateKeys.HostInviteClients] = new(NotificationCategory.Operational, NotificationPriority.Low),

        // #4631 / DEC-336 (D42-C2, #7621) — the Pro subscription's own lifecycle notices, to the subscription's owner. Transactional: DEC-336 names «the Pro subscription
        // (to the owner)» among the only e-mail that is mandatory by default, and a mandatory one cannot be switched off. #4631 had them Operational («a subject who mutes
        // platform pings may mute these too»); the owner's ruling supersedes it — a lapse, a suspension, a trial that ended or a price that changed is not news a person
        // may miss by having muted the pings. The priority stays Normal: quiet hours may still hold a notice to the morning, which is a fair trade for not waking someone
        // at 3 a.m. over a billing lapse.
        [SubscriptionNotificationTemplateKeys.ChargeFailed] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.Suspended] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.TrialExpired] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.CardMissing] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #10483 / DEC-267 — a reminder of an ask that waits for the person's answer. Operational: a person who mutes reminders may mute this one.
        [ReplyDeadlineReminder.TemplateKey] = new(NotificationCategory.Operational, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.EndedWithoutCard] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.DiscountExpired] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // The operator's lifecycle actions on a subscription (#5985, DEC-140): each notifies the owner (item 10), and each changes what they pay or whether Pro runs,
        // so each is Transactional like the four above. They were left out of the catalogue and so fell to the Operational default — a mute switch on a billing notice.
        [SubscriptionNotificationTemplateKeys.TrialExtended] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.GraceGranted] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.ChargeRetryRequested] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.DunningStopped] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.DunningRestarted] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.SuspensionLifted] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.CancellationScheduled] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        [SubscriptionNotificationTemplateKeys.InvoiceSettlementConfirmed] = new(NotificationCategory.Transactional, NotificationPriority.Normal),

        // DEC-339 item 3 (#7628) — the operator suspended the space: its bookings stop, so the owner must not miss it by having muted pings. Transactional, like the Pro notices above.
        [TenantNotificationTemplateKeys.Suspended] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
        // #13553 — the reminder about a person's deletion request: a data-law term runs, so it cannot be switched off.
        [PrivacyNotificationTemplateKeys.DeletionSpaceReminder] = new(NotificationCategory.Transactional, NotificationPriority.Normal),
    };

    // The notification types the product sends today (the registered set) — for tests and admin surfaces.
    public static IReadOnlyCollection<string> RegisteredKeys { get; } = Catalog.Keys.ToArray();

    public static bool IsRegistered(string templateKey) => Catalog.ContainsKey(templateKey);

    // D52-X63r (owner 05.12) — the one exception to DEC-336: the «Шукаю» match e-mail is on until the person switches the row
    // «Заняття, які ви шукали» off; the person asked for exactly this letter by leaving the request.
    // #13505 (owner 25.12) — the second: the reply-deadline reminder, whose ask lapses if the letter does not come.
    public static bool IsEmailOnByDefault(string templateKey) =>
        templateKey is "seek.match" or PushSettingsCatalog.HallSeekKey or PushSettingsCatalog.HallSeekOfferKey or ReplyDeadlineReminder.TemplateKey;

    /// <summary>Whether a channel is off until the person switches it on: asked by the delivery gate and by the settings screen, so they cannot disagree.</summary>
    public static bool IsOffByDefault(string templateKey, NotificationChannel channel) =>
        Classify(templateKey).IsOffByDefaultOn(channel) && !(channel is NotificationChannel.Email && IsEmailOnByDefault(templateKey));

    // Every key resolves: a registered key to its explicit classification, any other to the safe
    // Operational/Normal default.
    public static NotificationClassification Classify(string templateKey) =>
        Catalog.TryGetValue(templateKey, out var classification) ? classification : Default;
}
