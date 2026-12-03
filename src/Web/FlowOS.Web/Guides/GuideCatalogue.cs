// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Catalogue;

namespace FlowOS.Web.Guides;

public interface IGuideCatalogue
{
    /// <summary>The published guides, the most recently updated first. A draft is in none of the lists and has no page.</summary>
    IReadOnlyList<Guide> All { get; }

    /// <summary>Files that did not parse — named so a broken guide is a visible finding, not a silently missing page.</summary>
    IReadOnlyList<string> Failed { get; }

    /// <summary>A published guide by its slug; null for a draft or an unknown one.</summary>
    Guide? Find(string slug);
}

// The guides are docs/guides/*.md, embedded in the web image (FlowOS.Web.csproj) the way the help articles are, so /guides shows what shipped in the running image and reads no file at runtime.
public sealed class EmbeddedGuideCatalogue : IGuideCatalogue
{
    public const string ResourcePrefix = "FlowOS.Web.guides.";

    private readonly IReadOnlyList<Guide> _all;
    private readonly IReadOnlyDictionary<string, Guide> _bySlug;

    public EmbeddedGuideCatalogue(Assembly assembly, ICityReference? cities = null)
    {
        var guides = new List<Guide>();
        var failed = new List<string>();

        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            var file = name[ResourcePrefix.Length..];
            try
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                var guide = GuideParser.Parse(file[..^".md".Length], reader.ReadToEnd(), cities is null ? null : PlaceName(cities));
                if (guide.CitySlug is { } citySlug && cities is not null)
                    guide = cities.TryGetBySlug(citySlug, out var city) ? guide with { CityName = city.NameUk } : throw new FormatException("guide.unknown_city");
                if (guide.Published)
                    guides.Add(guide);
            }
            catch (FormatException)
            {
                failed.Add(file);
            }
        }

        _all = [.. guides.OrderByDescending(g => g.Updated).ThenBy(g => g.Slug, StringComparer.Ordinal)];
        _bySlug = _all.ToDictionary(g => g.Slug, StringComparer.Ordinal);
        Failed = failed;
    }

    // DEC-412 item 6: the name of a place with its other name once in parentheses, from the one table of the city list.
    private static Func<string, string, string?> PlaceName(ICityReference cities) => (kind, path) =>
    {
        var parts = path.Split('/');
        if (!cities.TryGetBySlug(parts[0], out var city))
            return null;

        return kind switch
        {
            "city" when parts.Length == 1 => city.WithRussianInParentheses(),
            "district" when parts.Length == 2 && city.TryGetDistrict(parts[1], out var district) => district.WithRussianInParentheses(),
            _ => null,
        };
    };

    public IReadOnlyList<Guide> All => _all;

    public IReadOnlyList<string> Failed { get; }

    public Guide? Find(string slug) => _bySlug.GetValueOrDefault(slug);
}
