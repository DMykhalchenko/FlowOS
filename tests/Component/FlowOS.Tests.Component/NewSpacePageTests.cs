// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7359 — the entry «Новий простір» of the premises wizard: dark behind Release.Spaces.PremisesWizard. Off, the page answers as an unknown address; on, it
// is the five-step wizard. Staging runs the flag ON, production OFF, so both states are tested.
public sealed class NewSpacePageTests : FlowOSTestContext
{
    public NewSpacePageTests()
    {
        Services.AddSingleton<FlowOS.Web.Admin.IPremisesClient>(new PremisesWizardHostTests.FakePremisesClient());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPremisesHallCreator>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPremisesSpaceCreator>());
        Services.AddScoped<FlowOS.Web.Practitioner.PremisesWizardSession>();
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IHostCalendarClient>());
        Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(new PremisesWizardHostTests.FakeRentalTermsClient());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<NewSpacePage>());
    }

    [Fact]
    public void FlagOff_AnswersAsAnUnknownAddress_AndShowsNoWizard()
    {
        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".wiz"));
        Assert.EndsWith("/error/404", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void FlagOn_ShowsTheFiveStepWizard()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SpacesPremisesWizard));

        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.DoesNotContain("/error/404", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #8552 layer 3/3, found live: Components/Pages/Practitioner/_Imports.razor puts [Authorize(Policy = PractitionerOrHost)] on every page of that folder, and «Новий простір» is for a person
    // with no studio, who is neither a host nor a teacher yet — under the folder the entry answered them with /error/403. bUnit does not enforce policies, so the contract is read from the
    // component's own attributes: it asks for a signed-in person and for nothing more.
    [Fact]
    public void TheEntry_AsksForASignedInPerson_AndForNoRolePolicy()
    {
        var authorize = typeof(FlowOS.Web.Components.Pages.Practitioner.NewSpacePage)
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), inherit: true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .ToList();

        Assert.NotEmpty(authorize);
        Assert.All(authorize, a =>
        {
            Assert.Null(a.Policy);
            Assert.Null(a.Roles);
        });
    }
}
