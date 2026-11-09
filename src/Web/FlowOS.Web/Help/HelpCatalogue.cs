// SPDX-License-Identifier: Apache-2.0
using System.Reflection;

namespace FlowOS.Web.Help;

public interface IHelpCatalogue
{
    IReadOnlyList<HelpArticle> All { get; }

    /// <summary>Files that did not parse — named so a broken article is a visible finding, not a silently missing page.</summary>
    IReadOnlyList<string> Failed { get; }

    HelpArticle? Find(string slug);

    /// <summary>Articles of one role, in the order the files name them.</summary>
    IReadOnlyList<HelpArticle> OfRole(HelpRole role);

    /// <summary>
    /// The article of the page at <paramref name="path"/> (an app path; a query, a fragment and a trailing slash are ignored) — what the «?» key opens.
    /// An article whose own <c>route</c> is the path wins; otherwise the first article one of whose steps is on that path (a step on another page: the wizard of a series).
    /// Ties go to the file order. Null when no article speaks of the page — and then there is no key.
    /// </summary>
    HelpArticle? ForRoute(string path);

    /// <summary>Case-insensitive match of every word of <paramref name="query"/> against the title, the section and the step titles.</summary>
    IReadOnlyList<HelpArticle> Search(string query);
}

// The articles are docs/help/articles/*.md, embedded in the web image (FlowOS.Web.csproj) — the same way the changelog is —
// so /help shows exactly what shipped in the running image and reads no file at runtime.
public sealed class EmbeddedHelpCatalogue : IHelpCatalogue
{
    public const string ResourcePrefix = "FlowOS.Web.help.";

    private readonly IReadOnlyList<HelpArticle> _all;
    private readonly IReadOnlyDictionary<string, HelpArticle> _bySlug;

    public EmbeddedHelpCatalogue(Assembly assembly)
    {
        var articles = new List<HelpArticle>();
        var failed = new List<string>();

        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            try
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                using var reader = new StreamReader(stream);
                articles.Add(HelpArticleParser.Parse(reader.ReadToEnd()));
            }
            catch (FormatException)
            {
                failed.Add(name[ResourcePrefix.Length..]);
            }
        }

        _all = [.. articles];
        _bySlug = articles.GroupBy(a => a.Slug, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        Failed = failed;
    }

    public IReadOnlyList<HelpArticle> All => _all;

    public IReadOnlyList<string> Failed { get; }

    public HelpArticle? Find(string slug) => _bySlug.GetValueOrDefault(slug);

    public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => [.. _all.Where(a => a.Role == role)];

    public HelpArticle? ForRoute(string path)
    {
        var normal = NormalisePath(path);
        if (normal.Length == 0)
            return null;

        return _all.FirstOrDefault(a => NormalisePath(a.Route) == normal)
            ?? _all.FirstOrDefault(a => a.Steps.Any(s => s.Route is not null && NormalisePath(s.Route) == normal));
    }

    internal static string NormalisePath(string path)
    {
        var end = path.IndexOfAny(['?', '#']);
        var bare = (end < 0 ? path : path[..end]).TrimEnd('/');
        return bare.ToLowerInvariant();
    }

    public IReadOnlyList<HelpArticle> Search(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
            return _all;

        return [.. _all.Where(a => words.All(w => Haystack(a).Contains(w, StringComparison.CurrentCultureIgnoreCase)))];
    }

    private static string Haystack(HelpArticle article) =>
        string.Join(' ', article.Title, article.Section, string.Join(' ', article.Steps.Select(s => s.Title)));
}
