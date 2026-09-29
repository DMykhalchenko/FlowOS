using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

// #6615 — one «Додати подію» entry; a person with a studio AND the Teacher role chooses «У студії / Без студії»
// inside the form. Everyone else has no choice and must see no control.
public sealed class EventCreateModeSwitchTests : FlowOSTestContext
{
    private static readonly Guid TenantId = Guid.NewGuid();

    // The shared test context stubs IAuthorizationService to allow everything, which would make every role
    // case here pass vacuously. This gate IS a policy question, so it is asked of the real policies.
    public EventCreateModeSwitchTests()
    {
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(FlowOSAuthorizationPolicies.Configure);
    }

    [Fact]
    public void ATenantHolderWhoIsAlsoATeacher_SeesTheSwitch_WithTheCurrentFormSelected()
    {
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true);

        var items = cut.FindAll(".seg-item");
        Assert.Equal(2, items.Count);
        Assert.Contains("seg-on", items[0].ClassName);
        Assert.DoesNotContain("seg-on", items[1].ClassName);
    }

    [Theory]
    [InlineData(FlowOSRoles.Host, true)]     // Host only: the venue-less page is closed to them by policy
    [InlineData(FlowOSRoles.Teacher, false)] // no studio: lands on the venue-less form and has no choice
    public void SomeoneWithNoChoice_SeesNoSwitch(string role, bool tenant)
    {
        var cut = RenderSwitch(studioForm: true, role, tenant);

        Assert.Empty(cut.FindAll(".seg-item"));
    }

    [Fact]
    public void EditMode_HidesTheSwitch_EvenForSomeoneWithTheChoice()
    {
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true, hidden: true);

        Assert.Empty(cut.FindAll(".seg-item"));
    }

    [Fact]
    public void ChoosingNoStudio_NavigatesToTheVenuelessForm_CarryingOnlyTheDate()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?date=2026-10-12&type=class");
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true);

        cut.FindAll(".seg-item")[1].Click();

        Assert.EndsWith("/practitioner/events/new?date=2026-10-12", nav.Uri);
    }

    [Fact]
    public void ChoosingStudioFromTheVenuelessForm_NavigatesToTheStudioForm()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/practitioner/events/new");
        var cut = RenderSwitch(studioForm: false, FlowOSRoles.Teacher, tenant: true);

        cut.FindAll(".seg-item")[0].Click();

        Assert.EndsWith("/admin/schedule/new", nav.Uri);
    }

    // No venue-less series or masterclass exists, so the page must not let the choice silently downgrade one.
    [Fact]
    public void WhileASeriesIsSelected_NoStudioCannotBeChosen()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?type=series");
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true, soloLocked: true);

        var solo = cut.FindAll(".seg-item")[1];
        Assert.Contains("seg-locked", solo.ClassName);
        solo.Click();

        Assert.EndsWith("/admin/schedule/new?type=series", nav.Uri);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSwitch(
        bool studioForm, string role, bool tenant, bool hidden = false, bool soloLocked = false)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Person"), new(ClaimTypes.Role, role) };
        if (tenant) claims.Add(new Claim("tenant_id", TenantId.ToString()));
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<EventCreateModeSwitch>(child => child
                .Add(c => c.IsStudioForm, studioForm)
                .Add(c => c.Hidden, hidden)
                .Add(c => c.SoloLocked, soloLocked)));
    }
}
