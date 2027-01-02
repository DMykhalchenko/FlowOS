// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// Which mood each of the twenty letters the product sends renders in, and which parameters become fact
/// rows. The table half of docs/ui/components/EmailLetter/spec.md §Mood → template key map.
/// </summary>
/// <remarks>
/// <para>The six `nudge.*` keys are deliberately absent and must not be added: they carry no `Email.*` resx
/// entry at all and are in-app only by design. Resolving one for email throws
/// `notification.email_template_missing` before this map is ever consulted, which is the correct behaviour
/// and not a gap to fill.</para>
///
/// <para>An UNREGISTERED key — the admin "send" tool and `POST /notifications/request` both accept an
/// arbitrary string — has no mood, and <see cref="TryResolveMood"/> answers false. The caller then sends
/// the plain-text message it always sent. That is the safe direction: an arbitrary key has no anatomy we
/// can claim to know, and guessing one puts a stranger's text under a FlowOS wordmark with an eyebrow
/// asserting what kind of letter it is.</para>
/// </remarks>
internal static class EmailLetterMoodMap
{
    /// The two auth mails, which resolve from `PublicResource` and never pass through
    /// `IEmailTemplateResolver`. Their "template key" is the resx prefix, not a notification key.
    internal const string PasswordResetKey = "Email.PasswordReset";
    internal const string ConfirmEmailKey = "Email.ConfirmEmail";
    internal const string PhoneClaimKey = "Email.PhoneClaim";

