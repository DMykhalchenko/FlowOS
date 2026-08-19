// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Adapts the Scheduling FeedSlotDto projection into UI feed items, batch-resolving studio names and
// the place a class happens in (#2530).
internal static class FeedSlotMapper
{
    public static async Task<IReadOnlyList<IEventFeedItem>> MapAsync(
        IReadOnlyList<FeedSlotDto> slots,
        ITenantRepository tenants,
        IHallRepository halls,
        CancellationToken cancellationToken,
        // #3110 — present-count per slot for a PAST class the viewer RUNS. Supplied only by the commitment
        // sources ("classes I ran"); default empty leaves RunAttendedCount null → plain «Відбулося», so the
        // forward-schedule callers (HostFeedSource/TeacherFeedSource) are unchanged.
        IReadOnlyDictionary<Guid, int>? attendedBySlot = null)
    {
        if (slots.Count == 0)
            return [];

        var studios = new Dictionary<Guid, (string Name, string? City)>();
        foreach (var tenantId in slots.Select(s => s.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            studios[tenantId] = (tenant?.Name ?? string.Empty, tenant?.AddressLocality);
        }

        var hallNames = await ResolveHallNamesAsync(slots, halls, cancellationToken).ConfigureAwait(false);

        return slots
            .Select(s =>
            {
                var (studioName, city) = studios.GetValueOrDefault(s.TenantId, (string.Empty, null));
                int? attended = attendedBySlot is not null && attendedBySlot.TryGetValue(s.Id, out var count)
                    ? count
                    : null;
                return (IEventFeedItem)new FeedEventItemDto(
                    s.Id,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    studioName,
                    s.InstructorDisplayName,
                    CapacityTotal: s.CapacityTotal,
                    Location: Place(s.HallId, hallNames, city),
                    AttendedCount: attended);
            })
            .ToList();
    }

    // #3110 — the present-count for each PAST slot the viewer RUNS, keyed by slot id, for the two
    // commitment sources to hand to MapAsync. Only past slots are resolved (a future class has no
    // attendance), grouped by tenant because a teacher's classes span studios. A slot with no sealed
    // occurrence contributes nothing, so its row keeps «Відбулося».
    public static async Task<IReadOnlyDictionary<Guid, int>> ResolveAttendedCountsAsync(
        IReadOnlyList<FeedSlotDto> slots,
        ISlotAttendanceProjectionClient attendance,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, int>();
        foreach (var byTenant in slots.Where(s => s.EndUtc <= now).GroupBy(s => s.TenantId))
        {
            var slotIds = byTenant.Select(s => s.Id).Distinct().ToList();
            var outcomes = await attendance.ForSlotsAsync(byTenant.Key, slotIds, cancellationToken).ConfigureAwait(false);
            foreach (var (slotId, outcome) in outcomes)
            {
                if (outcome.PresentCount is { } count)
                    result[slotId] = count;
            }
        }
        return result;
    }

    // The hall when the class has one, the studio's city otherwise. Which of the two is useful depends on
    // who is reading: in your own studio's feed the hall is what you need (you know the studio); in a feed
    // of studios you have never visited, the city is what tells you whether you can get there. The hall is
    // the more specific of the two, so it wins when both are known.
    internal static string? Place(Guid? hallId, IReadOnlyDictionary<Guid, string> hallNames, string? city)
    {
        if (hallId is { } id && hallNames.TryGetValue(id, out var hall) && !string.IsNullOrWhiteSpace(hall))
            return hall;

        return string.IsNullOrWhiteSpace(city) ? null : city;
    }

    private static async Task<IReadOnlyDictionary<Guid, string>> ResolveHallNamesAsync(
        IReadOnlyList<FeedSlotDto> slots, IHallRepository halls, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();

        // Halls are tenant-scoped, so they resolve per tenant rather than by a flat id lookup — one read
        // per studio in the window, not one per slot.
        foreach (var tenantId in slots.Where(s => s.HallId.HasValue).Select(s => s.TenantId).Distinct())
        {
            var tenantHalls = await halls
                .GetByTenantAsync(new TenantId(tenantId), cancellationToken)
                .ConfigureAwait(false);

            foreach (var hall in tenantHalls)
                names[hall.Id.Value] = hall.Name;
        }

        return names;
    }
}
