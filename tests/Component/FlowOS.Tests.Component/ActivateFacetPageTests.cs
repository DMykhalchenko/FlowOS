// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Account;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Layer 2/4 of #11308 (the hotspot «ActivateFacetPage.PrepareSheetAsync», 0 % of it ran): the page reads the person's name once, and a teacher activation the server refused
// (#8497: the address was taken while the form was open) comes back in the query and reopens the sheet on the address row.
public sealed class ActivateFacetPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly Guid _actor = Guid.NewGuid();
    private readonly IStudentClient _students = Substitute.For<IStudentClient>();

    public ActivateFacetPageTests()
    {
        Services.AddSingleton(_students);
        Services.AddSingleton(Substitute.For<ITeacherActivationClient>());

        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetDisciplineTaxonomy().Returns([new DisciplineTaxonomyEntry("Vinyasa", "Wood"), new DisciplineTaxonomyEntry("Guitar", "Fire")]);
        Services.AddSingleton(practitioners);

        // An opened sheet asks the browser whether it is a phone-width screen.
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(true);
    }

    private void TheProfileSays(string? displayName) =>
        _students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(displayName is null ? null : new StudentProfileDto(Guid.NewGuid(), _actor, displayName, "Active", [], false, null, Anchor));

    // The query the server sends the person back with is read from the address, so the address is set before the page renders.
    private IRenderedComponent<ActivateFacetPage> RenderPage(string query = "", bool signedIn = true)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/activate" + query);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, _actor.ToString())], "test"));
        return Render<ActivateFacetPage>(p =>
        {
            if (signedIn)
                p.AddCascadingValue(Task.FromResult(new AuthenticationState(user)));
        });
    }

    [Fact]
    public void TheTitleGreetsTheFirstNameOnly_FromTheOwnProfile()
    {
        ViewAs(AppFacet.Student);
        TheProfileSays("Олена Коваль");

        var title = RenderPage().Find(".activate-title").TextContent;

        Assert.Contains("Олена", title);
        Assert.DoesNotContain("Коваль", title);
    }

    [Fact]
    public void WithNoProfile_TheTitleGreetsNobodyByName()
    {
        ViewAs(AppFacet.Student);
        TheProfileSays(null);

        var title = RenderPage().Find(".activate-title").TextContent;

        Assert.DoesNotContain("Олена", title);
        Assert.NotEmpty(title.Trim());
    }

    [Fact]
    public void TheNameIsReadOnce_NotOnEveryRenderOfTheParameters()
    {
        ViewAs(AppFacet.Student);
        TheProfileSays("Олена Коваль");
        var cut = RenderPage();

        cut.Render(_ => { });
        cut.Render(_ => { });

        _students.Received(1).GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void WithoutASignedInPerson_NothingIsAskedOfTheProfile()
    {
        ViewAs(AppFacet.Student);

        RenderPage(signedIn: false);

        _students.DidNotReceive().GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ARefusedActivation_ForATakenAddress_ReopensTheSheetWithEverythingTheFormHeld()
    {
        ViewAs(AppFacet.Host);
        TheProfileSays("Олена Коваль");

        var cut = RenderPage("?teacher=slug_taken&slug=olena&city=Kyiv&discipline=Vinyasa&discipline=Guitar");
        var sheet = cut.FindComponent<BecomeTeacherSheet>().Instance;

        Assert.Contains("activate-facet-page--teaching", cut.Find(".activate-facet-page").ClassList);
        Assert.Contains("is-open", cut.Find(".activate-sheet").ClassList);
        Assert.True(sheet.ReturnedSlugTaken);
        Assert.False(sheet.ReturnedFailed);
        Assert.Equal("olena", sheet.ReturnedSlug);
        Assert.Equal("Kyiv", sheet.ReturnedCity);
        Assert.Equal(["Vinyasa", "Guitar"], sheet.ReturnedDisciplines);
    }

    [Fact]
    public void ARefusedActivation_ThatFailed_ReopensTheSheetWithTheFailureAndNotTheTakenAddress()
    {
        ViewAs(AppFacet.Host);
        TheProfileSays("Олена Коваль");

        var cut = RenderPage("?teacher=failed&slug=olena");
        var sheet = cut.FindComponent<BecomeTeacherSheet>().Instance;

        Assert.Contains("is-open", cut.Find(".activate-sheet").ClassList);
        Assert.True(sheet.ReturnedFailed);
        Assert.False(sheet.ReturnedSlugTaken);
        Assert.Equal("olena", sheet.ReturnedSlug);
        Assert.Null(sheet.ReturnedCity);
        Assert.Empty(sheet.ReturnedDisciplines);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?teacher=ok")]
    [InlineData("?slug=olena&city=Kyiv")]
    public void WithNoRefusalInTheQuery_TheSheetIsReadyButClosed(string query)
    {
        ViewAs(AppFacet.Host);
        TheProfileSays("Олена Коваль");

        var cut = RenderPage(query);
        var sheet = cut.FindComponent<BecomeTeacherSheet>().Instance;

        Assert.DoesNotContain("is-open", cut.Find(".activate-sheet").ClassList);
        Assert.DoesNotContain("activate-facet-page--teaching", cut.Find(".activate-facet-page").ClassList);
        Assert.False(sheet.ReturnedSlugTaken);
        Assert.False(sheet.ReturnedFailed);
        Assert.Null(sheet.ReturnedSlug);
    }

    // A person who is already a teacher has no sheet to reopen: the refusal in the address is ignored, and the name is still read for the title.
    [Fact]
    public void ATeacherAlready_GetsNoSheet_WhateverTheQuerySays()
    {
        ViewAs(AppFacet.Teacher);
        TheProfileSays("Олена Коваль");

        var cut = RenderPage("?teacher=slug_taken&slug=olena");

        Assert.Empty(cut.FindAll(".activate-sheet"));
        Assert.Empty(cut.FindComponents<BecomeTeacherSheet>());
        _students.Received(1).GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }
}
