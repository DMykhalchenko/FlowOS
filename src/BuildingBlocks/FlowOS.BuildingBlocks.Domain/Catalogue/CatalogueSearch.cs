// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Catalogue;

// D49-D10: a search matches the name in either language and the synonyms, ignoring case; an empty text matches everything.
public static class CatalogueSearch
{
    public static IReadOnlyList<CatalogueEntry> Match(IEnumerable<CatalogueEntry> entries, string? text)
    {
        var needle = text?.Trim();
        if (string.IsNullOrEmpty(needle))
            return entries.ToList();

        return entries.Where(e =>
                e.NameUk.Contains(needle, StringComparison.CurrentCultureIgnoreCase)
                || e.NameEn.Contains(needle, StringComparison.CurrentCultureIgnoreCase)
                || (e.Synonyms ?? []).Any(s => s.Contains(needle, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();
    }
}
