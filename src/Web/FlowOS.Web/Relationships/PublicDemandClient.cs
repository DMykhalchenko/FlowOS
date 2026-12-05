// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.ClassCatalogue;
using Microsoft.Extensions.Caching.Memory;

namespace FlowOS.Web.Relationships;

internal interface IPublicDemandClient
{
    /// <summary>The groups the public «Попит» shows now: three people and more, nobody near holding such a class.</summary>
    Task<IReadOnlyList<PublicDemandGroup>> GetAsync(CancellationToken cancellationToken);

    /// <summary>The city of the person's own latest request that named one, or null.</summary>
    Task<string?> FindCityOfAsync(PlatformActorId person, CancellationToken cancellationToken);
}

internal sealed class PublicDemandClient(IServiceScopeFactory scopeFactory, TimeProvider clock, IMemoryCache cache) : IPublicDemandClient
{
    private const string CacheKey = "public-demand-groups";
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    public async Task<IReadOnlyList<PublicDemandGroup>> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<PublicDemandGroup>? cached) && cached is not null)
            return cached;

        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        IReadOnlyList<PublicDemandGroup> groups = await sp.GetRequiredService<GetPublicDemandHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
        if (groups.Count > 0)
        {
            var classes = await FreeClassesAsync(sp, cancellationToken).ConfigureAwait(false);
            groups = [.. groups.Where(g => !PublicDemandRules.IsServed(g, classes))];
        }

        cache.Set(CacheKey, groups, CacheFor);
        return groups;
    }

    public async Task<string?> FindCityOfAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IPublicDemandReader>()
            .GetLatestCityOfAsync(person.Value, cancellationToken).ConfigureAwait(false);
    }

    // A full class does not close a demand. A class in person that has no space has no city, so it closes none either.
    private async Task<IReadOnlyList<DemandClass>> FreeClassesAsync(IServiceProvider sp, CancellationToken cancellationToken)
    {
        var from = clock.GetUtcNow();
        var slots = await sp.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(from, from.AddDays(ClassCatalogueThresholds.WindowDays), HideLevel: HidingLevels.Catalogue), cancellationToken)
            .ConfigureAwait(false);
        var confirmed = await sp.GetRequiredService<IBookingRepository>()
            .CountConfirmedForSlotsAsync([.. slots.Select(s => new SlotId(s.SlotId))], cancellationToken).ConfigureAwait(false);

        var cities = sp.GetRequiredService<ICityReference>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new Dictionary<Guid, Tenant?>();
        var classes = new List<DemandClass>();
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
            var local = TimeZoneInfo.ConvertTime(slot.StartUtc, zone).DateTime;
            classes.Add(new DemandClass(slot.Discipline, format, city, local.DayOfWeek, PartOfDayBands.Of(TimeOnly.FromDateTime(local))));
        }

        return classes;
    }
}
