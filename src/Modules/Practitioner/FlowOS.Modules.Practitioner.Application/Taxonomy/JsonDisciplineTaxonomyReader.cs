// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Modules.Practitioner.Application.Taxonomy;

// Taxonomy version is fixed for MVP (no runtime extensibility — new entries require a release).
// Governance: discipline-taxonomy.md. Loaded read-only at startup; registered as a singleton.
public sealed class JsonDisciplineTaxonomyReader : IDisciplineTaxonomyReader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private static readonly IReadOnlySet<string> ValidElements =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Wood", "Fire", "Earth", "Metal", "Water" };

    private readonly IReadOnlyList<DisciplineTaxonomyEntry> _entries;
    private readonly IReadOnlyDictionary<string, string> _byName;

    private JsonDisciplineTaxonomyReader(IReadOnlyList<DisciplineTaxonomyEntry> entries)
    {
        _entries = entries;
        _byName = entries.ToDictionary(e => e.Name, e => e.Element, StringComparer.OrdinalIgnoreCase);
    }

    public static JsonDisciplineTaxonomyReader FromJson(string json)
    {
        var document = JsonSerializer.Deserialize<TaxonomyDocument>(json, Options)
            ?? throw new InvalidOperationException("Discipline taxonomy config is empty.");

        if (string.IsNullOrWhiteSpace(document.Version))
            throw new InvalidOperationException("Discipline taxonomy config is missing version.");

        if (document.Disciplines is null || document.Disciplines.Count == 0)
            throw new InvalidOperationException("Discipline taxonomy config contains no disciplines.");

        var entries = new List<DisciplineTaxonomyEntry>(document.Disciplines.Count);
        foreach (var raw in document.Disciplines)
        {
            if (string.IsNullOrWhiteSpace(raw.Name))
                throw new InvalidOperationException("Discipline taxonomy entry has a blank name.");

            if (!ValidElements.Contains(raw.Element ?? string.Empty))
                throw new InvalidOperationException(
                    $"Discipline '{raw.Name}' has unknown element '{raw.Element}'. Expected one of: Wood, Fire, Earth, Metal, Water.");

            entries.Add(new DisciplineTaxonomyEntry(raw.Name.Trim(), raw.Element!, raw.NameUk?.Trim(), IsConfidential(raw), raw.Synonyms, IsSensitive(raw)));
        }

        return new JsonDisciplineTaxonomyReader(entries);
    }

    // D49-D12: the direction «Психологічна підтримка» and the family «Після поранень» (the «Для кого» audiences are not disciplines and never reach this list).
    private static bool IsConfidential(RawEntry raw) =>
        string.Equals(raw.Direction, "psychological-support", StringComparison.OrdinalIgnoreCase)
        || string.Equals(raw.Family, "post-injury", StringComparison.OrdinalIgnoreCase);

    // DEC-452: the confidential ones, rehabilitation and first aid.
    private static bool IsSensitive(RawEntry raw) =>
        IsConfidential(raw)
        || string.Equals(raw.Direction, "rehabilitation", StringComparison.OrdinalIgnoreCase)
        || string.Equals(raw.Direction, "first-aid-safety", StringComparison.OrdinalIgnoreCase);

    public bool TryGetElement(string disciplineName, out string element) =>
        _byName.TryGetValue(disciplineName, out element!);

    public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => _entries;

    private sealed record TaxonomyDocument(string? Version, IReadOnlyList<RawEntry>? Disciplines);
    private sealed record RawEntry(string? Name, string? Element, string? NameUk, string? Direction, string? Family, IReadOnlyList<string>? Synonyms);
}
