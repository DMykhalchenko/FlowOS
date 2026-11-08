// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Web.Memberships;

// One row of the group «Закінчуються» (board Memberships): the feed item and what ends it — «1 заняття» when the visits do, «до 16 жовт» when the date does.
public sealed record MembershipExpiringRow(MembershipFeedItem Item, string When)
{
    public static MembershipExpiringRow For(MembershipFeedItem item, Func<DateTimeOffset, DateTimeOffset> toStudio, string oneVisit, IFormatProvider culture)
    {
        var view = item.Membership;
        if (!view.IsUnlimited && view.RemainingVisits <= Membership.ExpiringVisitsThreshold)
            return new(item, oneVisit);

        // The abbreviated month carries a full stop in Ukrainian («жовт.»); the board writes «16 жовт».
        var until = toStudio(view.ValidUntil).ToString("d MMM", culture).TrimEnd('.');
        return new(item, string.Create(culture, $"до {until}"));
    }
}
