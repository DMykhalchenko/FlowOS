namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record SearchPractitionersQuery(
    IReadOnlyList<string>? DisciplineNames,
    string? ElementCluster,
    int PageSize = 20,
    int PageOffset = 0);

public sealed record PractitionerSearchResultReadModel(
    Guid ProfileId,
    string DisplayName,
    string ProfileSlug,
    IReadOnlyList<DisciplineSearchItemDto> Disciplines);

public sealed record DisciplineSearchItemDto(string Name, string Element);

public sealed class SearchPractitionersHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SearchPractitionersHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<PractitionerSearchResultReadModel>> HandleAsync(
        SearchPractitionersQuery query,
        CancellationToken cancellationToken)
    {
        var profiles = await _repository
            .SearchAsync(query.DisciplineNames, query.ElementCluster,
                         query.PageOffset, query.PageSize, cancellationToken)
            .ConfigureAwait(false);

        return profiles
            .Select(p => new PractitionerSearchResultReadModel(
                p.Id.Value,
                p.DisplayName,
                p.Slug.Value,
                p.Disciplines
                    .Select(d => new DisciplineSearchItemDto(d.Name, d.Element.ToString()))
                    .ToList()))
            .ToList();
    }
}
