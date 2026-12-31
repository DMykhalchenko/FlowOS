// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Web.Relationships;

/// <summary>The chips of «Що» in the «Шукаю» forms.</summary>
internal static class SeekDisciplineChips
{
    // D52-X63p: the five chips of board SeekFormGeneral; any other discipline is picked from the catalogue by the page.
    private static readonly string[] s_general = ["Hatha", "Vinyasa", "Pilates", "Yin", "Stretch"];

    public static IReadOnlyList<SeekDisciplineChip> General(IDisciplineTaxonomyReader taxonomy) => Of(taxonomy, s_general);

    // In the catalogue's order of the names given, each once; a name the catalogue no longer has is not offered (the handler would refuse it).
    public static IReadOnlyList<SeekDisciplineChip> Of(IDisciplineTaxonomyReader taxonomy, IEnumerable<string> names)
    {
        var catalogue = taxonomy.GetAll();
        var uk = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk";
        return [.. names
            .Select(n => catalogue.FirstOrDefault(c => string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase)))
            .OfType<DisciplineTaxonomyEntry>()
            .Where(c => !c.Confidential)
            .DistinctBy(c => c.Name)
            .Select(c => new SeekDisciplineChip(c.Name, uk && !string.IsNullOrWhiteSpace(c.NameUk) ? c.NameUk : c.Name))];
    }
}
