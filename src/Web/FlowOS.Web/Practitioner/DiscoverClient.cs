// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

public interface IDiscoverClient
{
    Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
        IReadOnlyList<string>? elements,
        IReadOnlyList<string>? disciplines,
        string? locality,
        string? nameContains,
        int pageSize,
        CancellationToken ct);

    Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
        IReadOnlyList<string>? disciplineNames,
        CancellationToken ct);

    // #8389 — the total the catalogue switcher's «Викладачі» cell shows: every listed practitioner the page's own
    // city filter lets through, not the window the cards have loaded so far.
    Task<int> CountPractitionersAsync(string? locality, CancellationToken ct);
}

// Each operation resolves its handlers from a fresh DI child scope instead of constructor-injecting
// them, so an overlapping read from FindSpacePage's own gate check never shares (and races on) the
// one circuit-scoped DbContext — the hazard behind #2453. See ADR-0014, StudioSettingsClient.
// IDisciplineTaxonomyReader stays constructor-injected: it is registered AddSingleton (in-memory
// taxonomy, no DbContext), so it carries none of the hazard the scoped handlers do.
public sealed class DiscoverClient : IDiscoverClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public DiscoverClient(IServiceScopeFactory scopeFactory, IDisciplineTaxonomyReader taxonomy)
    {
        _scopeFactory = scopeFactory;
        _taxonomy = taxonomy;
    }

    public async Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
        IReadOnlyList<string>? elements,
        IReadOnlyList<string>? disciplines,
        string? locality,
        string? nameContains,
        int pageSize,
        CancellationToken ct)
    {
        // Derive discipline names for selected elements, then union with any explicit discipline filter.
        var derived = elements is { Count: > 0 }
            ? _taxonomy.GetAll()
                .Where(e => elements.Contains(e.Element, StringComparer.OrdinalIgnoreCase))
                .Select(e => e.Name)
            : [];

        var allDisciplines = derived
            .Union(disciplines ?? [], StringComparer.OrdinalIgnoreCase)
            .ToList();

        // #3888 — a practitioner has no location of its own, only a Tenant it collaborates with, so the
        // locality filter resolves in two steps: which LISTABLE tenants sit in this locality (same rule
        // the Studios section itself is bound by — see IPublicStudioDirectoryClient), then which profiles
        // hold an active collaboration with any of them. Either step returning nothing is a real "no
        // matches" and short-circuits before the discipline query runs at all.
        IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null;
        if (!string.IsNullOrWhiteSpace(locality))
        {
            await using var localityScope = _scopeFactory.CreateAsyncScope();
            var studioDirectory = localityScope.ServiceProvider.GetRequiredService<IPublicStudioDirectoryClient>();
            var tenantIds = await studioDirectory.GetListableTenantIdsAsync(locality, ct).ConfigureAwait(false);
            if (tenantIds.Count == 0)
                return [];

            var collaborationRepository = localityScope.ServiceProvider.GetRequiredService<IStudioCollaborationRepository>();
            profileIdAllowList = await collaborationRepository
                .GetActiveProfileIdsByTenantsAsync(tenantIds, ct)
                .ConfigureAwait(false);
            if (profileIdAllowList.Count == 0)
                return [];
        }

        var query = new SearchPractitionersQuery(
            allDisciplines.Count > 0 ? allDisciplines : null,
            null,
            pageSize,
            ProfileIdAllowList: profileIdAllowList,
            NameContains: nameContains);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SearchPractitionersHandler>();
        return await handler.HandleAsync(query, ct).ConfigureAwait(false);
    }

    public async Task<int> CountPractitionersAsync(string? locality, CancellationToken ct)
        => (await SearchPractitionersAsync(null, null, locality, null, int.MaxValue, ct).ConfigureAwait(false)).Count;

    public async Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
        IReadOnlyList<string>? disciplineNames,
        CancellationToken ct)
    {
        if (disciplineNames is null or { Count: 0 })
            return [];

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SearchSpacesByDisciplinesHandler>();
        return await handler.HandleAsync(new SearchSpacesByDisciplinesQuery(disciplineNames), ct).ConfigureAwait(false);
    }
}
