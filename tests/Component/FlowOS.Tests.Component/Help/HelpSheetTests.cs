using System.Globalization;
using Bunit;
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
        Services.AddSingleton<IHelpCatalogue>(new EmbeddedHelpCatalogue(typeof(HelpArticle).Assembly));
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
    public void ForRoute_FindsTheArticleOfThePage_IgnoringQueryCaseAndTrailingSlash(string path)
    {
        Assert.Equal("create-series", Services.GetRequiredService<IHelpCatalogue>().ForRoute(path)?.Slug);
    }

    [Fact]
    public void ForRoute_FindsAnArticleThroughOneOfItsStepsPages()
    {
        Assert.Equal("create-series", Services.GetRequiredService<IHelpCatalogue>().ForRoute("/admin/schedule/new")?.Slug);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("")]
    [InlineData("/admin/schedule/new/extra")]
    [InlineData("/me/feed")]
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
