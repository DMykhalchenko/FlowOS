// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeDisciplineTaxonomyReader : IDisciplineTaxonomyReader
{
    private static readonly DisciplineTaxonomyEntry[] Entries =
    [
        new("Vinyasa", "Wood", "Віньяса"),
        new("Yin", "Metal", "Інь-йога"),
        new("Pilates", "Earth", "Пілатес"),
    ];

    public bool TryGetElement(string disciplineName, out string element)
    {
        var entry = Entries.FirstOrDefault(e => string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase));
        element = entry?.Element ?? string.Empty;
        return entry is not null;
    }

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => Entries;
}
