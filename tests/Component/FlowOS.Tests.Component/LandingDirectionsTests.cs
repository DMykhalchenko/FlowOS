using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 layer 4/4 — «Напрями» (W20-06, boards LandingDirections / LandingPhoneDirections): nine directions from ONE list, each
// leading to the catalogue filtered by it (/practitioners?dir=, #7687), «Для кого» with the four dashed audiences, and the
// card for a skill that is in no list. Dark behind Release.Landing.Directions.
public sealed class LandingDirectionsTests : FlowOSTestContext
{
    private void FlagOn() =>
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LandingDirections));

    [Fact]
    public void WithTheFlagOff_TheSectionIsNotOnThePage()
    {
        var cut = Render<LandingDirections>();

        Assert.Empty(cut.FindAll("#lp-directions"));
        Assert.DoesNotContain("lp-directions", Render<Home>().Markup);
    }

    [Fact]
    public void WithTheFlagOn_NineDirections_LeadToTheCatalogueByTheirKeys_InTheBoardsOrder()
    {
        FlagOn();

        var cut = Render<LandingDirections>();

        var links = cut.FindAll(".ld-link");
        Assert.Equal(9, links.Count);
        Assert.Equal(
            ["movement-body", "psychological-support", "first-aid-safety", "rehabilitation", "music", "arts-crafts", "languages", "mind-breath", "skills"],
            links.Select(a => a.GetAttribute("href")!.Replace("/practitioners?dir=", string.Empty)));
        Assert.Equal(Enumerable.Range(1, 9).Select(n => Localizer($"Home.Dir{n}Name")), links.Select(a => a.QuerySelector(".ld-name")!.TextContent));
    }

    [Fact]
    public void WithTheClassDoorsAndTheCatalogueOn_EveryTileLeadsToTheDirectionsOwnPage()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LandingDirections, ReleaseFlags.LandingClassDoors, ReleaseFlags.ClassesCatalogue));

        var markup = Render<LandingDirections>().Markup;

        Assert.Contains("href=\"/classes/kyiv/movement-body\"", markup);
        Assert.Contains("href=\"/classes/kyiv/music\"", markup);
        Assert.DoesNotContain("practitioners?dir=", markup);
    }

    [Fact]
    public void EveryDirection_HasANameAndALine_ThatAreNotTheirOwnKeys_AndNoNumberOnATile()
    {
        FlagOn();

        var cut = Render<LandingDirections>();

        Assert.All(cut.FindAll(".ld-link"), a =>
        {
            Assert.DoesNotContain("Home.Dir", a.TextContent);
            Assert.False(string.IsNullOrWhiteSpace(a.QuerySelector(".ld-lines")!.TextContent));
            Assert.DoesNotMatch("[0-9]", a.QuerySelector(".ld-name")!.TextContent);
        });
    }

    [Fact]
    public void OnlyThePsychologicalSupportCard_CarriesTheSpecialistNote()
    {
        FlagOn();

        var cut = Render<LandingDirections>();

        var notes = cut.FindAll(".ld-note");
        Assert.Single(notes);
        Assert.Equal(Localizer("Home.Dir2Name"), notes[0].ParentElement!.QuerySelector(".ld-name")!.TextContent);
    }

    // D51-L5 / D51-L6 (#7673, layer 9, R11) — the dashes come off together with the confidential-class rule, and the tile's note loses its «soon».
    [Fact]
    public void WithTheConfidentialClassRuleOn_NoAudienceIsDashed_AndTheTileNoteHasNoSoon()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LandingDirections, ReleaseFlags.SchedulingConfidentialClass));

        var cut = Render<LandingDirections>();

        Assert.Equal(9, cut.FindAll(".ld-chip").Count);
        Assert.Empty(cut.FindAll(".ld-chip--soon"));
        Assert.Empty(cut.FindAll(".ld-aud-legend"));
        Assert.Equal(Localizer("Home.Dir2NoteOpen"), cut.FindAll(".ld-note").Single().TextContent);
        Assert.DoesNotContain(Localizer("Home.Dir2Note"), cut.Markup);
    }

    [Fact]
    public void TheAudiences_AreNine_AndTheLastFourAreDashed()
    {
        FlagOn();

        var cut = Render<LandingDirections>();

        var chips = cut.FindAll(".ld-chip");
        Assert.Equal(9, chips.Count);
        Assert.Equal(4, cut.FindAll(".ld-chip--soon").Count);
        Assert.All(chips.Skip(5), c => Assert.Contains("ld-chip--soon", c.ClassList));
        Assert.All(chips.Take(5), c => Assert.DoesNotContain("ld-chip--soon", c.ClassList));
    }

    [Fact]
    public void TheClosingCard_AndThePhoneLine_BothLeadToTheTeacherDoor()
    {
        FlagOn();

        var cut = Render<LandingDirections>();

        Assert.Equal("/account/sign-in?intent=teach", cut.Find(".ld-custom-cta").GetAttribute("href"));
        Assert.Equal("/account/sign-in?intent=teach", cut.Find(".ld-custom-link").GetAttribute("href"));
    }

    [Fact]
    public void TheHome_CarriesTheSection_BeforeTheTools()
    {
        FlagOn();

        var html = Render<Home>().Markup;

        Assert.True(html.IndexOf("id=\"lp-directions\"", StringComparison.Ordinal) is var d and > 0
            && d < html.IndexOf("id=\"lp-tools\"", StringComparison.Ordinal));
    }

    private string Localizer(string key) => Services.GetRequiredService<IStringLocalizer<PublicResource>>()[key].Value;
}
