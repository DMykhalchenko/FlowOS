using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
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
        CancellationToken cancellationToken)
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
                return (IEventFeedItem)new FeedEventItemDto(
                    s.Id,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    studioName,
                    s.InstructorDisplayName,
                    CapacityTotal: s.CapacityTotal,
                    Location: Place(s.HallId, hallNames, city));
            })
            .ToList();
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
