using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Help;
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #9893 (D52-H3) — canon: docs/ui/pages/help/spec.md → «The source of an article». The articles are files, so a mistake in one is invisible until a reader meets it. This guard reads the files themselves:
// every one parses, its slug is its file name, the articles it points to exist, and the pages it names are pages the product has — a route that left the product leaves its article with it, not silently behind.
public sealed partial class HelpArticleFilesGuardTests
{
    private static readonly string Root = FindRoot();
    private static readonly string[] Files = [.. WebSources.Enumerate(Path.Combine(Root, "docs", "help", "articles"), "*.md").Order(StringComparer.Ordinal)];

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root (AGENTS.md) not found above the test binaries");
    }

    private static IReadOnlyList<(string File, HelpArticle Article)> Articles() =>
        [.. Files.Select(f => (Path.GetFileName(f), HelpArticleParser.Parse(File.ReadAllText(f))))];

    [Fact]
    public void Guard_SeesTheArticles()
    {
        Assert.NotEmpty(Files);
        Assert.Equal(Files.Length, Articles().Count);
    }

    [Fact]
    public void EveryFileParses_AndItsSlugIsItsFileName()
    {
        foreach (var file in Files)
        {
            var article = HelpArticleParser.Parse(File.ReadAllText(file));
            Assert.Equal(Path.GetFileNameWithoutExtension(file), article.Slug);
        }
    }

    // FlowOS#11048 (D9) — `state:` is the stand-catalogue state the capture run walks the article on: a state that does not exist would make the run fail at `take`, a state of the wrong side (a host state for a student's article)
    // would sign in as the wrong person. The parser cannot see the catalogue, so this guard does.
    [Fact]
    public void EveryArticleState_NamesACatalogueState_OfTheSideOfItsRole()
    {
        var withState = Articles().Where(a => a.Article.State is not null).ToList();
        Assert.NotEmpty(withState);

        foreach (var (file, article) in withState)
        {
            var state = StandCatalog.Find(article.State!);
            Assert.True(state is not null, $"{file}: state '{article.State}' is not in the stand catalogue");
            var student = state!.Role == StandRole.Student;
            Assert.True(
                student == (article.Role == HelpRole.Learning) && state.Role != StandRole.Stand,
                $"{file}: state '{article.State}' is a {state.Role} state, and the article is for {article.Role}");
        }
    }

    // An overlay is a state the run resets AFTER the article's own state (e.g. `stand-help-capture`, the rows the hall articles need on top of other studios): it must exist in the catalogue and be resettable, and an
    // article that names one has a state of its own to lay it on.
    [Fact]
    public void EveryArticleOverlay_NamesAResettableCatalogueState_AndTheArticleHasAStateOfItsOwn()
    {
        var withOverlays = Articles().Where(a => a.Article.Overlays is { Count: > 0 }).ToList();
        Assert.NotEmpty(withOverlays);

        foreach (var (file, article) in withOverlays)
        {
            Assert.True(article.State is not null, $"{file}: names overlays but no state of its own");
            foreach (var overlay in article.Overlays!)
            {
                var state = StandCatalog.Find(overlay);
                Assert.True(state is not null, $"{file}: overlay '{overlay}' is not in the stand catalogue");
                Assert.True(state!.PendingLayer is null, $"{file}: overlay '{overlay}' has no data yet (layer {state.PendingLayer})");
            }
        }
    }

    // `flag:` names a declared release flag: a mistyped one would hide the article everywhere without a sound. And an article without the flag does not point at one with it — its «Далі» would lose a line where the flag is off.
    [Fact]
    public void EveryArticleFlag_IsADeclaredReleaseFlag_AndOnlyAFlaggedArticleLinksToOne()
    {
        var articles = Articles().Select(a => a.Article).ToList();
        var declared = ReleaseFlags.All.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Contains(articles, a => a.Flag is not null);
        Assert.All(articles.Where(a => a.Flag is not null), a => Assert.Contains(a.Flag!, declared));
        var flags = articles.ToDictionary(a => a.Slug, a => a.Flag, StringComparer.Ordinal);
        Assert.All(articles, a => Assert.All(a.Related, r => Assert.True(flags[r] is null || flags[r] == a.Flag, $"{a.Slug} → {r}: a link into an article of a flag it does not share")));
    }

    [Fact]
    public void EveryRelatedSlug_NamesAnotherArticle()
    {
        var slugs = Articles().Select(a => a.Article.Slug).ToHashSet(StringComparer.Ordinal);

        var broken = Articles()
            .SelectMany(a => a.Article.Related.Select(r => (a.Article.Slug, Related: r)))
            .Where(x => !slugs.Contains(x.Related) || x.Related == x.Slug)
            .Select(x => $"{x.Slug} → {x.Related}")
            .ToArray();

        Assert.True(broken.Length == 0, "related: points at an article that does not exist (or at itself): " + string.Join("; ", broken));
    }

    [Fact]
    public void EveryArticle_HasAtMostThreeRelated_AndNoDuplicates()
    {
        foreach (var (file, article) in Articles())
        {
            Assert.True(article.Related.Count <= 3, $"{file}: «Далі» shows at most three articles, related names {article.Related.Count}");
            Assert.Equal(article.Related.Count, article.Related.Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void EveryArticleRoute_AndStepRoute_IsAPageTheProductHas()
    {
        var pages = PageTemplates();
        Assert.NotEmpty(pages);

        var missing = Articles()
            .SelectMany(a => a.Article.Steps.Select(s => s.Route).Append(a.Article.Route).Where(r => r is not null).Select(r => (a.Article.Slug, Route: r!)))
            .Distinct()
            .Where(x => !pages.Any(p => TemplatesAgree(p, EmbeddedHelpCatalogue.NormalisePath(x.Route))))
            .Select(x => $"{x.Slug}: {x.Route}")
            .ToArray();

        Assert.True(missing.Length == 0, "an article names a page that no @page directive serves (the page moved or went — update the article): " + string.Join("; ", missing));
    }

    [Fact]
    public void EveryTemplatedStepRoute_NamesTheConcretePathTheCaptureOpens()
    {
        var bare = Articles()
            .SelectMany(a => a.Article.Steps.Select(s => (a.Article.Slug, s.Number, s.Route, s.At)))
            .Where(x => x.Route is not null && x.Route.Contains('{') && x.At is null)
            .Select(x => $"{x.Slug} step {x.Number}: {x.Route}")
            .ToArray();

        Assert.True(bare.Length == 0, "a templated route cannot be opened by the capture run without `at:` — " + string.Join("; ", bare));
    }

    [Fact]
    public void EveryConcreteAtPath_MatchesItsRoute()
    {
        foreach (var (_, article) in Articles())
        {
            foreach (var step in article.Steps.Where(s => s.At is not null))
            {
                Assert.True(
                    EmbeddedHelpCatalogue.Matches(step.Route ?? article.Route, step.At!),
                    $"{article.Slug} step {step.Number}: at {step.At} is not an instance of {step.Route ?? article.Route}");
            }
        }
    }

    // #14050 — a search result shows this sentence. Past 160 characters it is cut, and a short one says nothing; a copied one makes two results look the same.
    [Fact]
    public void EveryDescription_FitsASearchResult_AndIsItsOwn()
    {
        foreach (var (file, article) in Articles())
            Assert.True(article.Description.Length is >= 90 and <= 160, $"{file}: description has {article.Description.Length} characters (90–160)");

        Assert.Empty(Articles().GroupBy(a => a.Article.Description, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => string.Join(", ", g.Select(a => a.File))));
    }

    [Fact]
    public void NoArticle_IsDatedInTheFuture()
    {
        var tomorrow = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(1));

        foreach (var (file, article) in Articles())
            Assert.True(article.Updated <= tomorrow, $"{file}: updated {article.Updated} is in the future");
    }

    // The control, in the guard, can say no: a route that is not a page is refused.
    [Fact]
    public void TheRouteCheck_RefusesARouteNoPageServes()
    {
        Assert.DoesNotContain(PageTemplates(), p => TemplatesAgree(p, "/no/such/page/anywhere"));
        Assert.Contains(PageTemplates(), p => TemplatesAgree(p, "/calendar"));
    }

    private static HashSet<string> PageTemplates()
    {
        var web = Path.Combine(Root, "src", "Web", "FlowOS.Web");
        return WebSources.Enumerate(web, "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => PageDirective().Matches(File.ReadAllText(f)).Select(m => m.Groups["route"].Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // `{x}` / `{x:guid}` in either side stands for one segment.
    private static bool TemplatesAgree(string pageTemplate, string route)
    {
        var a = pageTemplate.TrimEnd('/').Split('/');
        var b = route.TrimEnd('/').Split('/');
        return a.Length == b.Length && a.Zip(b).All(p => IsParam(p.First) || IsParam(p.Second) || string.Equals(p.First, p.Second, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsParam(string segment) => segment.StartsWith('{') && segment.EndsWith('}');

    [GeneratedRegex(@"@page\s+""(?<route>/[^""]*)""")]
    private static partial Regex PageDirective();
}
