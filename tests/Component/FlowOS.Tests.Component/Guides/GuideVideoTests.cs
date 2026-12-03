// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Guides;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component.Guides;

// #12020 (boards Guide, DeskGuide, GuideVideoStates) — the how-to clip and the role card of a guide: the two directives, what the page draws for them, and the call that hands the clip to guide-video.js.
public sealed class GuideVideoTests : FlowOSTestContext
{
    private const string Header = "---\ntitle: Йога на Подолі\ndescription: D\nupdated: 2026-12-03\nstatus: published\n---\n";
    private const string Video = ":::video g1-guest-books\nГість обирає заняття.\n:::\n";
    private const string Learners = ":::cta learners\nВедете заняття?\nДодайте свій простір.\n:::\n";

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly BunitJSModuleInterop _module;

    public GuideVideoTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        _module = JSInterop.SetupModule($"./js/guide-video.js?v={FlowOS.Web.AssetVersion.Current}");
        _module.SetupVoid("attach", _ => true).SetVoidResult();
        _module.SetupVoid("detach", _ => true).SetVoidResult();
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private sealed class Catalogue(Guide guide) : IGuideCatalogue
    {
        public IReadOnlyList<Guide> All => [guide];

        public IReadOnlyList<string> Failed => [];

        public Guide? Find(string slug) => slug == guide.Slug ? guide : null;
    }

    private IRenderedComponent<GuidePage> Page(string body)
    {
        Services.AddSingleton<IGuideCatalogue>(new Catalogue(GuideParser.Parse("yoga", Header + body)));
        return Render<GuidePage>(p => p.Add(c => c.Slug, "yoga"));
    }

    [Fact]
    public void TheDirectives_ReadAClipWithItsCaption_AndARoleCardWithItsHeadingAndSentence()
    {
        var guide = GuideParser.Parse("g", Header + "Lead.\n\n" + Video + "\n" + Learners);

        Assert.Equal(new GuideVideoBlock("g1-guest-books", "Гість обирає заняття."), guide.Blocks[1]);
        Assert.Equal(new GuideCallBlock(GuideAudience.Learners, "Ведете заняття?", "Додайте свій простір."), guide.Blocks[2]);
        Assert.Equal(GuideAudience.Teachers, Assert.IsType<GuideCallBlock>(GuideParser.Parse("g", Header + Learners.Replace("learners", "teachers")).Blocks[0]).Audience);
    }

    [Theory]
    [InlineData(":::video not-shipped\nCaption.\n:::\n")]
    [InlineData(":::video\nCaption.\n:::\n")]
    [InlineData(":::video g1-guest-books extra\nCaption.\n:::\n")]
    [InlineData(":::video g1-guest-books\n:::\n")]
    [InlineData(":::video g1-guest-books\nOne.\nTwo.\n:::\n")]
    [InlineData(":::video g1-guest-books\nCaption.\n")]
    [InlineData(":::cta everyone\nH.\nT.\n:::\n")]
    [InlineData(":::cta learners\nOnly a heading.\n:::\n")]
    [InlineData(":::cta learners\nH.\nT.\n:::\n\n:::cta teachers\nH.\nT.\n:::\n")]
    [InlineData(":::\n")]
    public void ABrokenClipOrCard_IsRefused_NotHalfRead(string body) =>
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", Header + body));

    [Fact]
    public void EveryKnownClip_IsShipped_WithItsPoster()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FlowOS.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var wwwroot = Path.Combine(root.FullName, "src", "Web", "FlowOS.Web", "wwwroot");

