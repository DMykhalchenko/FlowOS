namespace FlowOS.Modules.Practitioner.Application.Taxonomy;

public sealed record DisciplineTaxonomyEntry(string Name, string Element);

public interface IDisciplineTaxonomyReader
{
    bool TryGetElement(string disciplineName, out string element);
    IReadOnlyList<DisciplineTaxonomyEntry> GetAll();
}
