// SPDX-License-Identifier: Apache-2.0
using System.Reflection;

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

    public EmbeddedGuideCatalogue(Assembly assembly)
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
                var guide = GuideParser.Parse(file[..^".md".Length], reader.ReadToEnd());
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

    public IReadOnlyList<Guide> All => _all;

    public IReadOnlyList<string> Failed { get; }

    public Guide? Find(string slug) => _bySlug.GetValueOrDefault(slug);
}