        Assert.NotEmpty(GuideClips.Known);
        foreach (var clip in GuideClips.Known)
        {
            Assert.True(File.Exists(wwwroot + GuideClips.Video(clip).Replace('/', Path.DirectorySeparatorChar)), clip + ".mp4");
            Assert.True(File.Exists(wwwroot + GuideClips.Poster(clip).Replace('/', Path.DirectorySeparatorChar)), clip + ".jpg");
        }
    }

    [Fact]
    public void TheClip_IsMutedLoopingInline_LoadsNothingBeforeItIsOnScreen_AndItsCaptionIsItsName()
    {
        var cut = Page("Lead.\n\n" + Video);

        var video = cut.Find("figure.gv video");
        Assert.Equal("/media/guides/g1-guest-books.mp4", video.GetAttribute("src"));
        Assert.Equal("/media/guides/g1-guest-books.jpg", video.GetAttribute("poster"));
        Assert.Equal("none", video.GetAttribute("preload"));
        Assert.True(video.HasAttribute("muted") && video.HasAttribute("loop") && video.HasAttribute("playsinline"));
        Assert.False(video.HasAttribute("autoplay") || video.HasAttribute("controls"));
        Assert.Equal("Гість обирає заняття.", video.GetAttribute("aria-label"));
        Assert.Equal("Гість обирає заняття.", cut.Find("figure.gv figcaption").TextContent);

        var play = cut.Find("figure.gv [data-guide-video-play]");
        Assert.True(play.HasAttribute("hidden"));
        Assert.Equal("Відтворити ролик", play.GetAttribute("aria-label"));
    }

    [Fact]
    public void TheClip_IsHandedToTheScript_WithTheGuideAndTheClip_ForItsEvents()
    {
        Page(Video);

        var attach = Assert.Single(_module.Invocations, i => i.Identifier == "attach");
        Assert.Equal(["yoga", "g1-guest-books"], attach.Arguments.Skip(1));
    }

    [Fact]
    public void ALearnersGuide_EndsWithAddASpace_CountedAsACtaClick()
    {
        var cut = Page("Lead.\n\n" + Learners);

        Assert.Equal("Викладачам і просторам", cut.Find(".gd-call-kicker").TextContent);
        Assert.Equal("Ведете заняття?", cut.Find(".gd-call-h").TextContent);
        Assert.Equal("Додайте свій простір.", cut.Find(".gd-call-text").TextContent);
        var key = cut.Find("a.gd-call-key");
        Assert.Equal("Додати простір", key.TextContent);
        Assert.Equal("/account/sign-in?intent=host", key.GetAttribute("href"));
        Assert.Equal(("cta_click", "yoga", "add_space"), (key.GetAttribute("data-track-click"), key.GetAttribute("data-track-click-guide"), key.GetAttribute("data-track-click-cta")));
    }

    [Fact]
    public void AGuideForTeachersAndSpaces_EndsWithStartFree()
    {
        var cut = Page(Learners.Replace("learners", "teachers"));

        var key = Assert.Single(cut.FindAll("a.gd-call-key"));
        Assert.Equal("Почати безкоштовно", key.TextContent);
        Assert.Equal("/account/sign-in?intent=teach", key.GetAttribute("href"));
        Assert.Equal("start_free", key.GetAttribute("data-track-click-cta"));
    }

    // #12023 — a guide for space owners: the board's «Почати безкоштовно» card, leading to the space sign-up rather than the teacher's.
    [Fact]
    public void AGuideForSpaces_EndsWithStartFree_LeadingToTheSpaceSignUp()
    {
        var cut = Page(Learners.Replace("learners", "spaces"));

        var key = Assert.Single(cut.FindAll("a.gd-call-key"));
        Assert.Equal("Почати безкоштовно", key.TextContent);
        Assert.Equal("/account/sign-in?intent=host", key.GetAttribute("href"));
        Assert.Equal("start_free", key.GetAttribute("data-track-click-cta"));
    }

    [Fact]
    public void AGuideWithNeither_DrawsNoClipAndNoCard()
    {
        var cut = Page("Lead.\n");

        Assert.Empty(cut.FindAll("figure.gv"));
        Assert.Empty(cut.FindAll(".gd-call"));
        Assert.Empty(_module.Invocations);
    }
}
