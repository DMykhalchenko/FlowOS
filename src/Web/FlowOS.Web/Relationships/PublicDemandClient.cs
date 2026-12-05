// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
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
            // A full class does not close a demand. A class in person that has no space has no city, so it closes none either.
            var classes = (await FreeOfferedClasses.ReadAsync(sp, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
                .Select(c => new DemandClass(c.Slot.Discipline, c.Format, c.City, c.LocalStart.DayOfWeek, PartOfDayBands.Of(TimeOnly.FromDateTime(c.LocalStart))))
                .ToList();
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
}
