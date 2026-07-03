using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

internal sealed class DiscoveryFeedSource
{
    private readonly GetPublicOpenSlotsHandler _handler;
    private readonly ITenantRepository _tenants;

    public DiscoveryFeedSource(GetPublicOpenSlotsHandler handler, ITenantRepository tenants)
    {
        _handler = handler;
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var slots = await _handler
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to), cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0) return [];

        var tenantInfo = new Dictionary<Guid, (string Name, string Slug)>();
        foreach (var tenantId in slots.Select(s => s.TenantId).Distinct())
        {
            var tenant = await _tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                tenantInfo[tenantId] = (tenant.Name, tenant.Slug);
        }

        return slots
            .Select(s =>
            {
                var (name, slug) = tenantInfo.GetValueOrDefault(s.TenantId, (string.Empty, string.Empty));
                return new DiscoverySlotFeedItemDto(
                    s.SlotId,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    name,
                    slug,
                    s.InstructorDisplayName,
                    s.Capacity);
            })
            .ToList();
    }
}

public sealed record DiscoverySlotFeedItemDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string StudioSlug,
    string? InstructorDisplayName,
    int CapacityTotal) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;
    string? IEventFeedItem.Location => null;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
