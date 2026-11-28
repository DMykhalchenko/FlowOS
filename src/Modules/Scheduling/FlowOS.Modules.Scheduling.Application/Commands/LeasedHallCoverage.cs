// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-362 B-5 — may this person put a class into that hall at that time? Asked when a draft is placed and again when a draft that planned a hall is opened (#11695). The lease is read from
// Scheduling's own projection of Leasing's grants, never from Leasing (DEC-098), and must cover the class: live (not ended), for this studio and hall (or every hall), and over the whole of it.
internal static class LeasedHallCoverage
{
    public static async Task EnsureAsync(
        IHallRepository halls,
        ILeasedHostGrantRepository grants,
        PlatformActorId actor,
        PlannedLeasedHall place,
        DateTimeOffset startUtc,
        DateTimeOffset? endUtc,
        CancellationToken cancellationToken)
    {
        // The hall must be the studio's own: a studio id and a hall id that do not belong together are not a place.
        _ = await halls.FindAsync(place.Hall, place.Studio, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        // The moment the lease is asked about is the class's, not now: a rental window lies ahead, and a lease that has not begun yet is still the one that covers a class inside it.
        var live = await grants.ListForActorAsync(place.Studio, actor, startUtc, cancellationToken).ConfigureAwait(false);

        if (!live.Any(g => g.AuthorisesAt(startUtc, place.Hall) && (endUtc is not { } end || end <= g.EffectiveToUtc)))
            throw new InvalidOperationException("schedule.no_lease_for_hall");
    }
}
