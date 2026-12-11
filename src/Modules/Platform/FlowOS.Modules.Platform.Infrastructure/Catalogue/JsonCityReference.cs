// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Modules.Platform.Infrastructure.Catalogue;

// Reads config/catalogues/cities.json. Fail-fast on a malformed document, like the catalogue reader beside it: a city that
// is silently dropped would be a catalogue page that silently does not exist.
public sealed partial class JsonCityReference : ICityReference
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    [GeneratedRegex(@"^[a-z]+(-[a-z]+)*$")]
    private static partial Regex SlugFormat();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private readonly IReadOnlyDictionary<string, City> _bySlug;
    private readonly IReadOnlyDictionary<string, City> _byName;

    private JsonCityReference(IReadOnlyList<City> cities)
    {
        All = cities;
        _bySlug = cities.ToDictionary(c => c.Slug, StringComparer.Ordinal);
        var byName = new Dictionary<string, City>(StringComparer.Ordinal);
        foreach (var city in cities)
        {
            foreach (var spelling in city.Aliases.Prepend(city.NameUk))
            {
                var key = Normalize(spelling);
                if (byName.TryGetValue(key, out var other) && other != city)
                    throw new InvalidOperationException($"Cities '{other.Slug}' and '{city.Slug}' both claim the spelling '{spelling}'.");
                byName[key] = city;
            }
        }

        _byName = byName;
    }

    public IReadOnlyList<City> All { get; }

    public static JsonCityReference FromJson(string json)
    {
        var doc = JsonSerializer.Deserialize<Document>(json, Options) ?? throw new InvalidOperationException("Cities config is empty.");
        if (string.IsNullOrWhiteSpace(doc.Version))
            throw new InvalidOperationException("Cities config is missing version.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var cities = new List<City>();
        foreach (var raw in doc.Cities ?? [])
        {
            var slug = Required(raw.Slug, "city slug");
            if (!SlugFormat().IsMatch(slug))
                throw new InvalidOperationException($"City slug '{slug}' must be lower-case latin words joined by hyphens.");
            if (slug == ICityReference.OnlineSlug)
                throw new InvalidOperationException($"City slug '{slug}' is reserved for online classes.");
            if (!seen.Add(slug))
                throw new InvalidOperationException($"City '{slug}' is duplicated.");

            cities.Add(new City(
                slug,
                Required(raw.NameUk, $"nameUk of city '{slug}'"),
                Required(raw.LocativeUk, $"locativeUk of city '{slug}'"),
                (raw.Aliases ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList())
            {
                Districts = ReadDistricts(slug, raw.Districts),
                AlternateNames = ReadAlternateNames($"city '{slug}'", raw.NameUk!, raw.AlternateNames),
                NameEn = string.IsNullOrWhiteSpace(raw.NameEn) ? null : raw.NameEn.Trim(),
            });
        }

        if (cities.Count == 0)
            throw new InvalidOperationException("Cities config lists no city.");

        return new JsonCityReference(cities);
    }

    public bool TryGetBySlug(string slug, out City city) => _bySlug.TryGetValue(slug ?? string.Empty, out city!);

    public bool TryResolveLocality(string? locality, out City city)
    {
        city = null!;
        if (string.IsNullOrWhiteSpace(locality))
            return false;

        return _byName.TryGetValue(Normalize(locality), out city!);
    }

    // A geocoder writes «м. Київ», «Київ, Україна» or «Kyiv»: drop the settlement prefix and anything after a comma, fold case,
    // apostrophes and dashes, collapse spaces. What remains is compared whole — never by prefix, so «Київська область» is not Київ.
    private static string Normalize(string value)
    {
        var text = value.Trim().ToLowerInvariant();
        var comma = text.IndexOf(',');
        if (comma >= 0)
            text = text[..comma];

        foreach (var prefix in new[] { "м. ", "м.", "місто ", "city of " })
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                text = text[prefix.Length..];
                break;
            }
        }

        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
            sb.Append(ch switch { '’' or 'ʼ' or '`' or '´' => '\'', '–' or '—' or '‐' => '-', _ => ch });

        return Spaces().Replace(sb.ToString(), " ").Trim();
    }

    private static List<District> ReadDistricts(string citySlug, IReadOnlyList<RawDistrict>? raws)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var districts = new List<District>();
        foreach (var raw in raws ?? [])
        {
            var slug = Required(raw.Slug, $"district slug of city '{citySlug}'");
            if (!SlugFormat().IsMatch(slug))
                throw new InvalidOperationException($"District slug '{slug}' of city '{citySlug}' must be lower-case latin words joined by hyphens.");
            if (!seen.Add(slug))
                throw new InvalidOperationException($"District '{slug}' of city '{citySlug}' is duplicated.");

            districts.Add(new District(
                slug,
                Required(raw.NameUk, $"nameUk of district '{slug}'"),
                Required(raw.LocativeUk, $"locativeUk of district '{slug}'"),
                ReadAlternateNames($"district '{slug}' of city '{citySlug}'", raw.NameUk!, raw.AlternateNames),
                string.IsNullOrWhiteSpace(raw.NameEn) ? null : raw.NameEn.Trim()));
        }

        return districts;
    }

    // DEC-412 item 6: a blank or repeated entry, or the Ukrainian name itself, is a mistake in the table — it would print as a duplicate in the structured data.
    private static List<string> ReadAlternateNames(string owner, string nameUk, IReadOnlyList<string>? raws)
    {
        var names = new List<string>();
        foreach (var raw in raws ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw))
                throw new InvalidOperationException($"Cities config has a blank alternate name of {owner}.");

            var name = raw.Trim();
            if (string.Equals(name, nameUk.Trim(), StringComparison.Ordinal) || names.Contains(name, StringComparer.Ordinal))
                throw new InvalidOperationException($"Cities config repeats the name '{name}' as an alternate name of {owner}.");

            names.Add(name);
        }

        return names;
    }

    private static string Required(string? value, string what) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Cities config has a blank {what}.") : value.Trim();

    private sealed record Document(string? Version, IReadOnlyList<RawCity>? Cities);
    private sealed record RawCity(string? Slug, string? NameUk, string? LocativeUk, IReadOnlyList<string>? Aliases, IReadOnlyList<RawDistrict>? Districts, IReadOnlyList<string>? AlternateNames = null, string? NameEn = null);
    private sealed record RawDistrict(string? Slug, string? NameUk, string? LocativeUk, IReadOnlyList<string>? AlternateNames = null, string? NameEn = null);
}
