using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;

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

public sealed class DiscoverClient : IDiscoverClient
{
    private readonly SearchPractitionersHandler _searchPractitioners;
    private readonly SearchSpacesByDisciplinesHandler _searchSpaces;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public DiscoverClient(
        SearchPractitionersHandler searchPractitioners,
        SearchSpacesByDisciplinesHandler searchSpaces,
        IDisciplineTaxonomyReader taxonomy)
    {
        _searchPractitioners = searchPractitioners;
        _searchSpaces = searchSpaces;
        _taxonomy = taxonomy;
    }

    public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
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

        return _searchPractitioners.HandleAsync(query, ct);
    }

    public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
        IReadOnlyList<string>? disciplineNames,
        CancellationToken ct)
    {
        if (disciplineNames is null or { Count: 0 })
            return Task.FromResult<IReadOnlyList<SpaceSearchResultDto>>([]);

        return _searchSpaces.HandleAsync(new SearchSpacesByDisciplinesQuery(disciplineNames), ct);
    }
}
