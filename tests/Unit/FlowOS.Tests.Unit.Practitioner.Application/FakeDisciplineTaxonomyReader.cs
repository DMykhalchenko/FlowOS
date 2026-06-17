using FlowOS.Modules.Practitioner.Application.Taxonomy;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakeDisciplineTaxonomyReader : IDisciplineTaxonomyReader
{
    private static readonly Dictionary<string, string> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hatha Yoga"]  = "Earth",
        ["Hatha"]       = "Earth",
        ["Vinyasa"]     = "Wood",
        ["Yin"]         = "Metal",
        ["Hot Yoga"]    = "Fire",
        ["Pilates"]     = "Earth",
        ["Mobility"]    = "Water",
        ["Yoga"]        = "Earth",
    };

    public bool TryGetElement(string disciplineName, out string element) =>
        Entries.TryGetValue(disciplineName, out element!);

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
        Entries.Select(e => new DisciplineTaxonomyEntry(e.Key, e.Value)).ToList();
}
