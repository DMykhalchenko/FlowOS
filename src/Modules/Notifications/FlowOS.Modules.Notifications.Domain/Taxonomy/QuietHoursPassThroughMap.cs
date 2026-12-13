// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// Which pass-through kind a template key belongs to (DEC-267). A key in no kind can never pass the quiet hours.
// The map only ever widens delivery TIMING: it is read after the category, so Mandatory and the opt-out right
// are untouched (D24-K6).
public static class QuietHoursPassThroughMap
{
    private static readonly Dictionary<string, QuietHoursPassThrough> Kinds = new(StringComparer.Ordinal)
    {
        ["booking.reminder.upcoming"] = QuietHoursPassThrough.ClassStart,
        ["booking.reminder.leader"] = QuietHoursPassThrough.ClassStart,

        ["booking.leader_replaced"] = QuietHoursPassThrough.ClassChange,
        ["booking.class_moved_pending"] = QuietHoursPassThrough.ClassChange,
        ["booking.class_new_time"] = QuietHoursPassThrough.ClassChange,
        ["booking.class_moved_online"] = QuietHoursPassThrough.ClassChange,
        ["booking.terms_changed"] = QuietHoursPassThrough.ClassChange,
        ["booking.participant_cancelled"] = QuietHoursPassThrough.ClassChange,
        ["booking.host_cancelled"] = QuietHoursPassThrough.ClassChange,
        ["class.cancelled_min_bookings"] = QuietHoursPassThrough.ClassChange,
        ["class.low_attendance"] = QuietHoursPassThrough.ClassChange,

        ["collaboration.invited"] = QuietHoursPassThrough.DeadlineReply,
        ["lease.proposed"] = QuietHoursPassThrough.DeadlineReply,
        ["interest.requested"] = QuietHoursPassThrough.DeadlineReply,

        ["conversations.message_received"] = QuietHoursPassThrough.Message,
        ["conversations.team_mention"] = QuietHoursPassThrough.Message,
    };

    public static QuietHoursPassThrough KindOf(string templateKey) =>
        Kinds.GetValueOrDefault(templateKey, QuietHoursPassThrough.None);

    public static IReadOnlyCollection<string> Keys => Kinds.Keys;
}
