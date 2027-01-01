using System.Globalization;
using Bunit;
using FlowOS.Web.Components.Pages.Help;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Help;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #9893 (D52-H3) — canon: docs/ui/pages/help/spec.md; boards HelpArticle (390), DeskHelpArticle (1440).
public sealed class HelpPagesTests : FlowOSTestContext
{
    private readonly FakeShots _shots = new();
    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public HelpPagesTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        Services.AddSingleton<IHelpCatalogue>(new EmbeddedHelpCatalogue(typeof(EmbeddedHelpCatalogue).Assembly));
        Services.AddSingleton<IHelpShotCatalogue>(_shots);
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    // D52-V1 / D52-H3a (#10025) — the h1 and the one fact sentence with the catalogue's own article count.
    [Fact]
    public void Index_StandsOnTheH1_AndTheFactSentenceCarriesTheArticleCount()
    {
        var cut = Render<HelpIndexPage>();

        Assert.Equal("Довідка", cut.Find("h1.hi-title").TextContent.Trim());
        var count = Services.GetRequiredService<IHelpCatalogue>().All.Count;
        Assert.StartsWith("Довідка FlowOS: як записатися, оплатити, створити заняття, здати зал — " + count + " ", cut.Find(".hi-facts").TextContent, StringComparison.Ordinal);
        Assert.EndsWith(".", cut.Find(".hi-facts").TextContent.Trim(), StringComparison.Ordinal);
    }

    // The board draws three articles a role and «Усі N»; a role with more shows the button, a role with three or fewer does not.
    [Fact]
    public void Index_EndsWithTheLinkToTheGuides()
    {
        var cut = Render<HelpIndexPage>();

        Assert.Equal("/guides", cut.Find(".hi-cross a").GetAttribute("href"));
    }

