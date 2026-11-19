using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #10644 (D16, slice 5b-5) — «Додати зал» is the hall mode of the premises wizard; #10828 layer 6h (owner 2026-11-19) — the flat hall form that kept the return to a form is gone, the wizard returns. What the
// wizard does with the address is tested in PremisesWizardHostTests; this page only hands it the query value.
public sealed class CreateHallPageTests : FlowOSTestContext
{
    private readonly Guid _tenantId = Guid.NewGuid();

    public CreateHallPageTests()
    {
        Services.AddSingleton<FlowOS.Web.Admin.IPremisesClient>(new PremisesWizardHostTests.FakePremisesClient());
        Services.AddSingleton(NSubstitute.Substitute.For<IPremisesHallCreator>());
        Services.AddSingleton(NSubstitute.Substitute.For<IPremisesSpaceCreator>());
        Services.AddSingleton(NSubstitute.Substitute.For<IHostCalendarClient>());
        Services.AddScoped<PremisesWizardSession>();
        Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(new PremisesWizardHostTests.FakeRentalTermsClient());
    }

    [Fact]
    public void ShowsTheTwoStepHallWizard()
    {
        var cut = RenderPage("/practitioner/venues/new");

        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Equal(2, cut.FindAll(".wiz-seg").Count);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hall-name]"));
    }

    [Fact]
    public void WithAReturnUrl_ShowsTheSameWizard_NotAFlatForm()
    {
        var cut = RenderPage("/practitioner/venues/new?returnUrl=%2Fpractitioner%2Fevents%2Fnew");

        Assert.Equal(2, cut.FindAll(".wiz-seg").Count);
        Assert.Empty(cut.FindAll("input[name=hall-name]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string url)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CreateHallPage>());
    }
}
