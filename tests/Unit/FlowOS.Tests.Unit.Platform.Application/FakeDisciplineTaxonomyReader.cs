using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeDisciplineTaxonomyReader : IDisciplineTaxonomyReader
{
    private static readonly Dictionary<string, string> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hatha Yoga"] = "Earth",
        ["Vinyasa"]    = "Wood",
        ["Yin"]        = "Metal",
    };

    public bool TryGetElement(string disciplineName, out string element) =>
        Entries.TryGetValue(disciplineName, out element!);

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
        Entries.Select(e => new DisciplineTaxonomyEntry(e.Key, e.Value)).ToList();
}
