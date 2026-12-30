// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record SearchSpacesByDisciplinesQuery(IReadOnlyList<string> DisciplineNames);

public sealed class SearchSpacesByDisciplinesHandler
{
    private readonly IPlaceCharacteristicsRepository _places;
    private readonly ITenantRepository _tenants;

    public SearchSpacesByDisciplinesHandler(IPlaceCharacteristicsRepository places, ITenantRepository tenants)
    {
        _places = places;
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<SpaceSearchResultDto>> HandleAsync(
        SearchSpacesByDisciplinesQuery query,
        CancellationToken cancellationToken)
    {
        var matches = await _places
            .SearchByDisciplinesAsync(query.DisciplineNames, cancellationToken)
            .ConfigureAwait(false);

        var results = new List<SpaceSearchResultDto>(matches.Count);
        foreach (var place in matches)
        {
            var tenant = await _tenants.FindAsync(place.TenantId, cancellationToken).ConfigureAwait(false);
            if (tenant is null) continue;

            results.Add(new SpaceSearchResultDto(
                tenant.Id.Value,
                tenant.Name,
                tenant.Slug,
                place.DisciplinesWelcomed,
                tenant.LogoRef));
        }

        // #11449 — by the space's name, the id last: the places come back in no order, and the page only moves the recommended space first.
        return [.. results
            .OrderBy(r => r.TenantName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.TenantId)];
    }
}
