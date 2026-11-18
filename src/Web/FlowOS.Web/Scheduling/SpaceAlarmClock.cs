// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// The one answer to «since when has this space been in an alarm» — the moment its alarm began, read from the platform's alarm state, never derived from another timestamp. The sweeper that
/// holds the classes and opens «Відбій не надійшов» asks it, and so does the row that says «тривога з HH:MM» (#10636), so the two cannot disagree.
/// </summary>
public static class SpaceAlarmClock
{
    /// <summary>
    /// The start of the space's alarm, or null when it is not in one. A space is in an alarm when its region reads red on the map — unless it chose «Лише вручну» (<paramref name="mapIsNotItsOwn"/>) —
    /// or when its owner or an administrator announced one by hand and has not ended it. The earlier of the two starts counts. An alarm the host ended no longer holds the space; a region that turned
    /// red after it is a new alarm.
    /// </summary>
    public static DateTimeOffset? SinceOf(TenantId space, string? addressLocality, bool mapIsNotItsOwn, ActiveAlarmState state, ICityReference cities, DateTimeOffset now)
    {
        DateTimeOffset? since = null;
        if (!mapIsNotItsOwn
            && cities.TryResolveLocality(addressLocality, out var city)
            && AlarmRegions.OfCity(city.Slug) is { } region
            && region.Uids.Where(state.RedRegions.Contains).ToList() is { Count: > 0 } red)
        {
            var redSince = red.Select(uid => state.RedSinceOrEmpty.TryGetValue(uid, out var at) ? at : now).ToList();
            if (!state.HostEndedOrEmpty.TryGetValue(space.Value, out var endedAt) || redSince.Max() > endedAt)
                since = redSince.Min();
        }

        if (state.ManualRedSpaces.Contains(space.Value))
        {
            var manualAt = state.ManualSinceOrEmpty.TryGetValue(space.Value, out var at) ? at : now;
            since = since is { } byMap && byMap < manualAt ? byMap : manualAt;
        }

        return since;
    }
}
