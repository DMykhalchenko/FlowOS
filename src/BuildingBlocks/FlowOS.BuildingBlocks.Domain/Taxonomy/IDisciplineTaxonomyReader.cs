// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Taxonomy;

// Name is the persisted slug and filter/matching key — never localise it. NameUk is display-only
// data carried alongside it (#3331); a missing translation falls back to Name at render time.
// Confidential (D49-D12, INV-PRIV-003): psychological-support disciplines and the post-injury family. Such a discipline is never counted in an
// aggregate of demand, whatever the group size — belonging to it would name a person in a small community — until the privacy review (#7672).
// Sensitive (DEC-452): psychological support, «Після поранень», rehabilitation and first aid — a surface speaks of such a class calmly, without a character or a question.
public sealed record DisciplineTaxonomyEntry(string Name, string Element, string? NameUk = null, bool Confidential = false, IReadOnlyList<string>? Synonyms = null, bool Sensitive = false);

public interface IDisciplineTaxonomyReader
{
    bool TryGetElement(string disciplineName, out string element);
    IReadOnlyList<DisciplineTaxonomyEntry> GetAll();
}
