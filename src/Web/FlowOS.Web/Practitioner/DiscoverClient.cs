using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

public interface IDiscoverClient
{
    Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
        IReadOnlyList<string>? elements,
        IReadOnlyList<string>? disciplines,
        int pageSize,
        CancellationToken ct);

    Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
        IReadOnlyList<string>? disciplineNames,
        CancellationToken ct);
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

        var query = new SearchPractitionersQuery(
            allDisciplines.Count > 0 ? allDisciplines : null,
            null,
            pageSize);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SearchPractitionersHandler>();
        return await handler.HandleAsync(query, ct).ConfigureAwait(false);
    }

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
