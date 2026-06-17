using FlowOS.Modules.Practitioner.Application.Taxonomy;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetDisciplineTaxonomyQuery;

public sealed class GetDisciplineTaxonomyHandler
{
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public GetDisciplineTaxonomyHandler(IDisciplineTaxonomyReader taxonomy)
        => _taxonomy = taxonomy;

    public IReadOnlyList<DisciplineTaxonomyEntry> Handle() => _taxonomy.GetAll();
}
