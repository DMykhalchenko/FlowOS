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
    /// The article of the page at <paramref name="path"/> (an app path with its query; a fragment, a trailing slash and case are ignored) — what the «?» key opens.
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

    private readonly Func<string, bool>? _flagEnabled;

    /// <param name="flagEnabled">Whether the release flag of an article's <c>flag:</c> is on, asked at every read (a flag can be turned on while the process runs). An article of a flag that is off is not in the
    /// catalogue at all. Null shows every article — the tests that read the files.</param>
    public EmbeddedHelpCatalogue(Assembly assembly, Func<string, bool>? flagEnabled = null)
    {
        _flagEnabled = flagEnabled;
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

    public IReadOnlyList<HelpArticle> All => _flagEnabled is null ? _all : [.. _all.Where(Published)];

    public IReadOnlyList<string> Failed { get; }

    public HelpArticle? Find(string slug) => _bySlug.GetValueOrDefault(slug) is { } article && Published(article) ? article : null;

    private bool Published(HelpArticle article) => article.Flag is null || _flagEnabled is null || _flagEnabled(article.Flag);

    // #11449 — what a reader scans is read by the title they see, the slug last; `_all` stays in file order because ForRoute resolves a tie by it.
    public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => ByTitle(All.Where(a => a.Role == role));

    private static IReadOnlyList<HelpArticle> ByTitle(IEnumerable<HelpArticle> articles) =>
        [.. articles.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Slug, StringComparer.Ordinal)];

    public HelpArticle? ForRoute(string path)
    {
        var actual = Split(path);
        if (actual.Path.Length == 0)
            return null;

        var published = All;
        return published.FirstOrDefault(a => Matches(a.Route, actual))
            ?? published.FirstOrDefault(a => a.Steps.Any(s => s.Route is not null && Matches(s.Route, actual)));
    }

    // A route written in an article may be a template — «{slug}» stands for any one segment — and may carry a query: then the page must carry every pair of it
    // (/me/feed?group=payments is the payments tab of the feed, not the feed). The page's own extra query pairs are ignored.
    internal static bool Matches(string route, string path) => Matches(route, Split(path));

    private static bool Matches(string route, (string Path, Dictionary<string, string> Query) actual)
    {
        var wanted = Split(route);
        var template = wanted.Path.Split('/');
        var segments = actual.Path.Split('/');
        return template.Length == segments.Length
            && template.Zip(segments).All(pair => (pair.First.StartsWith('{') && pair.First.EndsWith('}') && pair.Second.Length != 0) || pair.First == pair.Second)
            && wanted.Query.All(pair => actual.Query.TryGetValue(pair.Key, out var value) && value == pair.Value);
    }

    internal static string NormalisePath(string path) => Split(path).Path;

    private static (string Path, Dictionary<string, string> Query) Split(string value)
    {
        var hash = value.IndexOf('#');
        var bare = hash < 0 ? value : value[..hash];
        var mark = bare.IndexOf('?');
        var path = (mark < 0 ? bare : bare[..mark]).TrimEnd('/').ToLowerInvariant();
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        if (mark >= 0)
        {
            foreach (var pair in bare[(mark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                query[eq < 0 ? pair : pair[..eq]] = eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        }

        return (path, query);
    }

    public IReadOnlyList<HelpArticle> Search(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
            return ByTitle(All);

        return ByTitle(All.Where(a => words.All(w => Haystack(a).Contains(w, StringComparison.CurrentCultureIgnoreCase))));
    }

    private static string Haystack(HelpArticle article) =>
        string.Join(' ', article.Title, article.Section, string.Join(' ', article.Steps.Select(s => s.Title)));
}
