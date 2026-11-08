// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// The one word a class row (and a week block of the calendar, #8201 C4) says about a class — «1/12», «Повно», «записано», «пауза», «6 присутні» — from the facts the policy
// already derived. It lived inside FlowClassRow; the calendar's week grid says the same words, so it is one function and not a second copy of the switch.
internal static class ClassRowStateText
{
    public static string For(ClassRowFacts facts, IStringLocalizer<FlowOS.Web.Localization.PublicResource> localizer) => facts.State switch
    {
        ClassRowStateKind.Draft => localizer["ClassRow.StateDraft"],
        ClassRowStateKind.Cancelled => localizer["ClassRow.StateCancelled"],
        ClassRowStateKind.Now => localizer["ClassRow.StateNow"],
        ClassRowStateKind.Paused => localizer["ClassRow.StatePaused"],
        ClassRowStateKind.Booked => localizer["ClassRow.StateBooked"],
        ClassRowStateKind.Queued => string.Format(localizer["ClassRow.StateQueued"].Value, facts.StateFirst),
        ClassRowStateKind.Capacity => $"{facts.StateFirst}/{facts.StateSecond}",
        ClassRowStateKind.Full => localizer["ClassRow.StateFull"],
        ClassRowStateKind.Attended => localizer["ClassRow.StateAttended"],
        ClassRowStateKind.Missed => localizer["ClassRow.StateMissed"],
        ClassRowStateKind.AttendedCount => string.Format(localizer["ClassRow.StateAttendedCount"].Value, facts.StateFirst),
        ClassRowStateKind.Ended => localizer["ClassRow.StateEnded"],
        ClassRowStateKind.Alarm => localizer["ClassRow.StateAlarm"],
        ClassRowStateKind.MovedPending => localizer["ClassRow.StateMovedPending"],
        _ => string.Empty,
    };
}
