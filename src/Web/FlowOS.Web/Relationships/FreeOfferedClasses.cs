// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.ClassCatalogue;

namespace FlowOS.Web.Relationships;

/// <summary>A published class with a free place. <see cref="City"/> is null online; <see cref="LocalStart"/> is in the space's local time.</summary>
internal sealed record FreeOfferedClass(PublicSlotDto Slot, SessionFormat Format, string? City, DateTime LocalStart);

/// <summary>The classes of the next fortnight somebody can still book — one reading for the public «Попит» and the match notice (#12147).</summary>
internal static class FreeOfferedClasses
{
    // A class in person that has no space has no city, so it is not in the list.
    public static async Task<IReadOnlyList<FreeOfferedClass>> ReadAsync(IServiceProvider sp, DateTimeOffset from, CancellationToken cancellationToken)
    {
        var slots = await sp.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(from, from.AddDays(ClassCatalogueThresholds.WindowDays), HideLevel: HidingLevels.Catalogue), cancellationToken)
            .ConfigureAwait(false);
        var confirmed = await sp.GetRequiredService<IBookingRepository>()
            .CountConfirmedForSlotsAsync([.. slots.Select(s => new SlotId(s.SlotId))], cancellationToken).ConfigureAwait(false);

        var cities = sp.GetRequiredService<ICityReference>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new Dictionary<Guid, Tenant?>();
        var classes = new List<FreeOfferedClass>();
        foreach (var slot in slots)
        {
            if (slot.Capacity > 0 && confirmed.GetValueOrDefault(new SlotId(slot.SlotId)) >= slot.Capacity)
                continue;

            Tenant? space = null;
            if (slot.TenantId is { } tenantId && !spaces.TryGetValue(tenantId, out space))
                spaces[tenantId] = space = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);

            var format = PublicDemandRules.FormatOf(slot.Format, slot.EventType);
            var city = format != SessionFormat.Online && cities.TryResolveLocality(space?.AddressLocality, out var resolved) ? resolved.Slug : null;
            if (format != SessionFormat.Online && city is null)
                continue;

            var zone = TimeZoneInfo.TryFindSystemTimeZoneById(space?.TimeZoneId ?? Tenant.DefaultTimeZoneId, out var found) ? found : TimeZoneInfo.Utc;
            classes.Add(new FreeOfferedClass(slot, format, city, TimeZoneInfo.ConvertTime(slot.StartUtc, zone).DateTime));
        }

        return classes;
    }
}
