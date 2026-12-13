// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// What the one-line class row says about a class, decided in one place and apart from any markup (#7315, D13-R1…R7, components/FlowFeedItem/spec.md →
// *The class row*). The component only draws the answer and localizes it; the order of the states, the two-mark ceiling and the muting rule are here, so a test
// can state them as facts.
public enum ClassRowStateKind
{
    None,
    Draft,
    Cancelled,
    Now,
    Paused,
    Booked,
    Queued,
    Capacity,
    Full,
    Attended,
    Missed,
    AttendedCount,
    Ended,
    // #7347 — a class moved after an alarm, waiting for its host to choose the new time (DEC-385).
    MovedPending,
    // #7362 (D16-A2) — a running class held by an air alarm; its own state, not a pause.
    Alarm,
}

public enum ClassRowMark
{
    PaidMoney,
    PendingMoney,
    Membership,
    Queue,
}

public enum ClassRowAlertKind
{
    None,
    Paused,
    Moved,
    MarkAttendance,
    Unpaid,
    RefundOwed,
    Alarm,
}

public sealed record ClassRowFacts(
    ClassRowStateKind State,
    int StateFirst,
    int StateSecond,
    IReadOnlyList<ClassRowMark> Marks,
    ClassRowAlertKind Alert,
    DateTimeOffset? AlertAt,
    DateTimeOffset TimeShown,
    bool TimeStruck,
    bool TitleStruck,
    bool Muted);

public static class ClassRowPolicy
{
    // D13-R4: at most two marks beside the state. The tie-break when more apply is `+N`, `₴`, `А` (DEC-370 item 2); `+N` is the queue, which only the host
    // and teacher cells read (#8141), so for any other viewer the order is money, then membership.
    private const int MaxMarks = 2;

    // «Марія Бондар» → «Марія Б.» (D13-R1). One word is kept whole; with more than two the last word gives the initial.
    public static string TeacherShort(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return string.Empty;

        // Any whitespace separates words (a non-breaking space too); the initial is the first LETTER of the last word, so «Anna (Ann) Lee» is «Anna L.» and a trailing
        // «.» or an emoji never becomes the initial.
        var words = fullName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 1)
            return words[0];