    private static readonly Dictionary<string, EmailLetterMood> Moods = new(StringComparer.Ordinal)
    {
        // 1 · КЛЮЧ — the link is the message. Both carry their own absolute URL as `{0}`.
        [PasswordResetKey] = EmailLetterMood.Key,
        [ConfirmEmailKey] = EmailLetterMood.Key,
        [PhoneClaimKey] = EmailLetterMood.Key,

        // 2 · ЗВЕРШЕНО — a finished thing. No CTA, whatever the resolver says.
        ["booking.confirmed"] = EmailLetterMood.Settled,
        [BookingConfirmedNotificationHandler.StudioLessTemplateKey] = EmailLetterMood.Settled,
        ["payment.host_received"] = EmailLetterMood.Settled,
        ["payment.payer_received"] = EmailLetterMood.Settled,
        [PrivacyNotificationTemplateKeys.ExportCompleted] = EmailLetterMood.Settled,
        [PrivacyNotificationTemplateKeys.DeletionCompleted] = EmailLetterMood.Settled,

        // 3 · РУХ — something moved in work you host.
        ["booking.host_notified"] = EmailLetterMood.Movement,
        // #7626 (D42-E5) — something moved in the reader's own account, and «Це не я» is the point of the letter for whoever it was not.
        [NewSignInNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        ["booking.host_cancelled"] = EmailLetterMood.Movement,
        ["booking.host_seat_released"] = EmailLetterMood.Movement,
        ["class.cancelled_min_bookings"] = EmailLetterMood.Movement,
        // #6126 — the roster analogue of the three keys above: something moved in work you host.
        [AttendanceHostRegisteredParticipantNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        // #6553 — the participant's own half of BookingCancelled. Not ЗАВЕРШЕНО, despite reading as a
        // finished fact: unlike booking.confirmed (something the reader wanted), a cancellation the reader
        // did not choose is worth a CTA back into the app to find another class, and Movement is the one
        // mood that allows one without a deadline row it does not have (ВІКНО) or a duty framing that does
        // not fit (ЧЕРГА). The "host-facing" framing in this spec's own prose describes every OTHER member
        // of this bucket, not a rule TryResolveMood or AllowsCallToAction enforces.
        [BookingParticipantCancellationNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        // #7902 — the class the reader booked in a hall is now online: something moved in what they hold, and the CTA (the class page, where the way in
        // and the way out both are) is the point of the letter, which is why it is Movement and not ЗАВЕРШЕНО.
        [ClassMovedOnlineNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        [SlotLeaderReplacedNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        [ClassMovedPendingNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        [BookingTransferProposedNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        [ClassNewTimeChosenNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        [ClassTermsChangedNotificationHandler.TemplateKey] = EmailLetterMood.Movement,
        [ConversionNotificationTemplateKeys.LeadCaptured] = EmailLetterMood.Movement,
        [FeedbackNotificationTemplateKeys.SubmissionCaptured] = EmailLetterMood.Movement,
        [FeedbackNotificationTemplateKeys.HandedOver] = EmailLetterMood.Movement,

        // #4631 — the three TERMINAL subscription transitions: something about the subject's OWN account
        // moved, and a CTA (reactivate / review billing) is exactly what a Movement letter offers, unlike
        // ЗВЕРШЕНО (which forbids one by rule). Suspended and TrialExpired both end in the same state
        // (Pro off, data preserved, reactivatable) reached by different paths; DiscountExpired is the same
        // shape at lower stakes (price only, not access).
        [SubscriptionNotificationTemplateKeys.Suspended] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.TrialExpired] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.CardMissing] = EmailLetterMood.Movement,
        [ReplyDeadlineReminder.TemplateKey] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.EndedWithoutCard] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.DiscountExpired] = EmailLetterMood.Movement,
        // DEC-336 (#7621) — the operator's lifecycle notices on a subscription. They were classified nowhere and so had no mood: a letter with no mood silently
        // falls back to plain text. Each is something about the subject's OWN account that moved (Movement, a call to Settings), except the receipt, which has
        // settled and asks for nothing (Settled — no call to action by rule).
        [SubscriptionNotificationTemplateKeys.TrialExtended] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.GraceGranted] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.ChargeRetryRequested] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.DunningStopped] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.DunningRestarted] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.SuspensionLifted] = EmailLetterMood.Movement,
        [TenantNotificationTemplateKeys.Suspended] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.CancellationScheduled] = EmailLetterMood.Movement,
        [SubscriptionNotificationTemplateKeys.InvoiceSettlementConfirmed] = EmailLetterMood.Settled,

        // 4 · ВІКНО — yours for a while.
        // #4619 — a link good for seven days and five uses is ВІКНО by definition, and the mood matters
        // beyond the palette: ЗВЕРШЕНО forbids a call to action, and this letter is the call to action.
        [PrivacyNotificationTemplateKeys.ExportReady] = EmailLetterMood.Window,
        // #13553 (board PlatformPrivacyReminderLetter) — the letter's point is the answer to support, inside the term.
        [PrivacyNotificationTemplateKeys.DeletionSpaceReminder] = EmailLetterMood.Window,
        ["telegram.waitlist.promoted"] = EmailLetterMood.Window,
        ["attendance.class.closed"] = EmailLetterMood.Window,
        ["attendance.participant_added_after_close"] = EmailLetterMood.Settled,
        ["attendance.participant_removed_after_close"] = EmailLetterMood.Settled,
        ["collaboration.invited"] = EmailLetterMood.Window,
        // #5953 — a hall offered for a window you must answer within, and the letter's whole point is the
        // CTA back to the cell where the answer is given. ВІКНО for the same reason its mirror
        // «collaboration.invited» directly above is, rather than ЗВЕРШЕНО (which forbids a CTA by rule).
        [HostLeaseProposedNotificationHandler.TemplateKey] = EmailLetterMood.Window,
        // #6233 — a student asks for a session at a time; the letter's point is the CTA back to answer it,
        // so ВІКНО for the same reason the lease offer directly above is.
        [SessionInterestRequestedNotificationHandler.TemplateKey] = EmailLetterMood.Window,
        // D52-X63q — a class that appeared; the letter's point is «Записатися».
        [SeekMatchNotificationHandler.TemplateKey] = EmailLetterMood.Window,
        [FlowOS.Modules.Notifications.Domain.Taxonomy.DemandNotificationTemplateKeys.NewGroupNearby] = EmailLetterMood.Window,
        // D52-X63u — a hall that fits the teacher's request / a host's offer of one; the letter's point is the CTA back to the answer, so ВІКНО.
        [HallSeekHallAvailableNotificationHandler.Key] = EmailLetterMood.Window,
        [HallSeekOfferMadeNotificationHandler.Key] = EmailLetterMood.Window,
        // #6796 — the answer to that request; the letter's point is the CTA back to the session it leads to, so ВІКНО.
        [SessionInterestAcknowledgedNotificationHandler.TemplateKey] = EmailLetterMood.Window,
        // #6777 — a suggestion to consider a collaboration; the letter's point is the CTA back to act on it, so
        // ВІКНО for the same reason the session-interest letter directly above is.
        [CollaborationRecommendedNotificationHandler.TemplateKey] = EmailLetterMood.Window,
        // #5623 — a class you're booked on is coming up; the letter's whole point is its CTA back to the
        // class. ВІКНО, same as the class-closed and waitlist-promoted reminders above.
        ["booking.reminder.upcoming"] = EmailLetterMood.Window,
        ["booking.reminder.leader"] = EmailLetterMood.Window,

        // 5 · ЧЕРГА — a duty with a clock someone else set.
        [PrivacyNotificationTemplateKeys.ExportRequested] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.DeletionRequested] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.ExportPendingReminder] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.DeletionPendingReminder] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.ExportOverdueEscalation] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.DeletionOverdueEscalation] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.CorrectionRequested] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.CorrectionPendingReminder] = EmailLetterMood.Queue,
        [PrivacyNotificationTemplateKeys.CorrectionOverdueEscalation] = EmailLetterMood.Queue,
        ["payment.host_over_settled"] = EmailLetterMood.Queue,

        // #5886 — an unresolved obligation with the same shape as the over-settled credit directly above:
        // money the studio holds that it does not get to keep. ЧЕРГА for the identical reason — a duty
        // with a clock, no CTA by rule (the resolution — refund the payer — happens outside FlowOS).
        ["payment.host_refund_owed"] = EmailLetterMood.Queue,

        // #8656 — a duty for the studio (a visit was not drawn and nothing retries it), no CTA by rule: same shape as the pair above.
        ["attendance.host_visit_not_drawn"] = EmailLetterMood.Queue,
        ["attendance.teacher_visit_not_drawn"] = EmailLetterMood.Queue,

        // #5624 — close the class before OccurrenceTimeoutService resolves it silently: a duty with a
        // clock someone else (the timeout sweep) set, same shape as the privacy overdue-escalation pair.
        ["attendance.occurrence_needs_closing"] = EmailLetterMood.Queue,
        ["attendance.occurrence_needs_closing_escalation"] = EmailLetterMood.Queue,

        // #5625 — an abandoned online checkout: a duty with a clock the seat itself imposes (held until
        // the class starts, never released automatically by this reminder).
        ["payment.client_checkout_abandoned"] = EmailLetterMood.Queue,
        ["payment.client_payment_reminder"] = EmailLetterMood.Queue,

        // #4631 — a duty with a clock: fix the payment method before the next retry date, or before the
        // dunning limit is reached and the subscription is suspended (that terminal outcome has its own
        // Movement notice, above — this one is the warning, not the fact).
        [SubscriptionNotificationTemplateKeys.ChargeFailed] = EmailLetterMood.Queue,

        // 6 · ВІДМОВА — we could not do what you asked.
        [PrivacyNotificationTemplateKeys.ExportRejected] = EmailLetterMood.Refusal,
        [PrivacyNotificationTemplateKeys.DeletionRejected] = EmailLetterMood.Refusal,
        [PrivacyNotificationTemplateKeys.CorrectionRejected] = EmailLetterMood.Refusal,
        [PrivacyNotificationTemplateKeys.DeletionCancelled] = EmailLetterMood.Settled,
        [PrivacyNotificationTemplateKeys.CorrectionCompleted] = EmailLetterMood.Settled,

        // DEC-324 — a version takes effect at a date somebody else set; until then the one in force stays. A duty with a clock, no fact block.
        [LegalNotificationTemplateKeys.VersionAnnounced] = EmailLetterMood.Queue,
    };

    /// <summary>
    /// The parameters that become fact rows, in render order. Only the keys whose `.Body.Templated` variant
    /// already interpolates values have any — a fact block is a re-presentation of what the letter already
    /// says, never a second lookup.
    /// </summary>
    /// <remarks>
    /// ВІКНО's other two keys, `attendance.class.closed` and `collaboration.invited`, are absent for the
    /// same reason: neither template produces any parameter at all, so there is nothing to tabulate. Only
    /// `telegram.waitlist.promoted` has one, since #4143 gave it `{DeadlineAt}` — the accent-inked row the
    /// spec names as the mood's one exception (§ The accent ink touches exactly two things).
    /// </remarks>
    private static readonly Dictionary<string, EmailLetterFact[]> Facts = new(StringComparer.Ordinal)
    {
        ["payment.host_received"] = [new("Price", Kind: EmailLetterFactKind.Numeric), new("Name")],
        ["payment.payer_received"] = [new("Item"), new("When"), new("Where"), new("Price", Kind: EmailLetterFactKind.Numeric), new("Number", Kind: EmailLetterFactKind.Numeric)],

        // Board SeekMatchEmail: up to three classes as rows of one table.
        [PrivacyNotificationTemplateKeys.DeletionSpaceReminder] = [new("Person"), new("SpaceName"), new("Term")],
        [SeekMatchNotificationHandler.TemplateKey] =
        [
            new("SeekClass1"), new("SeekWhen1"), new("SeekWhere1"), new("SeekPlaces1"),
            new("SeekClass2"), new("SeekWhen2"), new("SeekWhere2"), new("SeekPlaces2"),
            new("SeekClass3"), new("SeekWhen3"), new("SeekWhere3"), new("SeekPlaces3"),
        ],

        // D42-E1 / K-E1 (DEC-337) — the table of details a participant's letter opens with: what, when, where. Each of these keys' `.Body.Templated` states
        // the same facts in a sentence, which is what a fact block re-presents in a form you can scan. The sum is the `Price` row the shell already draws
        // (Numeric); the payer's «Оплату отримано» (#10568) is the one key with a payment-number row.
        ["booking.confirmed"] = [new("ClassName"), new("When"), new("Where")],
        [BookingConfirmedNotificationHandler.StudioLessTemplateKey] = [new("ClassName"), new("When"), new("Where"), new("Price", Kind: EmailLetterFactKind.Numeric)],
        [NewSignInNotificationHandler.TemplateKey] = [new("Device"), new("When"), new("Way")],
        ["booking.participant_cancelled"] = [new("ClassName"), new("When"), new("Where")],
        ["booking.reminder.upcoming"] = [new("ClassName"), new("When")],
        ["booking.reminder.leader"] = [new("ClassName"), new("When")],
        ["booking.class_moved_online"] = [new("ClassName"), new("When")],
        ["booking.transfer_proposed"] = [new("ClassName"), new("From"), new("To"), new("Proposer")],
        ["booking.class_moved_pending"] = [new("ClassName"), new("When")],
        ["booking.class_new_time"] = [new("ClassName"), new("When")],

        // Their `.Body.Templated` reads as a SENTENCE — "Olena just booked a spot in Yoga." — so the rows
        // re-present the same facts in a form you can scan, which is what a fact block is for.
        ["booking.host_notified"] = [new("Name"), new("ClassName")],
        ["booking.host_cancelled"] = [new("Name"), new("ClassName")],
        ["booking.host_seat_released"] = [new("Name"), new("ClassName")],
        ["class.cancelled_min_bookings"] = [new("ClassName"), new("Booked"), new("Min")],
        [AttendanceHostRegisteredParticipantNotificationHandler.TemplateKey] = [new("Name"), new("ClassName")],

        // #4143 — the ВІКНО archetype. The value renders in the accent ink, the one sanctioned exception to
        // "the accent touches only the rule and the eyebrow" (spec § The fact block).
        ["telegram.waitlist.promoted"] = [new("DeadlineAt", Kind: EmailLetterFactKind.Deadline)],

        // #5953 — the offer's terms, re-presented as rows: its `.Body.Templated` reads as a sentence
        // («Студія «Sakura» пропонує вам приміщення на період … Оренда: …»), which is exactly what a fact block
        // is for. The window is the ВІКНО archetype's accent-inked value, the same role DeadlineAt plays
        // above; the rate is a Numeric row, as every money row is.
        // `Name` is deliberately NOT a row: the studio is the SUBJECT of the sentence above, and
        // `Email.Fact.Name` reads «Ім'я» — a label written for a person, which is what it labels
        // everywhere else in this table.
        [HostLeaseProposedNotificationHandler.TemplateKey] =
            [new("Window", Kind: EmailLetterFactKind.Deadline), new("Price", Kind: EmailLetterFactKind.Numeric)],

        // `platform.conversion_lead_captured` is DELIBERATELY absent, though the spec names it "the only
        // five-row block" and its five parameters are right there.
        //
        // Its `.Body.Templated` is not a sentence — it is already the table, verbatim: "A visitor left
        // their contact on /bring-flowos:\n\nName: {Name}\nEmail: {Email}\nCity: {City}\nDiscipline:
        // {Discipline}\nSubmitted: {SubmittedAt}" (same shape in uk). Adding the rows renders those five
        // label/value pairs TWICE in one letter — once as prose lines, once in the block directly beneath.
        //
        // A fact block earns its place by re-presenting what the prose states in passing; here there is no
        // prose to re-present. Dropping the plain-text list instead was considered and rejected: it is the
        // whole of #3922 (an administrator told a lead exists and given no way to reach the person), and it
        // is what a text-only client shows. Recorded in spec.md → The six moods, mood 3.
        //
        // `platform.feedback_submission_captured` is DELIBERATELY absent for the identical reason (#4171):
        // its `.Body.Templated` is already the Name/Email/Message/SubmittedAt list, verbatim — adding rows
        // would render the same four facts twice in one letter.
    };

    internal static bool TryResolveMood(string templateKey, out EmailLetterMood mood) =>
        Moods.TryGetValue(templateKey, out mood);

    /// <summary>
    /// The fact rows for a key, already filtered by what the mood permits. ЧЕРГА and ВІДМОВА suppress the
    /// block by rule even where parameters exist — `payment.host_over_settled` carries `{Price}` and
    /// `{Name}` and still renders none, because the unresolved credit lives in the order, not the letter,
    /// and a copy here goes stale the moment the queue moves.
    /// </summary>
    internal static IReadOnlyList<EmailLetterFact> FactsFor(string templateKey, EmailLetterMood mood)
    {
        if (mood is EmailLetterMood.Key or EmailLetterMood.Queue or EmailLetterMood.Refusal)
            return [];

        return Facts.TryGetValue(templateKey, out var facts) ? facts : [];
    }

    /// <summary>
    /// Whether the mood permits a CTA at all, before the question of whether a destination exists.
    /// </summary>
    /// <remarks>
    /// ЗВЕРШЕНО and ВІДМОВА answer false BY RULE, not by plumbing, and the two rules are different. A letter
    /// that reports a finished thing and then offers a button teaches the reader that every letter has one,
    /// which is what makes the ones that matter invisible. A refusal has no self-service remedy, so a button
    /// would imply one that does not exist — its next step is a human, carried by the postscript.
    /// </remarks>
    internal static bool AllowsCallToAction(EmailLetterMood mood) =>
        mood is not (EmailLetterMood.Settled or EmailLetterMood.Refusal);

    /// The keys this map claims to cover — for the test that holds it against the resx catalogue.
    internal static IReadOnlyCollection<string> MappedKeys { get; } = Moods.Keys.ToArray();
}

/// <param name="ParameterKey">
/// The notification parameter this row reads. A row whose parameter is absent is not rendered — the same
/// direction `EmailTemplateResolver` takes when a required parameter is missing.
/// </param>
/// <param name="Kind">How the value renders — see <see cref="EmailLetterFactKind"/>.</param>
internal sealed record EmailLetterFact(string ParameterKey, EmailLetterFactKind Kind = EmailLetterFactKind.Plain);

/// <summary>How a fact row's VALUE renders. The label is never affected.</summary>
internal enum EmailLetterFactKind
{
    /// <summary>The `--sumi` ink, `--sans` face — every fact row but the two below.</summary>
    Plain,

    /// <summary>
    /// `font-variant-numeric: tabular-nums` in the numeric face, so prices and timestamps align down the
    /// column. The webfont will not load in most clients; `tabular-nums` on the system face is the half
    /// that actually matters.
    /// </summary>
    Numeric,

    /// <summary>
    /// The mood's accent ink (`--ouchre-ink`) rather than `--sumi` — the ВІКНО mood's one exception to the
    /// rule that the accent touches only the rule and the eyebrow (spec § The fact block).
    /// </summary>
    Deadline,
}
