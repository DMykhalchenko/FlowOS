// SPDX-License-Identifier: Apache-2.0
using System.Reflection;

namespace FlowOS.Web.Help;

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

    public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => Published().OfRole(role);

    public HelpArticle? ForRoute(string path) => Published().ForRoute(path);

    public IReadOnlyList<HelpArticle> Search(string query) => Published().Search(query);

    private HelpArticleIndex Published() => new(All);
}
