using System.Globalization;
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Help;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component.Help;

// #9893 (D52-H3) layer 2 — canon: docs/ui/pages/help/spec.md → «The «?» key and the sheet»; board HelpSheet.
public sealed class HelpSheetTests : FlowOSTestContext
{
    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly HelpSheetState _state = new();

    public HelpSheetTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        Services.AddSingleton<IHelpCatalogue>(new EmbeddedHelpCatalogue(typeof(EmbeddedHelpCatalogue).Assembly));
        Services.AddSingleton<IHelpShotCatalogue>(new NoShots());
        Services.AddSingleton(_state);
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private void At(string path) => Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(path);

    [Theory]
    [InlineData("/calendar")]
    [InlineData("/calendar?view=week")]
    [InlineData("/calendar/")]
    [InlineData("/CALENDAR")]
    public void ForRoute_FindsTheArticleOfThePage_IgnoringExtraQueryCaseAndTrailingSlash(string path)
    {
        Assert.Equal("create-series", Services.GetRequiredService<IHelpCatalogue>().ForRoute(path)?.Slug);
    }

    [Theory]
    [InlineData("/admin/schedule/new", "create-class")]
    [InlineData("/me/feed?group=payments", "accept-payment")]
    [InlineData("/me/feed?group=payments&view=all", "accept-payment")]
    [InlineData("/me/feed?group=memberships", "sell-membership")]
    [InlineData("/s/demo-stand/classes", "book-a-class")]
    [InlineData("/s/another-studio/classes", "book-a-class")]
    [InlineData("/s/demo-stand", "gift-membership")]
    [InlineData("/practitioner/find-hall", "find-hall")]
    [InlineData("/settings?place=space&active=integrations", "connect-telegram")]
    [InlineData("/settings?place=space", "connect-telegram")]
    public void ForRoute_FindsTheArticleOfEachPage_ATemplateAndAQueryIncluded(string path, string slug)
    {
        Assert.Equal(slug, Services.GetRequiredService<IHelpCatalogue>().ForRoute(path)?.Slug);
    }

    [Theory]
    [InlineData("/me/feed")]
    [InlineData("/me/feed?group=clients")]
    [InlineData("/settings")]
    [InlineData("/s/demo-stand/shop")]
    public void ForRoute_AQueryTheArticleNamesMustBeOnThePage(string path)
    {
        Assert.Null(Services.GetRequiredService<IHelpCatalogue>().ForRoute(path));
    }

    [Fact]
    public void ForRoute_AnArticlesOwnRouteWinsOverAnotherArticlesStepRoute()
    {
        // create-series has steps on /admin/schedule/new, but create-class IS that page's article.
        Assert.Equal("create-class", Services.GetRequiredService<IHelpCatalogue>().ForRoute("/admin/schedule/new")?.Slug);
        Assert.Equal("create-series", Services.GetRequiredService<IHelpCatalogue>().ForRoute("/calendar")?.Slug);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("")]
    [InlineData("/admin/schedule/new/extra")]
    public void ForRoute_IsNullForAPageNoArticleSpeaksOf(string path)
    {
        Assert.Null(Services.GetRequiredService<IHelpCatalogue>().ForRoute(path));
    }

