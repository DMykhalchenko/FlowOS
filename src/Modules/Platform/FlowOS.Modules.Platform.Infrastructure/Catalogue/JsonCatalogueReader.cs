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

    // Same rules as JsonDisciplineTaxonomyReader, which this reader must be a drop-in for: a lookup ignores
    // case, case-only duplicates are refused, and a discipline's element is one of the five.
    private const int MaxPinned = 8;

    private static readonly IReadOnlySet<string> ValidElements =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Wood", "Fire", "Earth", "Metal", "Water" };

    private sealed class KeyComparer : IEqualityComparer<(CatalogueKind Kind, string Key)>
    {
        public bool Equals((CatalogueKind Kind, string Key) x, (CatalogueKind Kind, string Key) y) =>
            x.Kind == y.Kind && string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((CatalogueKind Kind, string Key) obj) =>
            HashCode.Combine(obj.Kind, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key));
    }

    private readonly IReadOnlyDictionary<CatalogueKind, IReadOnlyList<CatalogueEntry>> _byKind;
    private readonly IReadOnlyDictionary<(CatalogueKind, string), CatalogueEntry> _byKey;

    private readonly IReadOnlyDictionary<CatalogueKind, IReadOnlyList<CatalogueGroup>> _groups;

    private JsonCatalogueReader(IReadOnlyList<CatalogueEntry> all, IReadOnlyList<CatalogueGroup> groups)
    {
        _groups = groups.GroupBy(g => g.Kind).ToDictionary(g => g.Key, g => (IReadOnlyList<CatalogueGroup>)g.ToList());
        _byKind = all.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => (IReadOnlyList<CatalogueEntry>)g.ToList());
        _byKey = all.ToDictionary(e => (e.Kind, e.Key), new KeyComparer());
    }

    public static JsonCatalogueReader FromJson(string json) => FromJson([json]);

    // One document per concern: the discipline taxonomy and each further kind's own file. The disciplines
    // section may live in any of them, but across all documents it must not be empty.
    public static JsonCatalogueReader FromJson(IEnumerable<string> jsons)
    {
        var all = new List<CatalogueEntry>();
        var groups = new List<CatalogueGroup>();
        var seen = new HashSet<(CatalogueKind, string)>(new KeyComparer());
        var seenGroups = new HashSet<(CatalogueKind, string)>(new KeyComparer());
        var seenPinned = new HashSet<(CatalogueKind, int)>();
        var disciplineCount = 0;

        foreach (var json in jsons)
        {
            var doc = JsonSerializer.Deserialize<Document>(json, Options)
                ?? throw new InvalidOperationException("Catalogue config is empty.");
            if (string.IsNullOrWhiteSpace(doc.Version))
                throw new InvalidOperationException("Catalogue config is missing version.");

            foreach (var raw in doc.Directions ?? [])
            {
                var key = Required(raw.Key, "direction key");
                if (!seenGroups.Add((CatalogueKind.Discipline, key)))
                    throw new InvalidOperationException($"Catalogue group '{key}' is duplicated in kind {CatalogueKind.Discipline}.");
                var families = (raw.Families ?? []).Select(f => new CatalogueFamily(
                    Required(f.Key, $"family key of direction '{key}'"),
                    Required(f.NameUk, $"nameUk of family '{f.Key}'"),
                    Required(f.NameEn, $"nameEn of family '{f.Key}'"),
                    NullIfBlank(f.ClassesOfUk))).ToList();
                if (families.Select(f => f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != families.Count)
                    throw new InvalidOperationException($"Direction '{key}' has a duplicated family.");
                groups.Add(new CatalogueGroup(key, CatalogueKind.Discipline,
                    Required(raw.NameUk, $"nameUk of direction '{key}'"), Required(raw.NameEn, $"nameEn of direction '{key}'"), families, NullIfBlank(raw.ClassesOfUk)));
            }

            foreach (var raw in doc.Audiences ?? [])
            {
                var key = Required(raw.Key, "audience key");
                Add(all, seen, new CatalogueEntry(
                    key, CatalogueKind.Audience, Required(raw.NameUk, $"nameUk of audience '{key}'"), Required(raw.NameEn, $"nameEn of audience '{key}'")));
            }

            foreach (var raw in doc.Disciplines ?? [])
            {
                var key = Required(raw.Name, "discipline name");
                var element = Required(raw.Element, $"element of '{key}'");
                if (!ValidElements.Contains(element))
                    throw new InvalidOperationException(
                        $"Discipline '{key}' has unknown element '{element}'. Expected one of: Wood, Fire, Earth, Metal, Water.");
                var direction = raw.Direction?.Trim();
                if (!string.IsNullOrEmpty(direction) && !seenGroups.Contains((CatalogueKind.Discipline, direction)))
                    throw new InvalidOperationException($"Discipline '{key}' names unknown direction '{direction}'.");
                var family = string.IsNullOrWhiteSpace(raw.Family) ? null : raw.Family.Trim();
                if (family is not null && !groups.Any(g => g.Kind == CatalogueKind.Discipline && g.Key == direction
                        && g.Families!.Any(f => f.Key == family)))
                    throw new InvalidOperationException($"Discipline '{key}' names unknown family '{family}' of direction '{direction}'.");
                Add(all, seen, new CatalogueEntry(
                    key, CatalogueKind.Discipline, raw.NameUk?.Trim() ?? key, raw.NameEn?.Trim() ?? key,
                    string.IsNullOrEmpty(direction) ? null : direction, raw.Synonyms ?? [], element, Family: family));
                disciplineCount++;
            }

            foreach (var raw in doc.Groups ?? [])
            {
                var key = Required(raw.Key, "group key");
                var kind = ParseKind(raw.Kind, $"group '{key}'");
                if (!seenGroups.Add((kind, key)))
                    throw new InvalidOperationException($"Catalogue group '{key}' is duplicated in kind {kind}.");
                groups.Add(new CatalogueGroup(key, kind, Required(raw.NameUk, $"nameUk of group '{key}'"),
                    Required(raw.NameEn, $"nameEn of group '{key}'")));
            }

            foreach (var raw in doc.Entries ?? [])
            {
                var key = Required(raw.Key, "entry key");
                if (!KeyFormat().IsMatch(key))
                    throw new InvalidOperationException(
                        $"Catalogue key '{key}' does not match the key format (e.g. 'power.generator').");
                var kind = ParseKind(raw.Kind, $"entry '{key}'");
                var detail = CatalogueDetailKind.None;
                if (raw.Detail is not null && !(Enum.TryParse(raw.Detail, ignoreCase: true, out detail) && Enum.IsDefined(detail)))
                    throw new InvalidOperationException($"Catalogue entry '{key}' has unknown detail '{raw.Detail}'.");
                if ((detail == CatalogueDetailKind.Choice) != (raw.DetailOptions is { Count: > 0 }))
                    throw new InvalidOperationException(
                        $"Catalogue entry '{key}': a Choice detail needs options, and only a Choice detail may have them.");
                if (raw.Group is not null && !seenGroups.Contains((kind, raw.Group.Trim())))
                    throw new InvalidOperationException($"Catalogue entry '{key}' names unknown group '{raw.Group}'.");
                var nameUk = Required(raw.NameUk, $"nameUk of '{key}'");
                var nameEn = Required(raw.NameEn, $"nameEn of '{key}'");
                // Search matches the name (uk and en) and the synonyms (ADR-0027), so a synonym that only
                // repeats the name adds nothing and hides which spellings an entry really has.
                foreach (var synonym in raw.Synonyms ?? [])
                {
                    var spelling = synonym?.Trim();
                    if (string.Equals(spelling, nameUk, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(spelling, nameEn, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            $"Catalogue entry '{key}': synonym '{synonym}' repeats the entry's own name; search already matches the name.");
                }

                if (raw.Pinned is { } pinned)
                {
                    if (pinned is < 1 or > MaxPinned)
                        throw new InvalidOperationException(
                            $"Catalogue entry '{key}': pinned must be 1–{MaxPinned}, got {pinned}.");
                    if (!seenPinned.Add((kind, pinned)))
                        throw new InvalidOperationException(
                            $"Catalogue entry '{key}': pinned {pinned} is already taken in kind {kind}.");
                }

                Add(all, seen, new CatalogueEntry(
                    key, kind, nameUk, nameEn,
                    raw.Group?.Trim(), raw.Synonyms ?? [], raw.Presentation?.Trim(), detail, raw.DetailOptions,
                    raw.Pinned));
            }
        }

        if (disciplineCount == 0)
            throw new InvalidOperationException("Catalogue config contains no disciplines.");

        return new JsonCatalogueReader(all, groups);
    }

    private static CatalogueKind ParseKind(string? raw, string owner) =>
        Enum.TryParse<CatalogueKind>(raw, ignoreCase: true, out var kind) && Enum.IsDefined(kind)
            ? kind
            : throw new InvalidOperationException($"Catalogue {owner} has unknown kind '{raw}'.");

    public IReadOnlyList<CatalogueEntry> GetAll(CatalogueKind kind) =>
        _byKind.TryGetValue(kind, out var entries) ? entries : [];

    public IReadOnlyList<CatalogueGroup> GetGroups(CatalogueKind kind) =>
        _groups.TryGetValue(kind, out var groups) ? groups : [];

    public bool TryGet(CatalogueKind kind, string key, out CatalogueEntry entry) =>
        _byKey.TryGetValue((kind, key), out entry!);

    private static void Add(List<CatalogueEntry> all, HashSet<(CatalogueKind, string)> seen, CatalogueEntry entry)
    {
        if (!seen.Add((entry.Kind, entry.Key)))
            throw new InvalidOperationException($"Catalogue key '{entry.Key}' is duplicated in kind {entry.Kind}.");
        all.Add(entry);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Required(string? value, string what) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Catalogue config has a blank {what}.")
            : value.Trim();

    private sealed record Document(string? Version, IReadOnlyList<RawDiscipline>? Disciplines, IReadOnlyList<RawGroup>? Groups, IReadOnlyList<RawEntry>? Entries,
        IReadOnlyList<RawDirection>? Directions = null, IReadOnlyList<RawAudience>? Audiences = null);
    private sealed record RawDiscipline(string? Name, string? Element, string? NameUk, string? NameEn = null, string? Direction = null, string? Family = null, IReadOnlyList<string>? Synonyms = null);
    private sealed record RawDirection(string? Key, string? NameUk, string? NameEn, IReadOnlyList<RawFamily>? Families, string? ClassesOfUk = null);
    private sealed record RawFamily(string? Key, string? NameUk, string? NameEn, string? ClassesOfUk = null);
    private sealed record RawAudience(string? Key, string? NameUk, string? NameEn);
    private sealed record RawGroup(string? Key, string? Kind, string? NameUk, string? NameEn);
    private sealed record RawEntry(string? Key, string? Kind, string? NameUk, string? NameEn, string? Group, IReadOnlyList<string>? Synonyms, string? Presentation, string? Detail, IReadOnlyList<string>? DetailOptions, int? Pinned = null);
}
