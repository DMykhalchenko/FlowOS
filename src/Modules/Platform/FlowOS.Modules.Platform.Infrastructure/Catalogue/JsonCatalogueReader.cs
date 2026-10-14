// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Modules.Platform.Infrastructure.Catalogue;

// Reads config/disciplines/taxonomy.json (the document IDisciplineTaxonomyReader already reads) as the
// Discipline kind. `disciplines` is the legacy section: the stored names ARE the keys and are the one
// listed exception to the key format. `entries` is for everything new and must match KeyFormat.
// Fail-fast on a malformed document, like the reader it sits beside.
public sealed partial class JsonCatalogueReader : ICatalogueReader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9_]+)+$")]
    private static partial Regex KeyFormat();

    private readonly IReadOnlyDictionary<CatalogueKind, IReadOnlyList<CatalogueEntry>> _byKind;
    private readonly IReadOnlyDictionary<(CatalogueKind, string), CatalogueEntry> _byKey;

    private JsonCatalogueReader(IReadOnlyList<CatalogueEntry> all)
    {
        _byKind = all.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => (IReadOnlyList<CatalogueEntry>)g.ToList());
        _byKey = all.ToDictionary(e => (e.Kind, e.Key));
    }

    public static JsonCatalogueReader FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<Document>(json, Options)
            ?? throw new InvalidOperationException("Catalogue config is empty.");
        if (string.IsNullOrWhiteSpace(doc.Version))
            throw new InvalidOperationException("Catalogue config is missing version.");
        if (doc.Disciplines is null || doc.Disciplines.Count == 0)
            throw new InvalidOperationException("Catalogue config contains no disciplines.");

        var all = new List<CatalogueEntry>();
        var seen = new HashSet<(CatalogueKind, string)>();

        foreach (var raw in doc.Disciplines)
        {
            var key = Required(raw.Name, "discipline name");
            Add(all, seen, new CatalogueEntry(
                key, CatalogueKind.Discipline, raw.NameUk?.Trim() ?? key, key,
                Presentation: Required(raw.Element, $"element of '{key}'")));
        }

        foreach (var raw in doc.Entries ?? [])
        {
            var key = Required(raw.Key, "entry key");
            if (!KeyFormat().IsMatch(key))
                throw new InvalidOperationException(
                    $"Catalogue key '{key}' does not match the key format (e.g. 'power.generator').");
            if (!Enum.TryParse<CatalogueKind>(raw.Kind, ignoreCase: true, out var kind))
                throw new InvalidOperationException($"Catalogue entry '{key}' has unknown kind '{raw.Kind}'.");
            Add(all, seen, new CatalogueEntry(
                key, kind, Required(raw.NameUk, $"nameUk of '{key}'"), Required(raw.NameEn, $"nameEn of '{key}'"),
                raw.Group?.Trim(), raw.Synonyms ?? [], raw.Presentation?.Trim()));
        }

        return new JsonCatalogueReader(all);
    }

    public IReadOnlyList<CatalogueEntry> GetAll(CatalogueKind kind) =>
        _byKind.TryGetValue(kind, out var entries) ? entries : [];

    public bool TryGet(CatalogueKind kind, string key, out CatalogueEntry entry) =>
        _byKey.TryGetValue((kind, key), out entry!);

    private static void Add(List<CatalogueEntry> all, HashSet<(CatalogueKind, string)> seen, CatalogueEntry entry)
    {
        if (!seen.Add((entry.Kind, entry.Key)))
            throw new InvalidOperationException($"Catalogue key '{entry.Key}' is duplicated in kind {entry.Kind}.");
        all.Add(entry);
    }

    private static string Required(string? value, string what) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Catalogue config has a blank {what}.")
            : value.Trim();

    private sealed record Document(string? Version, IReadOnlyList<RawDiscipline>? Disciplines, IReadOnlyList<RawEntry>? Entries);
    private sealed record RawDiscipline(string? Name, string? Element, string? NameUk);
    private sealed record RawEntry(string? Key, string? Kind, string? NameUk, string? NameEn, string? Group, IReadOnlyList<string>? Synonyms, string? Presentation);
}
