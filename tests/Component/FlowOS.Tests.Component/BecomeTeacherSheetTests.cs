// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8497 — the BecomeTeacher sheet (boards BecomeTeacher*, DeskBecomeTeacher*). A teacher is a platform actor, so the
// only identity the sheet reads is the actor id: there is no tenant anywhere in it.
public sealed class BecomeTeacherSheetTests : FlowOSTestContext
{
    private readonly Guid _actor = Guid.NewGuid();
    private readonly ITeacherActivationClient _client = Substitute.For<ITeacherActivationClient>();

    public BecomeTeacherSheetTests()
    {
        _client.CheckSlugAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TeacherSlugCheck(TeacherSlugVerdict.Free, null, null));
        Services.AddSingleton(_client);

        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetDisciplineTaxonomy().Returns([new DisciplineTaxonomyEntry("Vinyasa", "Wood"), new DisciplineTaxonomyEntry("Guitar", "Fire")]);
        Services.AddSingleton(practitioners);
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson("""
            { "version": "v1", "cities": [
              { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] },
              { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
            """));
    }

    private IRenderedComponent<BecomeTeacherSheet> RenderSheet(Action<ComponentParameterCollectionBuilder<BecomeTeacherSheet>>? configure = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, _actor.ToString())], "test"));
        return Render<BecomeTeacherSheet>(p =>
        {
            p.AddCascadingValue(Task.FromResult(new AuthenticationState(user)));
            p.Add(c => c.DisplayName, "Olena Koval");
            configure?.Invoke(p);
        });
    }

    private static string Hidden(IRenderedComponent<BecomeTeacherSheet> cut, string name) =>
        cut.Find($"input[type=hidden][name={name}]").GetAttribute("value")!;

    [Fact]
    public void TheAddressIsDerivedFromTheNameAndCheckedForTheActor()
    {
        var cut = RenderSheet();

        Assert.Equal("olena-koval", Hidden(cut, "slug"));
        _client.Received().CheckSlugAsync(new PlatformActorId(_actor), "olena-koval", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ThreeLineRows_AreShownInTheBoardsOrder()
    {
        var cut = RenderSheet();

        var labels = cut.FindAll(".bt-row .bt-label").Select(l => l.TextContent).ToArray();
        Assert.Equal(["What you teach", "Public page", "Where"], labels);
        Assert.Contains("free ✓", cut.Find(".bt-state").TextContent);
    }

    [Fact]
    public void OpeningTheAddressRow_ShowsThePrefixTheFreeLineAndTheWarning()
    {
        var cut = RenderSheet();

        cut.FindAll(".bt-row").Single(r => r.TextContent.Contains("Public page")).Click();

        Assert.Equal("flowos.in.ua/p/", cut.Find(".bt-prefix").TextContent);
        Assert.Contains("Address is free ✓", cut.Find(".bt-msg--ok").TextContent);
        Assert.Contains("old links will stop working", cut.Find(".bt-note").TextContent);
    }

    [Fact]
    public void ATakenAddress_OffersAVariantThatCanBeTakenWithOneTap()
    {
        _client.CheckSlugAsync(Arg.Any<PlatformActorId>(), "olena-koval", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TeacherSlugCheck(TeacherSlugVerdict.Taken, null, "olena-koval-kyiv"));
        var cut = RenderSheet();

        // The row opened by itself (DEC-414 rule 3): the address is taken.
        cut.WaitForAssertion(() => Assert.Contains("This address is already taken.", cut.Find(".bt-msg--err").TextContent));
        cut.InvokeAsync(() => cut.Find(".bt-suggest").Click());

        cut.WaitForAssertion(() => Assert.Equal("olena-koval-kyiv", Hidden(cut, "slug")));
    }

    // DEC-414 rule 3: a derived address that cannot be taken opens the row by itself, with the reason and the free one — nobody has to find the row first.
    [Fact]
    public void ADerivedAddressThatIsTaken_OpensTheRowByItself_WithTheReasonAndTheSuggestion()
    {
        _client.CheckSlugAsync(Arg.Any<PlatformActorId>(), "olena-koval", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TeacherSlugCheck(TeacherSlugVerdict.Taken, null, "olena-koval-kyiv"));

        var cut = RenderSheet();

        cut.WaitForAssertion(() => Assert.Contains("This address is already taken.", cut.Find(".bt-msg--err").TextContent));
        Assert.Single(cut.FindAll(".bt-suggest"));
        Assert.Single(cut.FindAll("#bt-slug"));
    }

    // The positive control of the above: a free derived address leaves the row closed.
    [Fact]
    public void ADerivedAddressThatIsFree_LeavesTheRowClosed()
    {
        var cut = RenderSheet();

        cut.WaitForAssertion(() => Assert.Equal("olena-koval", Hidden(cut, "slug")));
        Assert.Empty(cut.FindAll("#bt-slug"));
    }

    [Fact]
    public void ABadShape_SaysTheFormatRuleInOneLine()
    {
        _client.CheckSlugAsync(Arg.Any<PlatformActorId>(), "ok", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TeacherSlugCheck(TeacherSlugVerdict.Invalid, "practitioner.slug_length_invalid", null));
        var cut = RenderSheet();
        cut.FindAll(".bt-row").Single(r => r.TextContent.Contains("Public page")).Click();

        cut.Find("#bt-slug").Input("ok");

        cut.WaitForAssertion(() =>
            Assert.Equal("Latin letters, digits and hyphens only, from 3 characters", cut.Find(".bt-msg--err").TextContent.Trim()));
    }

    [Fact]
    public void ARefusedPost_ReopensTheAddressRowAndKeepsTheRest()
    {
        var cut = RenderSheet(p =>
        {
            p.Add(c => c.ReturnedSlugTaken, true);
            p.Add(c => c.ReturnedSlug, "olena-koval");
            p.Add(c => c.ReturnedCity, "Київ");
            p.Add(c => c.ReturnedDisciplines, ["Vinyasa"]);
        });

        Assert.Contains("While you were filling this in, the address was taken.", cut.Find(".bt-msg--err").TextContent);
        Assert.Equal("Київ", Hidden(cut, "city"));
        Assert.Equal("Vinyasa", Hidden(cut, "discipline"));
    }

    [Fact]
    public void TheCityIsFreeText_SuggestionsAreOnlyAHint()
    {
        var cut = RenderSheet();
        cut.FindAll(".bt-row").Single(r => r.TextContent.StartsWith("Where")).Click();

        // D52-X63d (2) — the hints are the catalogue's cities, not a list kept in a resource.
        cut.Find("#bt-city").Input("Ки");
        cut.WaitForAssertion(() => Assert.Equal("їв", cut.Find(".bt-city .bt-city-rest").TextContent));
        cut.Find("#bt-city").Input("Ль");
        cut.WaitForAssertion(() => Assert.Equal("вів", cut.Find(".bt-city .bt-city-rest").TextContent));

        cut.Find("#bt-city").Input("Малий Тростянець");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".bt-city")));
        Assert.Equal("Малий Тростянець", Hidden(cut, "city"));
    }

    [Fact]
    public void TheSheetPostsToTheEndpointThatRefreshesTheCookie()
    {
        var cut = RenderSheet();

        var form = cut.Find("form#bt-form");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.Equal("/account/activate-teacher", form.GetAttribute("action"));
    }

    [Fact]
    public void TheConfirmKeyIsActive_AndWithNothingChosenShowsWhatIsMissingUnderTheRows()
    {
        var cut = RenderSheet();

        Assert.False(cut.Find("button.bt-confirm").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".ffe"));

        cut.Find("button.bt-confirm").Click();

        Assert.Single(cut.FindAll("#bt-disc-err"));
        Assert.Single(cut.FindAll("#bt-city-err"));
        Assert.Empty(cut.FindAll("#bt-slug-err"));
        Assert.Single(cut.FindAll("[data-testid=form-summary]"));
    }
}
