// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #10483 / DEC-267 — when the reminder of a reply-by deadline is due: a lead before the deadline, or a lead before the quiet hours that hold it.
public sealed class ReplyDeadlineReminderTests
{
    private static readonly QuietHoursWindow Night = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2027, 1, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void WithoutAWindow_TheReminderIsDueALeadBeforeTheDeadline_AndNotBefore()
    {
        var deadline = At(11, 15);

        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 12, 59), deadline, window: null));
        Assert.True(ReplyDeadlineReminder.IsDue(At(11, 13), deadline, window: null));
        Assert.True(ReplyDeadlineReminder.IsDue(At(11, 14, 59), deadline, window: null));
    }

    [Fact]
    public void ADeadlinePastIsNeverReminded()
    {
        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 15), At(11, 15), window: null));
        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 16), At(11, 15), Night));
    }

    [Fact]
    public void ADeadlineInsideTheQuietHours_IsRemindedALeadBeforeTheWindowStarts()
    {
        // The deadline is 03:00 on the 12th, inside 22:00–07:00; the window began at 22:00 on the 11th, so the reminder is due from 20:00.
        var deadline = At(12, 3);

        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 19, 59), deadline, Night));
        Assert.True(ReplyDeadlineReminder.IsDue(At(11, 20), deadline, Night));
        Assert.True(ReplyDeadlineReminder.IsDue(At(11, 21, 59), deadline, Night));
    }

    [Fact]
    public void ADeadlineInsideTheMorningTailOfTheWindow_IsRemindedBeforeThePreviousEveningsStart()
    {
        var deadline = At(12, 6, 30);

        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 19), deadline, Night));
        Assert.True(ReplyDeadlineReminder.IsDue(At(11, 20), deadline, Night));
    }

    [Fact]
    public void ADeadlineOutsideTheWindow_KeepsTheOrdinaryLead()
    {
        var deadline = At(11, 15);

        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 12), deadline, Night));
        Assert.True(ReplyDeadlineReminder.IsDue(At(11, 13), deadline, Night));
    }

    [Fact]
    public void AnAskThatArrivesInsideTheWindowWhichHoldsPastItsDeadline_CannotBeRemindedInTime()
    {
        // Seen at 23:00 with the deadline at 03:00: anything requested now waits for 07:00, after the answer was due.
        Assert.False(ReplyDeadlineReminder.IsDue(At(11, 23), At(12, 3), Night));
    }

    [Fact]
    public void AnAskWhoseDeadlineLiesBeyondTheEndOfTheCurrentWindow_IsStillReminded()
    {
        // Seen at 06:00 inside the window that ends at 07:00; deadline 08:00 is outside it and one lead away from now: held to 07:00, still before the deadline.
        Assert.True(ReplyDeadlineReminder.IsDue(At(12, 6), At(12, 8), Night));
    }

    [Fact]
    public void AnAbsentWindow_AndADisabledOne_BehaveAlike()
    {
        Assert.True(ReplyDeadlineReminder.IsDue(At(12, 2), At(12, 3), window: null));
    }

    [Fact]
    public void TheHorizonCoversTheEarliestReminderADeadlineInAnyWindowCanHave()
    {
        // The window with the latest start before a deadline inside it: a day less a minute before it.
        var allDay = QuietHoursWindow.Create(new TimeOnly(0, 1), new TimeOnly(0, 0), "UTC");
        var deadline = At(12, 0).AddMinutes(-1);
        var earliestDue = allDay.StartsAtUtc(deadline) - ReplyDeadlineReminder.Lead;

        Assert.True(deadline - earliestDue <= ReplyDeadlineReminder.Horizon);
    }
}
