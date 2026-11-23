// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294, slice 3 — D50 W33-07 as ONE constant table in code: relation → what of an upcoming class that relation may see and do.
// Nothing is computed per row and nothing is stored: the relations come from PersonOccurrenceReader, the facts from the class.
//
// A person can have several relations to one class. The view is the UNION of the views of the relations the «Роль» filter lets through
// («Усі» lets all of them but «Стежу»; «Відвідую» only attending), and then four limits that NO other relation lifts:
//   · the note of a student — only the leader;
//   · the names — only the leader and the space, and of a confidential class only the leader;
//   · the number of a student — only if that student allowed it (a field of its own);
//   · a follow gives the public view and nothing beyond it.
// So an owner who also booked a class in their own space sees the space's view under «Усі», with their own booking on top and no note;
// the same class under «Відвідую» is the student's view.
public static class EventAccess
{
    private const EventField Public = EventField.WhenWhereWho | EventField.Price | EventField.Availability;

    private static EventView LeaderView => new(true,
        Public | EventField.BookedCount | EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.StudentNote
        | EventField.PhoneIfConsented | EventField.Queue,
        EventAction.MessageAll | EventAction.Edit | EventAction.CancelClass | EventAction.ReportLeaderCannotCome);

    private static EventView SpaceView => new(true,
        Public | EventField.BookedCount | EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.PaymentSum
        | EventField.PhoneIfConsented | EventField.BookedFrom | EventField.Queue,
        EventAction.MessageAll | EventAction.Edit | EventAction.ReplaceLeader | EventAction.CancelClass);

    // The owner of a hall rented to someone: time, place, the renter's class and a number of people — and the right to end the rental.
    private static EventView RentedHallView => new(true, EventField.WhenWhereWho | EventField.BookedCount, EventAction.CancelRental);

    private static EventView StudentView => new(true,
        EventField.WhenWhereWho | EventField.Price | EventField.BookedCount | EventField.OwnBooking,
        EventAction.CancelOwnBooking | EventAction.MessageLeader);

    private static EventView QueueView => new(true, EventField.WhenWhereWho | EventField.OwnQueuePlace, EventAction.LeaveQueue);

    private static EventView FollowerView => new(true, Public, EventAction.Book | EventAction.Unfollow);

    public static EventView For(PersonOccurrence occurrence, EventFacts facts, PersonOccurrenceRoles filter = PersonOccurrenceRoles.None)
    {
        var chosen = filter == PersonOccurrenceRoles.None ? PersonOccurrenceReader.EveryRole : filter;
        var roles = occurrence.Roles & chosen;
        if (roles == PersonOccurrenceRoles.None)
            return EventView.Hidden;

        var view = EventView.Hidden;
        if (roles.HasFlag(PersonOccurrenceRoles.Teaching))
            view = Union(view, LeaderView);
        if (roles.HasFlag(PersonOccurrenceRoles.OwnSpace))
            view = Union(view, facts.RentedOutToOther ? RentedHallView : SpaceView);
        if (roles.HasFlag(PersonOccurrenceRoles.Attending))
            view = Union(view, occurrence.Personal.HasFlag(OccurrenceRelationFlags.Booked) ? StudentView : QueueView);
        if (roles == PersonOccurrenceRoles.Following)
        {
            // A follow alone: the public view, unless the class is not for followers or this follower is blocked — then there is no class for them.
            if (facts.NotForFollowers || facts.FollowerBlocked)
                return EventView.Hidden;

            view = FollowerView;
        }

        return Limit(view, roles, facts);
    }

    private static EventView Union(EventView a, EventView b) => new(true, a.Fields | b.Fields, a.Actions | b.Actions);

    // The limits no other relation lifts.
    private static EventView Limit(EventView view, PersonOccurrenceRoles roles, EventFacts facts)
    {
        var fields = view.Fields;

        if (!roles.HasFlag(PersonOccurrenceRoles.Teaching))
            fields &= ~EventField.StudentNote;

        // Names: the leader and the space — and of a confidential class the leader only.
        var mayNameStudents = roles.HasFlag(PersonOccurrenceRoles.Teaching)
            || (roles.HasFlag(PersonOccurrenceRoles.OwnSpace) && !facts.RentedOutToOther && !facts.Confidential);
        if (!mayNameStudents)
            fields &= ~(EventField.Names | EventField.FirstTimers | EventField.PaymentOfEach | EventField.PhoneIfConsented);

        // A confidential class shows the public no counter at all, not even «Є місця».
        if (facts.Confidential && roles == PersonOccurrenceRoles.Following)
            fields &= ~EventField.Availability;

        // #7673 (D52-X10, R3): of a confidential class the space gets names none and no queue, no money of each person and no source; a count it has only from three (the roster client's rule, a value and not a field),
        // and a student gets none at all — the count of «who else is in» is the first thing that names a small group. The student keeps their own booking and their own place in the queue.
        if (facts.Confidential && !roles.HasFlag(PersonOccurrenceRoles.Teaching))
        {
            fields &= ~(EventField.Queue | EventField.PaymentSum | EventField.BookedFrom);
            if (!roles.HasFlag(PersonOccurrenceRoles.OwnSpace))
                fields &= ~EventField.BookedCount;
        }

        // A student sees how many are booked, never who: Names was never in their view; a count of a confidential class stays for the space.
        return view with { Fields = fields };
    }
}