    [Fact]
    public void Index_ShowsThreeArticlesARole_AndAllOfThemAfterTheButton()
    {
        var cut = Render<HelpIndexPage>();
        var teaching = cut.FindAll(".hi-group").Single(g => g.QuerySelector(".hf-group")!.TextContent.Contains("ВИКЛАДАННЯ", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(3, teaching.QuerySelectorAll("a.hf-link").Length);
        Assert.Equal("Усі " + Services.GetRequiredService<IHelpCatalogue>().OfRole(HelpRole.Teaching).Count + " ›", teaching.QuerySelector("button.hi-all")!.TextContent.Trim());
        var learning = cut.FindAll(".hi-group").Single(g => g.QuerySelector(".hf-group")!.TextContent.Contains("НАВЧАННЯ", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, learning.QuerySelectorAll("a.hf-link").Length);
        Assert.Equal("Усі " + Services.GetRequiredService<IHelpCatalogue>().OfRole(HelpRole.Learning).Count + " ›", learning.QuerySelector("button.hi-all")!.TextContent.Trim());

        teaching.QuerySelector("button.hi-all")!.Click();

        var opened = cut.FindAll(".hi-group").Single(g => g.QuerySelector(".hf-group")!.TextContent.Contains("ВИКЛАДАННЯ", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Services.GetRequiredService<IHelpCatalogue>().OfRole(HelpRole.Teaching).Count, opened.QuerySelectorAll("a.hf-link").Length);
        Assert.Empty(opened.QuerySelectorAll("button.hi-all"));
    }

    // The branch the real catalogue no longer reaches (every role has more than three articles): a role with three or fewer shows them all and no «Усі N».
    [Fact]
    public void Index_ARoleWithThreeArticlesOrFewer_ShowsThemAll_AndNoButton()
    {
        HelpArticle Article(string slug) => new(slug, "Стаття " + slug, "Опис " + slug, HelpRole.Learning, "Розділ", "/me/feed", 1, new DateOnly(2026, 11, 23), [], [new HelpStep(1, "Крок", "Текст", "body", "/me/feed")], string.Empty);
        Services.AddSingleton<IHelpCatalogue>(new FixedCatalogue([Article("a"), Article("b"), Article("c")]));

        var cut = Render<HelpIndexPage>();

        var learning = cut.FindAll(".hi-group").Single(g => g.QuerySelector(".hf-group")!.TextContent.Contains("НАВЧАННЯ", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, learning.QuerySelectorAll("a.hf-link").Length);
        Assert.Empty(learning.QuerySelectorAll("button.hi-all"));
    }

    private sealed class FixedCatalogue(IReadOnlyList<HelpArticle> all) : IHelpCatalogue
    {
        public IReadOnlyList<HelpArticle> All => all;

        public IReadOnlyList<string> Failed => [];

        public HelpArticle? Find(string slug) => all.FirstOrDefault(x => x.Slug == slug);

        public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => [.. all.Where(x => x.Role == role)];

        public HelpArticle? ForRoute(string path) => null;

        public IReadOnlyList<HelpArticle> Search(string query) => string.IsNullOrWhiteSpace(query) ? all : [];
    }

    [Fact]
    public void Index_ListsEveryArticleUnderItsRole_AsLinksToTheirPages()
    {
        var cut = Render<HelpIndexPage>();

        // A group shows its first three and «Усі N ›»; since #11449 the first three are the first by title, so the whole group is opened before the article is looked for.
        while (cut.FindAll("button.hi-all").Count > 0)
            cut.Find("button.hi-all").Click();
        var link = cut.Find("a.hf-link[href='/help/create-series']");
        Assert.Equal("Як створити серію занять", link.QuerySelector("span")!.TextContent.Trim());
        Assert.Contains(cut.FindAll(".hf-group"), g => g.TextContent.Contains("ВИКЛАДАННЯ", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("[aria-current='page']"));
    }

    [Fact]
    public void Index_SearchNarrowsTheListAndSaysWhenNothingMatches()
    {
        var cut = Render<HelpIndexPage>();

        cut.Find("input.hf-search").Input("серію");
        Assert.NotEmpty(cut.FindAll("a.hf-link[href='/help/create-series']"));

        cut.Find("input.hf-search").Input("qqqqqq");
        Assert.Empty(cut.FindAll("a.hf-link"));
        Assert.Contains("Нічого не знайдено", cut.Find(".hf-empty").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Article_ShowsEyebrowTitleMetaAndNumberedSteps()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        Assert.Contains("ВИКЛАДАННЯ · РОЗКЛАД", cut.Find(".hv-eyebrow").TextContent, StringComparison.Ordinal);
        Assert.Equal("Як створити серію занять", cut.Find("h1.hv-title").TextContent.Trim());
        Assert.Equal("4 кроки · 1 хвилина · оновлено 26 груд. 2026", cut.Find(".hv-meta").TextContent.Trim());
        var steps = cut.FindAll("li.hv-step");
        Assert.Equal(4, steps.Count);
        Assert.Equal("1", steps[0].QuerySelector(".hv-num")!.TextContent.Trim());
        Assert.Equal("Відкрийте «Календар» і торкніться «+» на дні", steps[0].QuerySelector(".hv-step-title")!.TextContent.Trim());
    }

    [Fact]
    public void Article_TellsASearchResultItsOwnDescription_NotItsFirstStep()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        var description = cut.FindComponent<PublicPageMeta>().Instance.Description;
        Assert.StartsWith("Як створити серію занять на кілька тижнів", description, StringComparison.Ordinal);
        Assert.DoesNotContain(description!, cut.Find(".hv-step").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Article_MarksTheOpenOneInTheListColumn()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        var open = Assert.Single(cut.FindAll("a.hf-link[aria-current='page']"));
        Assert.Equal("/help/create-series", open.GetAttribute("href"));
    }

    [Fact]
    public void Article_WithoutPictures_ReadsAsTextOnly()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        Assert.Empty(cut.FindAll(".hp-shot"));
    }

    [Fact]
    public void Article_PlacesTheMarkerOnTheCentreOfTheRectangleFromTheRun_ScaledToTheDisplayedPicture()
    {
        // A 780-px-wide clip shown at 300 px: scale 300/780. The control's rectangle (x 600, y 100, 80×60) has its centre at (640, 130) → (246.15, 50).
        _shots.Add(new HelpShot("create-series", 1, 390, "light", "create-series/1-390-light.png", 780, 780, new HelpShotMarker(600, 100, 80, 60)));

        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        var shot = Assert.Single(cut.FindAll(".hp-shot"));
        Assert.Equal("light", shot.GetAttribute("data-scheme"));
        Assert.Equal("390", shot.GetAttribute("data-width"));
        Assert.Equal("/help/shots/create-series/1-390-light.png", shot.QuerySelector("img")!.GetAttribute("src"));
        Assert.Equal("lazy", shot.QuerySelector("img")!.GetAttribute("loading"));
        var dot = shot.QuerySelector("circle.hp-dot")!;
        Assert.Equal("246.15", dot.GetAttribute("cx"));
        Assert.Equal("50", dot.GetAttribute("cy"));
        Assert.Equal("1", shot.QuerySelector("text.hp-num")!.TextContent.Trim());
        Assert.Equal("0 0 300 300", shot.QuerySelector("svg")!.GetAttribute("viewBox"));
    }

    [Fact]
    public void Article_DrawsAllFourVariants_SoTheStylesheetCanPickByWidthAndTheme()
    {
        foreach (var width in new[] { 390, 1440 })
        {
            foreach (var theme in new[] { "light", "dark" })
            {
                _shots.Add(new HelpShot("create-series", 2, width, theme, $"create-series/2-{width}-{theme}.png", 390, 400, new HelpShotMarker(10, 10, 40, 40)));
            }
        }

        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        Assert.Equal(4, cut.FindAll(".hp-shot").Count);
    }

    [Fact]
    public void Article_VoteReplacesTheKeysWithThanks()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));
        Assert.Equal(2, cut.FindAll("button.hv-vote-key").Count);

        cut.FindAll("button.hv-vote-key")[0].Click();

        Assert.Empty(cut.FindAll("button.hv-vote-key"));
        Assert.Equal("Дякуємо за відповідь.", cut.Find(".hv-thanks").TextContent.Trim());
    }

    // Board HelpArticleNotHelped (D52-X28): after «Ні» the plate «Не знайшли відповіді? · Написати ›» — a visitor without sign-in gets the public form and no promise of a conversation,
    // a signed-in reader the form that answers into «Підтримка FlowOS»; «Так» draws none.
    [Fact]
    public void Article_AfterNo_AVisitorWithoutSignIn_IsOfferedThePublicForm_AndNoConversationIsPromised()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        cut.FindAll("button.hv-vote-key")[1].Click();

        var ask = cut.Find(".hv-ask");
        Assert.Equal("Не знайшли відповіді? Напишіть нам.", cut.Find(".hv-ask-text").TextContent.Trim());
        Assert.Equal("/feedback", cut.Find(".hv-ask-key").GetAttribute("href"));
        Assert.DoesNotContain("Підтримка FlowOS", ask.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Article_AfterNo_ASignedInReader_IsOfferedTheFormThatAnswersIntoTheConversation_WithTheArticleAsTheScreen()
    {
        var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("platform_actor_id", Guid.NewGuid().ToString())], "test"));
        var cut = Render<CascadingValue<Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>>>(p => p
            .Add(x => x.Value, Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(user)))
            .AddChildContent<HelpArticlePage>(c => c.Add(x => x.Slug, "create-series")));

        cut.FindAll("button.hv-vote-key")[1].Click();

        Assert.Contains("відповімо в розмові «Підтримка FlowOS»", cut.Find(".hv-ask-text").TextContent, StringComparison.Ordinal);
        var href = cut.Find(".hv-ask-key").GetAttribute("href")!;
        Assert.StartsWith("/me/feedback?screen=", href, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("Довідка: "), href, StringComparison.Ordinal);
    }

