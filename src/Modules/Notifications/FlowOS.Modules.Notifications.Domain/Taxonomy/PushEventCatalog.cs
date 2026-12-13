// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// D52-X25/X26 (#11364) — which matters are pushed, to whom by relation to the event, and in which class of D22-R2. Pure and platform-defined, like
// NotificationTaxonomy: the handlers ask it, they do not each keep a list. A template key that is not here is not pushed.
public static class PushEventCatalog
{
    private sealed record Entry(PushEventType Type, EventRelation[] Receives);

    private static readonly EventRelation[] LeaderAndHost = [EventRelation.Leads, EventRelation.Hosts];
    private static readonly EventRelation[] Everyone = [EventRelation.Attends, EventRelation.Leads, EventRelation.Hosts];
    private static readonly EventRelation[] StudentOnly = [EventRelation.Attends];

    private static readonly Dictionary<string, Entry> Catalog = new(StringComparer.Ordinal)
    {
        // The student's reminder already pushes; the leader gets one at their own threshold. A host without «веду» gets none.
        ["booking.reminder.upcoming"] = new(PushEventType.Reminder, StudentOnly),
        ["booking.reminder.leader"] = new(PushEventType.Reminder, [EventRelation.Leads]),

        ["booking.host_notified"] = new(PushEventType.Booking, LeaderAndHost),
        // A request for a session addressed to a teacher (D52-X63l).
        ["interest.requested"] = new(PushEventType.Booking, [EventRelation.Leads]),
        // Read from the handlers (2026-11-24): the side that did NOT act is told. A host who cancels or removes someone → the participant.
        ["booking.participant_cancelled"] = new(PushEventType.Cancellation, StudentOnly),
        // Someone left a class — the studio side is told the seat is free.
        ["booking.host_cancelled"] = new(PushEventType.Booking, LeaderAndHost),
        ["booking.host_seat_released"] = new(PushEventType.Booking, LeaderAndHost),
        // D50-E9: the person is asked to move and the answer has a deadline, so it is «Термін» however far the class is.
        ["booking.transfer_proposed"] = new(PushEventType.Booking, StudentOnly),

        ["payment.host_received"] = new(PushEventType.Payment, LeaderAndHost),
        ["payment.host_refund_owed"] = new(PushEventType.Payment, LeaderAndHost),
        ["payment.host_over_settled"] = new(PushEventType.Payment, LeaderAndHost),

        ["attendance.host_registered_participant"] = new(PushEventType.Roster, LeaderAndHost),
        // The affected participant, when the studio side changed the roster of a closed class (RosterCorrectionNotificationAdapter).
        ["attendance.participant_added_after_close"] = new(PushEventType.Roster, StudentOnly),
        ["attendance.participant_removed_after_close"] = new(PushEventType.Roster, StudentOnly),

        ["booking.class_new_time"] = new(PushEventType.ClassChanges, Everyone),
        ["booking.class_moved_online"] = new(PushEventType.ClassChanges, Everyone),
        ["booking.class_moved_pending"] = new(PushEventType.ClassChanges, Everyone),
        ["booking.leader_replaced"] = new(PushEventType.ClassChanges, Everyone),
        ["booking.terms_changed"] = new(PushEventType.ClassChanges, Everyone),

        // The «мало записів» rule tells the teacher and the space (MinBookingsCancelledNotificationHandler); the student hears it as booking.participant_cancelled.
        ["class.cancelled_min_bookings"] = new(PushEventType.Cancellation, LeaderAndHost),

        // Six hours before a class below its own minimum (#7677, board ScnWarn): the leader and the space are asked to decide; a push only within 24 h of the class, which it always is.
        ["class.low_attendance"] = new(PushEventType.Cancellation, LeaderAndHost),

        // Only the payment reminder and the one abandoned-checkout reminder push (DEC-339); «оплата пройшла» is «Інфо».
        ["payment.client_payment_reminder"] = new(PushEventType.StudentPayment, StudentOnly),
        ["payment.client_checkout_abandoned"] = new(PushEventType.StudentPayment, StudentOnly),

        // A class that matches a «Шукаю» request (D52-X63r): told to the person who asked, at most once a week (the sweep keeps the notice).
        ["seek.match"] = new(PushEventType.SeekMatch, StudentOnly),

        // A space looks for a teacher of the person's discipline in their city (D52-X63c/X63d, #12156): the row of «Потребує дії» only for now; the key is the switch the person holds it by.
        [PushSettingsCatalog.SpaceSeekKey] = new(PushEventType.SpaceSeek, [EventRelation.Leads]),

        // A hall fitting a teacher's «Шукаю зал» request exists, and a host's offer of one (D52-X63u, #12320): told to the person who asked.
        [PushSettingsCatalog.HallSeekKey] = new(PushEventType.HallSeek, [EventRelation.Leads]),
        [PushSettingsCatalog.HallSeekOfferKey] = new(PushEventType.HallSeek, [EventRelation.Leads]),
    };

    public static IReadOnlyCollection<string> PushedKeys { get; } = Catalog.Keys.ToArray();

    // Never pushed, whatever else says so: D22-R5 (the reflection prompt) and D22-A1 (the alarm and pause banners are in the app).
    public static bool IsPushed(string templateKey) =>
        !ChannelRouting.IsNeverPushed(templateKey) && Catalog.ContainsKey(templateKey);

    public static PushEventType? TypeOf(string templateKey) =>
        IsPushed(templateKey) ? Catalog[templateKey].Type : null;

    public static bool ReceivesPush(string templateKey, EventRelation relation) =>
        IsPushed(templateKey) && Catalog[templateKey].Receives.Contains(relation);

    // D22-R2 for a pushed matter. classStartsAt — the class it is about, when it has one.
    //  - the leader's reminder is «Зараз», at the leader's own countdown threshold; the student's is «Термін» (the push it has today);
    //  - a change or a cancellation is «Термін» when the class is within 24 h, otherwise «Інфо» (the app and the digest);
    //  - a matter the studio side is told of (booking, payment, roster) and the student's payment debt are «Термін»: the person is waiting for it.
    // A key that is not pushed is «Інфо».
    public static UrgencyClass Urgency(string templateKey, EventRelation relation, DateTimeOffset now, DateTimeOffset? classStartsAt)
    {
        if (!ReceivesPush(templateKey, relation))
            return UrgencyClass.Info;

        return Catalog[templateKey].Type switch
        {
            PushEventType.Reminder => relation is EventRelation.Leads ? UrgencyClass.Now : UrgencyClass.Deadline,
            PushEventType.ClassChanges or PushEventType.Cancellation => ChannelRouting.Classify(now, null, classStartsAt),
            _ => UrgencyClass.Deadline,
        };
    }

    // One matter, one notification per person: a person who stands in two relations to the event is told once, in the text of the stronger
    // («веду» over «приймаю» over «записаний»). Only relations that receive this key count; the others are not recipients at all.
    public static IReadOnlyList<PushRecipient> Recipients(string templateKey, IEnumerable<(string RecipientRef, EventRelation Relation)> related) =>
        related
            .Where(r => ReceivesPush(templateKey, r.Relation))
            .GroupBy(r => r.RecipientRef, StringComparer.Ordinal)
            .Select(g => new PushRecipient(g.Key, g.Max(r => r.Relation)))
            .ToList();
}

public sealed record PushRecipient(string RecipientRef, EventRelation Relation);
