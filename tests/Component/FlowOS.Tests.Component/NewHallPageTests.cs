// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8136 — «Додати зал» as the hall mode of the premises wizard, on its own address while its «Створити» is not built: dark behind the flag, and the flat form at
// /practitioner/venues/new is untouched (CreateHallPageTests pins that).
public sealed class NewHallPageTests : FlowOSTestContext
{
    public NewHallPageTests()
    {
        Services.AddSingleton<IPremisesClient>(new PremisesWizardHostTests.FakePremisesClient());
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
            .AddChildContent<NewHallPage>());
    }

    [Fact]
    public void FlagOff_AnswersAsAnUnknownAddress_AndShowsNoWizard()
    {
        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".wiz"));
        Assert.EndsWith("/error/404", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void FlagOn_ShowsTheTwoStepHallWizard()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SpacesPremisesWizard));

        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Equal(2, cut.FindAll(".wiz-seg").Count);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hall-name]"));
        Assert.DoesNotContain("/error/404", Services.GetRequiredService<NavigationManager>().Uri);
    }
}
