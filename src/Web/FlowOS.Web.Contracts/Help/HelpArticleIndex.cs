// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

/// <summary>How a list of articles is searched, grouped and matched to a page: one rule for the site, which embeds the articles, and for the app, which reads them (#14041).</summary>
public sealed class HelpArticleIndex(IReadOnlyList<HelpArticle> articles)
{
    public IReadOnlyList<HelpArticle> All => articles;

    // #11449 — what a reader scans is read by the title they see, the slug last; `All` stays in file order because ForRoute resolves a tie by it.
    public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => ByTitle(articles.Where(a => a.Role == role));

    public HelpArticle? ForRoute(string path)
    {
        var actual = Split(path);
        if (actual.Path.Length == 0)
            return null;

        return articles.FirstOrDefault(a => Matches(a.Route, actual))
            ?? articles.FirstOrDefault(a => a.Steps.Any(s => s.Route is not null && Matches(s.Route, actual)));
    }

    public IReadOnlyList<HelpArticle> Search(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return ByTitle(articles.Where(a => words.All(w => Haystack(a).Contains(w, StringComparison.CurrentCultureIgnoreCase))));
    }

    // A route written in an article may be a template — «{slug}» stands for any one segment — and may carry a query: then the page must carry every pair of it
    // (/me/feed?group=payments is the payments tab of the feed, not the feed). The page's own extra query pairs are ignored.
    public static bool Matches(string route, string path) => Matches(route, Split(path));

    public static string NormalisePath(string path) => Split(path).Path;

    private static bool Matches(string route, (string Path, Dictionary<string, string> Query) actual)
    {
        var wanted = Split(route);
        var template = wanted.Path.Split('/');
        var segments = actual.Path.Split('/');
        return template.Length == segments.Length
            && template.Zip(segments).All(pair => (pair.First.StartsWith('{') && pair.First.EndsWith('}') && pair.Second.Length != 0) || pair.First == pair.Second)
            && wanted.Query.All(pair => actual.Query.TryGetValue(pair.Key, out var value) && value == pair.Value);
    }

    private static IReadOnlyList<HelpArticle> ByTitle(IEnumerable<HelpArticle> found) =>
        [.. found.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Slug, StringComparer.Ordinal)];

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

    private static string Haystack(HelpArticle article) =>
        string.Join(' ', article.Title, article.Section, string.Join(' ', article.Steps.Select(s => s.Title)));
}
