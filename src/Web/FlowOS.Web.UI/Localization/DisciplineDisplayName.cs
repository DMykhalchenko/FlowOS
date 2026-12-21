// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Web.Localization;

// #3331 — the taxonomy's Name is the persisted slug and the filter/matching key; it must never be
// localised. DisplayName resolves the text a user actually reads, falling back to Name when no
// translation exists (or the culture isn't Ukrainian) so an untranslated entry never renders blank.
public static class DisciplineDisplayName
{
    public static string Resolve(DisciplineTaxonomyEntry entry) =>
        IsUkrainian() && !string.IsNullOrWhiteSpace(entry.NameUk) ? entry.NameUk! : entry.Name;

    public static string Resolve(string disciplineSlug, IReadOnlyList<DisciplineTaxonomyEntry> taxonomy)
    {
        foreach (var entry in taxonomy)
        {
            if (string.Equals(entry.Name, disciplineSlug, StringComparison.OrdinalIgnoreCase))
                return Resolve(entry);
        }

        return disciplineSlug;
    }

    private static bool IsUkrainian() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("uk", StringComparison.OrdinalIgnoreCase);
}
