// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Taxonomy;

// Name is the persisted slug and filter/matching key — never localise it. NameUk is display-only
// data carried alongside it (#3331); a missing translation falls back to Name at render time.
public sealed record DisciplineTaxonomyEntry(string Name, string Element, string? NameUk = null);

public interface IDisciplineTaxonomyReader
{
    bool TryGetElement(string disciplineName, out string element);
    IReadOnlyList<DisciplineTaxonomyEntry> GetAll();
}