    [Fact]
    public void Key_IsDrawnOnAPageWithAnArticle_AndOpensTheSheetOfThatArticle()
    {
        At("/calendar");

        var cut = Render<FlowHelpKey>();
        var key = cut.Find("button.fhk");
        Assert.Equal("false", key.GetAttribute("aria-expanded"));
        Assert.Equal("Довідка про цю сторінку", key.GetAttribute("aria-label"));
        Assert.Equal("?", key.TextContent.Trim());

        key.Click();

        Assert.Equal("create-series", _state.OpenSlug);
        Assert.Equal("true", cut.Find("button.fhk").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Key_IsNotDrawnOnAPageNoArticleSpeaksOf()
    {
        At("/me/feed");

        var cut = Render<FlowHelpKey>();

        Assert.Empty(cut.FindAll("button.fhk"));
    }

    [Fact]
    public void Key_FollowsANavigation_AndAnOpenSheetClosesWithIt()
    {
        At("/me/feed");
        var cut = Render<FlowHelpKey>();
        Assert.Empty(cut.FindAll("button.fhk"));

        At("/calendar");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fhk")));
        _state.Open("create-series");

        At("/me/feed");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.fhk")));
        Assert.Null(_state.OpenSlug);
    }

    // Board DeskHelpPanel (owner 19.11, variant c): on ≥1024 the key stands in the page head and a second press closes the help panel it opened.
    [Fact]
    public void Key_ASecondPressClosesTheSheetItOpened()
    {
        At("/calendar");
        var cut = Render<FlowHelpKey>();

        cut.Find("button.fhk").Click();
        Assert.Equal("create-series", _state.OpenSlug);

        cut.Find("button.fhk").Click();

        Assert.Null(_state.OpenSlug);
        Assert.Equal("false", cut.Find("button.fhk").GetAttribute("aria-expanded"));
    }

    // Owner 11.12 (#10828 layer 3c, option 1): from 1024 px the key stands in the page's own head row, left of the page's keys.
    [Fact]
    public void HeadKey_IsTheSameKeyInItsOwnHolder()
    {
        At("/calendar");
        var cut = Render<FlowHelpKey>(p => p.Add(k => k.Head, true));

        Assert.Single(cut.Find(".fhk-head").QuerySelectorAll("button.fhk"));
    }

    [Fact]
    public void Key_WithoutHead_HasNoHeadHolder()
    {
        At("/calendar");
        var cut = Render<FlowHelpKey>();

        Assert.Empty(cut.FindAll(".fhk-head"));
        Assert.Single(cut.FindAll("button.fhk"));
    }

    [Fact]
    public void HeadActions_LeadWithTheHelpKey_LeftOfThePageKeys()
    {
        At("/calendar");
        var cut = Render<FlowHeadActions>(p => p.Add(a => a.Actions, [new DockPageAction("Заняття", "plus", Href: "/admin/schedule/new")]));

        var first = cut.Find(".fha").FirstElementChild!;
        Assert.Contains("fhk-head", first.ClassName);
        Assert.Single(cut.FindAll(".fha-cell"));
    }

    // #10828 layer 3c-2: FlowCreatePanel draws the head key at the right of its title, in the same row, on a page an article speaks of.
    [Fact]
    public void CreatePanel_DrawsTheHelpKeyInItsTitleRow()
    {
        At("/admin/schedule/new");
        var cut = Render<FlowCreatePanel>(p => p
            .Add(c => c.Title, "Нове заняття")
            .Add(c => c.ParentLabel, "Назад")
            .Add(c => c.ParentHref, "/back")
            .Add(c => c.ChildContent, (Microsoft.AspNetCore.Components.RenderFragment)(b => b.AddMarkupContent(0, "<p>body</p>"))));

        var row = cut.Find(".flow-create-titlerow");
        Assert.NotNull(row.QuerySelector("h1.flow-create-title"));
        Assert.Single(row.QuerySelectorAll(".fhk-head button.fhk"));
    }

    [Fact]
    public void HeadActions_OnAPageNoArticleSpeaksOf_HaveNoHelpKey()
    {
        At("/me/feed");
        var cut = Render<FlowHeadActions>(p => p.Add(a => a.Actions, [new DockPageAction("Заняття", "plus", Href: "/admin/schedule/new")]));

        Assert.Empty(cut.FindAll("button.fhk"));
        Assert.Single(cut.FindAll(".fha-cell"));
    }

    [Fact]
    public void Sheet_IsNothingUntilOpened()
    {
        var cut = Render<HelpSheet>();

        Assert.Empty(cut.FindAll(".hsh-body"));
    }

    [Fact]
    public void Sheet_ShowsTheEyebrow_TheLinkToTheFullArticle_TheTitleAndTheSteps_ButNoVoteOrMeta()
    {
        var cut = Render<HelpSheet>();

        _state.Open("create-series");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hsh-body")));
        Assert.Equal("ДОВІДКА", cut.Find(".hsh-eyebrow").TextContent.Trim());
        var full = cut.Find("a.hsh-full");
        Assert.Equal("/help/create-series", full.GetAttribute("href"));
        Assert.Equal("Відкрити повністю ›", full.TextContent.Trim());
        Assert.Equal("Як створити серію занять", cut.Find("h1.hv-title").TextContent.Trim());
        Assert.Equal(4, cut.FindAll("li.hv-step").Count);
        Assert.Empty(cut.FindAll(".hv-meta"));
        Assert.Empty(cut.FindAll(".hv-vote"));
    }

    [Fact]
    public void Sheet_ClosesWhenTheStateCloses()
    {
        var cut = Render<HelpSheet>();
        _state.Open("create-series");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".hsh-body")));

        _state.Close();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".hsh-body")));
    }

    [Fact]
    public void Sheet_AnUnknownSlugDrawsNothing()
    {
        var cut = Render<HelpSheet>();

        _state.Open("no-such-article");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".hsh-body")));
    }

    private sealed class NoShots : IHelpShotCatalogue
    {
        public string? Window => null;

        public IReadOnlyList<HelpShot> For(string slug, int step) => [];
    }
}