    [Fact]
    public void Article_AfterYes_NoAskPlateIsDrawn()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series"));

        cut.FindAll("button.hv-vote-key")[0].Click();

        Assert.NotEmpty(cut.FindAll(".hv-thanks"));
        Assert.Empty(cut.FindAll(".hv-ask"));
    }

    [Fact]
    public void Article_UnknownSlug_SaysSoAndLinksToTheList()
    {
        var cut = Render<HelpArticlePage>(p => p.Add(x => x.Slug, "no-such-article"));

        Assert.Equal("Такої статті немає", cut.Find("h1.hp-missing-title").TextContent.Trim());
        Assert.Equal("/help", cut.Find("a.hp-missing-link").GetAttribute("href"));
        Assert.Empty(cut.FindAll("article.hv"));
    }

    [Fact]
    public void Article_CompactIsTheSheetsVersion_TitleAndStepsOnly()
    {
        var article = new EmbeddedHelpCatalogue(typeof(EmbeddedHelpCatalogue).Assembly).Find("create-series")!;

        var cut = Render<HelpArticleView>(p => p.Add(x => x.Article, article).Add(x => x.Compact, true));

        Assert.Equal(4, cut.FindAll("li.hv-step").Count);
        Assert.Empty(cut.FindAll(".hv-eyebrow"));
        Assert.Empty(cut.FindAll(".hv-meta"));
        Assert.Empty(cut.FindAll(".hv-vote"));
        Assert.Empty(cut.FindAll(".hv-next"));
    }

    private sealed class FakeShots : IHelpShotCatalogue
    {
        private readonly List<HelpShot> _all = [];

        public string? Window => _all.Count == 0 ? null : "test";

        public void Add(HelpShot shot) => _all.Add(shot);

        public IReadOnlyList<HelpShot> For(string slug, int step) => [.. _all.Where(s => s.Slug == slug && s.Step == step)];
    }
}
