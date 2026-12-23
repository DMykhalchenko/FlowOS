// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Notifications;

// #1967 — an email needs a subject and a body; a Telegram message needs neither. The template keys are the
// SAME keys (`booking.confirmed`, `collaboration.invited`), so a notification requested once can be delivered
// on whichever channel can actually reach the person.
public interface IEmailTemplateResolver
{
    (string Subject, string Body) Resolve(string templateKey, IReadOnlyDictionary<string, string>? parameters = null);
}

internal sealed class EmailTemplateResolver : IEmailTemplateResolver
{
    // #3890 — the four "host" legs, the only templates this contract carries named placeholders for.
    // Every other key resolves exactly as before: no entry here, no substitution attempted.
    private static readonly Dictionary<string, string[]> RequiredParameters = new(StringComparer.Ordinal)
    {
        // #5599 — the Required Content Contract (AGENTS.md → notification-pipeline-blueprint.md): event
        // identity, delivery address, and a deep link. TargetRoute is not here — it is consumed directly by
        // NotificationTarget.Resolve, never substituted into body text (same reason the host legs below
        // never list it).
        ["booking.confirmed"] = ["ClassName", "When", "Where", "DeliveredTo"],
        // #11647 — the studio-less twin: also the price, and the place is the free text the teacher gave.
        [BookingConfirmedNotificationHandler.StudioLessTemplateKey] = ["ClassName", "When", "Where", "Price", "DeliveredTo"],
        // #12717 — a sign-in from a new device: which device, when, and how; the address it went to.
        [NewSignInNotificationHandler.TemplateKey] = ["Device", "When", "Way", "DeliveredTo"],
        // #5623 — the upcoming-class reminder (24h/2h before start).
        ["booking.reminder.upcoming"] = ["ClassName", "When"],
        ["booking.reminder.leader"] = ["ClassName", "When"],
        [DemandNotificationTemplateKeys.NewGroupNearby] = ["Discipline", "Part", "Place", "People"],
        // #6553 — the participant's own half of BookingCancelled. No DeliveredTo: unlike booking.confirmed,
        // the recipient can be a bare platform actor with no CRM client to read an email off of, and the
        // address is resolved at send time regardless (EmailNotificationDispatchWorker.ResolveAddressAsync) —
        // this field is display-only, and this template does not need to restate where it was sent.
        ["booking.participant_cancelled"] = ["ClassName", "When", "Where"],
        ["booking.class_moved_online"] = ["ClassName", "When"],
        [BookingTransferProposedNotificationHandler.TemplateKey] = ["ClassName", "From", "To", "Proposer"],
        ["booking.class_moved_pending"] = ["ClassName", "When"],
        ["booking.class_new_time"] = ["ClassName", "When"],
        // #8129 — the subject names the class; the body says when and what changed.
        ["booking.terms_changed"] = ["ClassName", "When", "Changes"],
        ["booking.host_notified"] = ["Name", "ClassName"],
        ["booking.host_cancelled"] = ["Name", "ClassName"],
        ["booking.host_seat_released"] = ["Name", "ClassName"],
        ["class.cancelled_min_bookings"] = ["ClassName", "Booked", "Min"],
        // #6126 — the roster analogue of the two booking-host keys above.
        ["attendance.host_registered_participant"] = ["Name", "ClassName"],
        ["payment.host_received"] = ["Name", "Price"],
        ["payment.payer_received"] = ["Price"],
        ["payment.host_over_settled"] = ["Name", "Price"],
        // #5886 — the refund-owed twin of the two entries above.
        ["payment.host_refund_owed"] = ["Name", "Price"],

        // #5625 — PaymentReminderSweeper always resolves the amount off the fresh Payment row it just
        // reconciled, so this is supplied on every send; the static Body below is still the fallback of
        // last resort, same discipline as every other entry in this table.
        ["payment.client_checkout_abandoned"] = ["Price"],
        ["payment.client_payment_reminder"] = ["Price"],

        // #5502 — the requester's email, resolved as-of-now by the arrival handler
        // (`PrivacyRequestArrivedNotificationHandler`). Missing exactly when the account no longer
        // resolves, same as every other key here: the static Body below is what a replay or a deleted
        // account falls back to.
        [PrivacyNotificationTemplateKeys.ExportRequested] = ["Name"],
        [PrivacyNotificationTemplateKeys.DeletionRequested] = ["Name"],
        [PrivacyNotificationTemplateKeys.CorrectionRequested] = ["Name"],

        // #5953 — the offer's own terms, resolved at request time by HostLeaseProposedNotificationHandler:
        // whose venue, for which window, at what rate. Name is absent exactly when the tenant no longer
        // resolves, and the static Body is what that falls back to.
        [HostLeaseProposedNotificationHandler.TemplateKey] = ["Name", "Window", "Price"],

        // #6233 — who is asking and for when, resolved at request time by
        // SessionInterestRequestedNotificationHandler. Name is absent exactly when the student has no profile
        // to name; the static Body is what that falls back to. Note is optional and is not a required key.
        [SessionInterestRequestedNotificationHandler.TemplateKey] = ["Name", "Window"],

        // #6796 — who accepted, resolved at request time by SessionInterestAcknowledgedNotificationHandler. Name is
        // absent exactly when the practitioner has no profile to name; the static Body is what that falls back to.
        [SessionInterestAcknowledgedNotificationHandler.TemplateKey] = ["Name"],

        // #6777 — who recommends and whom, resolved at request time by CollaborationRecommendedNotificationHandler.
        // Either is absent exactly when it no longer resolves to a name; the static Body is what that falls back to.
        // Note is optional and is not a required key.
        [CollaborationRecommendedNotificationHandler.TemplateKey] = ["Name", "Subject"],

        // #4143 — the ВІКНО mood's one deadline, pre-formatted by WaitlistPromotedNotificationHandler.
        ["telegram.waitlist.promoted"] = ["DeadlineAt"],

        // #3922 — the conversion lead's own details. Unlike the host legs above, this one has no screen to
        // fall back to: FlowOS holds no leads queue, so an administrator who receives the static Body has
        // been told a lead exists and given no way to reach the person.
        [ConversionNotificationTemplateKeys.LeadCaptured] = ["Name", "Email", "City", "Discipline", "SubmittedAt"],

        // #4171 — the /feedback form's own details. Same reasoning as the conversion lead above: no queue
        // to fall back to, so a static Body tells an administrator a submission exists and gives them no
        // way to read it.
        [FeedbackNotificationTemplateKeys.SubmissionCaptured] = ["Name", "Email", "Message", "SubmittedAt"],

        // #7677 — the space of a confidential class is told without the counts and gets the plain body.
        ["class.low_attendance"] = ["ClassName", "When", "Booked", "Capacity"],

        // #7586 — the text and the error number reach the space's hosts; the sender's contact never does (DEC-322).
        [FeedbackNotificationTemplateKeys.HandedOver] = ["Number", "Message", "Screen", "TraceId"],

        // #4631 — only ChargeFailed's templated body names parameters (Price, DunningAttempt); it always
        // supplies both (SubscriptionChargeFailedNotificationHandler re-reads the aggregate for the price).
        // The other three subscription keys have no `.Body.Templated` at all — nothing here for them, same
        // as the rest of this table's silent majority.
        [SubscriptionNotificationTemplateKeys.ChargeFailed] = ["Price", "DunningAttempt"],

        // #5985/DEC-140 — the operator lifecycle actions' own three parameterized keys. ChargeRetryRequested/
        // DunningStopped/DunningRestarted are not here, same reason as Suspended/TrialExpired/DiscountExpired
        // above: no `.Body.Templated` exists for them, so no entry belongs here either.
        [SubscriptionNotificationTemplateKeys.CardMissing] = ["EndsAt"],
        [ReplyDeadlineReminder.TemplateKey] = ["Until"],
        [SubscriptionNotificationTemplateKeys.TrialExtended] = ["Days", "NewTrialEndsAt"],
        [SubscriptionNotificationTemplateKeys.GraceGranted] = ["Days", "GraceUntil"],
        [SubscriptionNotificationTemplateKeys.CancellationScheduled] = ["EffectiveAt"],
        [SubscriptionNotificationTemplateKeys.InvoiceSettlementConfirmed] = ["Reference"],

        // DEC-324 — the number and the day a newer version of a legal document takes effect.
        [LegalNotificationTemplateKeys.VersionAnnounced] = [LegalNotificationTemplateKeys.VersionParameter, LegalNotificationTemplateKeys.EffectiveFromParameter],

        // #4619 — the ONE key here whose parameter is the message rather than a detail of it. The others
        // enrich a body that is still true without them; an export-ready letter with no link hands over
        // nothing, and its delivery is what completes a GDPR obligation. So the static Body below is
        // written to stay honest when this falls back (it promises a link "in this letter", never "below"),
        // and BeginDataExportPackageAssemblyHandler refuses to send at all when it cannot build the URL —
        // the fallback is the last line of defence here, not the design.
        [PrivacyNotificationTemplateKeys.ExportReady] = ["DownloadUrl"],
    };

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<EmailTemplateResolver> _logger;

