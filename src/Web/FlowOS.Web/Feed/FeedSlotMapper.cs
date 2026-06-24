using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Adapts the Scheduling FeedSlotDto projection into UI feed items, batch-resolving studio names.
internal static class FeedSlotMapper
{
    public static async Task<IReadOnlyList<IEventFeedItem>> MapAsync(
        IReadOnlyList<FeedSlotDto> slots, ITenantRepository tenants, CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
            return [];

        var studioNames = new Dictionary<Guid, string>();
        foreach (var tenantId in slots.Select(s => s.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            studioNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        return slots
            .Select(s => (IEventFeedItem)new FeedEventItemDto(
                s.Id,
                s.Title,
                s.StartUtc,
                s.EndUtc,
                studioNames.GetValueOrDefault(s.TenantId, string.Empty),
                s.InstructorDisplayName,
                CapacityTotal: s.CapacityTotal))
            .ToList();
    }
}
