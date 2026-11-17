// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

/// <summary>
/// D19-M3 / DEC-241 (#10467): a plan that does not cover the class is muted with ONE phrase that names an area — «не діє на майстер-класи й події». A class belongs to several areas
/// (an online group class is Group and Online), so the phrase names the first by the owner's order, the narrowest first: Individual, EventsAndWorkshops, Online, Group.
/// </summary>
public static class PlanScopePhrase
{
    /// <summary>The single area the muted line names, or <see cref="PlanScope.None"/> when the class has none that booking applies.</summary>
    public static PlanScope PrimaryArea(PlanScope classAreas)
    {
        var applied = classAreas & PlanScopes.Applied;
        foreach (var area in new[] { PlanScope.Individual, PlanScope.EventsAndWorkshops, PlanScope.Online, PlanScope.Group })
        {
            if (applied.HasFlag(area))
                return area;
        }

        return PlanScope.None;
    }

    /// <summary>The resource key of the phrase for <paramref name="area"/>; the generic key when there is no area to name.</summary>
    public static string ResourceKey(PlanScope area) => area switch
    {
        PlanScope.Individual => "Booking.Way.MembershipNotCovering.Individual",
        PlanScope.EventsAndWorkshops => "Booking.Way.MembershipNotCovering.Events",
        PlanScope.Online => "Booking.Way.MembershipNotCovering.Online",
        PlanScope.Group => "Booking.Way.MembershipNotCovering.Group",
        _ => "Booking.Way.MembershipNotCovering",
    };
}