    public EmailTemplateResolver(IStringLocalizer<SharedResource> localizer, ILogger<EmailTemplateResolver> logger)
    {
        _localizer = localizer;
        _logger = logger;
    }

    public (string Subject, string Body) Resolve(string templateKey, IReadOnlyDictionary<string, string>? parameters = null)
    {
        // An unknown key must not send an empty email. It is a programming error, and a blank message in
        // someone's inbox is a worse way to learn about it than a failed notification with a reason.
        var subject = _localizer[$"Email.{templateKey}.Subject"];
        var body = _localizer[$"Email.{templateKey}.Body"];

        if (subject.ResourceNotFound || body.ResourceNotFound)
            throw new InvalidOperationException("notification.email_template_missing");

        if (!RequiredParameters.TryGetValue(templateKey, out var required))
            return (subject.Value, body.Value);

        var missing = required.Where(key => parameters is null || !parameters.ContainsKey(key)).ToArray();
        if (missing.Length > 0)
        {
            _logger.LogWarning(
                "Email template {TemplateKey} requires parameters [{Required}] but is missing [{Missing}]; " +
                "sending the static text instead.",
                templateKey, string.Join(",", required), string.Join(",", missing));
            return (subject.Value, body.Value);
        }

        // A separate resource key rather than overwriting Body — Body must stay parameter-free forever,
        // because it is exactly what the branch above falls back to.
        var templatedBody = _localizer[$"Email.{templateKey}.Body.Templated"];
        var bodyText = templatedBody.ResourceNotFound ? body.Value : templatedBody.Value;
        IReadOnlyList<string> bodyKeys = required;

        // D52-P8 — «Де» that is NOT required: a letter that can say where (the reminder before a class) has a second templated variant carrying it, used only when the
        // request carries it; without it the plain templated body above is what is sent, so a class whose place did not resolve is still reminded of, as before.
        if (!required.Contains("Where") && parameters!.ContainsKey("Where"))
        {
            var withWhere = _localizer[$"Email.{templateKey}.Body.TemplatedWhere"];
            if (!withWhere.ResourceNotFound)
            {
                bodyText = withWhere.Value;
                bodyKeys = [.. required, "Where"];
            }
        }

        return (Substitute(subject.Value, required, parameters!), Substitute(bodyText, bodyKeys, parameters!));
    }

    private static string Substitute(string text, IReadOnlyList<string> keys, IReadOnlyDictionary<string, string> parameters)
    {
        foreach (var key in keys)
            text = text.Replace("{" + key + "}", parameters[key], StringComparison.Ordinal);

        return text;
    }
}