        var initial = words[^1].FirstOrDefault(char.IsLetter);
        return initial == default ? words[0] : $"{words[0]} {char.ToUpperInvariant(initial)}.";
    }

    // `hasExternalAlert` — the host that read the open ActionItems has a line for this class; `externalKind` says which one (the text is the host's, the row computes none).
    public static ClassRowFacts For(IEventFeedItem item, DateTimeOffset now, bool hasExternalAlert, ClassRowAlertKind externalKind = ClassRowAlertKind.MarkAttendance)
    {
        var ended = item.EndUtc <= now;

        var (state, first, second) = StateOf(item, now, ended);

        var alert = ClassRowAlertKind.None;
        DateTimeOffset? alertAt = null;
        if (state == ClassRowStateKind.Alarm)
            alert = ClassRowAlertKind.Alarm;
        else         // The «продовжимо о …» line is a promise about a future time; once that time has passed the class is still paused (the host has not resumed it), and
                     // the state says so, but the line would read a time in the past.
            if (state == ClassRowStateKind.Paused && item.ResumeAtUtc is { } resume && resume > now)
            {
                alert = ClassRowAlertKind.Paused;
                alertAt = resume;
            }
            // A move is news until the class begins; after that the row speaks of the class, not of where it went.
            else if (item.StartUtc > now && !item.IsCancelled && item.OriginalStartUtc is { } original && original != item.StartUtc)
            {
                alert = ClassRowAlertKind.Moved;
                alertAt = item.StartUtc;
            }
            else if (hasExternalAlert)
            {
                alert = externalKind;
            }

        var moved = alert == ClassRowAlertKind.Moved;
        var cancelled = state == ClassRowStateKind.Cancelled;

        return new ClassRowFacts(
            state,
            first,
            second,
            MarksOf(item, ended, unpaidAlert: alert == ClassRowAlertKind.Unpaid),
            alert,
            alertAt,
            moved ? item.OriginalStartUtc!.Value : item.StartUtc,
            TimeStruck: moved || cancelled,
            TitleStruck: cancelled,
            // D13-R5: a past or cancelled row is muted unless an alert asks someone to act.
            Muted: (ended || cancelled) && alert == ClassRowAlertKind.None && state != ClassRowStateKind.MovedPending);
    }

    // The one state, by priority (D13-R3): a cancelled or draft class says so; an ended one speaks of the viewer's own part or the host's count; otherwise
    // paused / now, then the viewer's own booking, then capacity.
    private static (ClassRowStateKind State, int First, int Second) StateOf(IEventFeedItem item, DateTimeOffset now, bool ended)
    {
        if (item.IsCancelled)
            return (ClassRowStateKind.Cancelled, 0, 0);
        if (item.IsDraft)
            return (ClassRowStateKind.Draft, 0, 0);

        // The time it had is behind it, yet it did not end: it is waiting for a new one (board ActualMovedPending, DEC-385).
        if (item.IsMovedPending)
            return (ClassRowStateKind.MovedPending, 0, 0);

        // A slot left in Alarm after the class was over says nothing about now (the alarm banner reads it the same way).
        if (item.IsInAlarm && !ended)
            return (ClassRowStateKind.Alarm, 0, 0);

        if (ended)
        {
            if (item.BookingId.HasValue || item.ViewerPastMark != ViewerAttendanceMark.Unknown)
            {
                return item.ViewerPastMark switch
                {
                    ViewerAttendanceMark.Attended => (ClassRowStateKind.Attended, 0, 0),
                    ViewerAttendanceMark.Missed => (ClassRowStateKind.Missed, 0, 0),
                    _ => (ClassRowStateKind.Ended, 0, 0),
                };
            }

            return item.RunAttendedCount is { } attended
                ? (ClassRowStateKind.AttendedCount, attended, 0)
                : (ClassRowStateKind.Ended, 0, 0);
        }

        if (item.ResumeAtUtc.HasValue)
            return (ClassRowStateKind.Paused, 0, 0);
        if (item.StartUtc <= now)
            return (ClassRowStateKind.Now, 0, 0);
        if (item.BookingId.HasValue)
            return (ClassRowStateKind.Booked, 0, 0);
        if (item.ViewerQueuePlace is > 0 and var place)
            return (ClassRowStateKind.Queued, place, 0);
        if (item.IsIndividual || item.CapacityTotal <= 0 || item.CapacityBooked is not { } booked)
            return (ClassRowStateKind.None, 0, 0);

        return booked >= item.CapacityTotal
            ? (ClassRowStateKind.Full, booked, item.CapacityTotal)
            : (ClassRowStateKind.Capacity, booked, item.CapacityTotal);
    }

    // #5765: once a class has ended an unpaid mark gives way (the past state speaks); a refunded booking has no mark on the board.
    private static IReadOnlyList<ClassRowMark> MarksOf(IEventFeedItem item, bool ended, bool unpaidAlert)
    {
        var marks = new List<ClassRowMark>();
        // A queue is a promise about a class still to come: once it has ended, or was cancelled or never published, a leftover entry is not news.
        if (item.QueueCount is > 0 && !ended && !item.IsCancelled && !item.IsDraft)
            marks.Add(ClassRowMark.Queue);
        switch (item.PaymentMark)
        {
            case BookingPaymentMark.Paid:
                marks.Add(ClassRowMark.PaidMoney);
                break;
            // #12800 (board ActualStudentOnSite): money handed over at the place is nothing pending to chase, so the row draws no dashed ₴ for it — only its quiet note.
            case BookingPaymentMark.AwaitingPayment when !ended && !item.PayOnSiteOnly:
                marks.Add(ClassRowMark.PendingMoney);
                break;
            case BookingPaymentMark.Membership:
                marks.Add(ClassRowMark.Membership);
                break;
        }

        // The host's «N не оплатили» line carries the dashed ₴ of the board; a student's own pending mark is already there from the item.
        if (unpaidAlert && !marks.Contains(ClassRowMark.PendingMoney))
            marks.Insert(marks.Contains(ClassRowMark.Queue) ? 1 : 0, ClassRowMark.PendingMoney);

        return [.. marks.Take(MaxMarks)];
    }
}
