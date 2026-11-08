// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Web.Memberships;

// One row of the group «Закінчуються» (board Memberships): the feed item and what ends it — «1 заняття» when the visits do, «до 16 жовт» when the date does.
public sealed record MembershipExpiringRow(MembershipFeedItem Item, string When, bool Urgent)
{
    // D52-M4: the row is in the warning colour at this many visits or fewer, or this many days or fewer; the rest of the group is quiet.
    private const int UrgentDays = 3;

    public static MembershipExpiringRow For(
        MembershipFeedItem item, Func<DateTimeOffset, DateTimeOffset> toStudio, DateOnly today, string oneVisit, IFormatProvider culture)
    {
        var view = item.Membership;
        var lastDay = toStudio(view.ValidUntil);
        var urgent = (!view.IsUnlimited && view.RemainingVisits <= Membership.ExpiringVisitsThreshold)
            || DateOnly.FromDateTime(lastDay.DateTime).DayNumber - today.DayNumber <= UrgentDays;

        if (!view.IsUnlimited && view.RemainingVisits <= Membership.ExpiringVisitsThreshold)
            return new(item, oneVisit, urgent);

        // The abbreviated month carries a full stop in Ukrainian («жовт.»); the board writes «16 жовт».
        var until = lastDay.ToString("d MMM", culture).TrimEnd('.');
        return new(item, string.Create(culture, $"до {until}"), urgent);
    }
}
