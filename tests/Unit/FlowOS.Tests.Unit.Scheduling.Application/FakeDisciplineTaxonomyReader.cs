using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #2093 — permissive by default (any non-empty name resolves), so the many pre-existing tests that pass
// arbitrary discipline strings don't need updating. Tests exercising the "unknown discipline" rejection
// path use RejectingDisciplineTaxonomyReader instead.
internal sealed class FakeDisciplineTaxonomyReader : IDisciplineTaxonomyReader
{
    public bool TryGetElement(string disciplineName, out string element)
    {
        element = "Wood";
        return !string.IsNullOrWhiteSpace(disciplineName);
    }

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
}

internal sealed class RejectingDisciplineTaxonomyReader : IDisciplineTaxonomyReader
{
    public bool TryGetElement(string disciplineName, out string element)
    {
        element = null!;
        return false;
    }

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
}
