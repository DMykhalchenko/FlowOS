using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6615 → #7208 — one «Додати подію» entry; a person with a studio AND the Teacher role chooses the ORGANISER
// («Організатор»: the studio's name | their own name) inside the form. Everyone else has no choice and must see
// no control.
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
    public void ChoosingTheOwnName_NavigatesToTheVenuelessForm_CarryingOnlyTheDate()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?date=2026-10-12&type=class");
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true);

        cut.FindAll(".seg-item")[1].Click();

        Assert.EndsWith("/practitioner/events/new?date=2026-10-12", nav.Uri);
    }

    [Fact]
    public void ChoosingTheStudioName_FromTheVenuelessForm_NavigatesToTheStudioForm()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/practitioner/events/new");
        var cut = RenderSwitch(studioForm: false, FlowOSRoles.Teacher, tenant: true);

        cut.FindAll(".seg-item")[0].Click();

        Assert.EndsWith("/admin/schedule/new", nav.Uri);
    }

    [Fact]
    public void TheSegmentsAreTheStudiosNameAndThePersonsOwnName_UnderTheOrganiserLabel()
    {
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true, studioName: "Синтез", ownName: "Марія Коваленко");

        var items = cut.FindAll(".seg-item");
        Assert.Equal("Синтез", items[0].TextContent.Trim());
        Assert.Equal("Марія Коваленко", items[1].TextContent.Trim());
        Assert.Contains("Organiser", cut.Find(".seg-label").TextContent);
    }

    // A long name is cut by CSS, so its full text must still be reachable: it is the button's title.
    [Fact]
    public void ALongName_KeepsItsFullTextAsTheTitle_AndTheRowTruncates()
    {
        const string longName = "Центр усвідомленого руху «Лотос» (Дніпро)";
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true, studioName: longName, ownName: "Марія");

        Assert.Equal(longName, cut.FindAll(".seg-item")[0].GetAttribute("title"));
        Assert.Contains("seg-truncate", cut.Find(".seg").ClassName);
    }

    // A failed or empty name read must not remove a choice the person has.
    [Fact]
    public void WithoutNames_TheControlStaysUsable_WithTheFallbacks()
    {
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true, studioName: null, ownName: null);

        var items = cut.FindAll(".seg-item");
        Assert.Equal(2, items.Count);
        Assert.Equal("Space", items[0].TextContent.Trim());
        Assert.Equal("Me", items[1].TextContent.Trim());
    }

    // No venue-less series or masterclass exists, but the personal form simply does not offer them, so the
    // control never locks: a person on a series chooses themselves and lands on the form that has no such choice.
    [Fact]
    public void WhileASeriesIsSelected_ChoosingTheOwnName_IsNotLocked_AndLeavesTheTypeBehind()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?type=series&date=2026-10-12");
        var cut = RenderSwitch(studioForm: true, FlowOSRoles.Teacher, tenant: true);

        var own = cut.FindAll(".seg-item")[1];
        Assert.DoesNotContain("seg-locked", own.ClassName);
        own.Click();

        Assert.EndsWith("/practitioner/events/new?date=2026-10-12", nav.Uri);
    }

    private static FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto ProfileNamed(string displayName) =>
        new(Guid.NewGuid(), Guid.NewGuid(), displayName, "slug", "Active", [], [], null, null, DateTimeOffset.UtcNow);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderSwitch(
        bool studioForm, string role, bool tenant, bool hidden = false, string? studioName = null, string? ownName = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Person"), new(ClaimTypes.Role, role) };
        if (tenant) claims.Add(new Claim("tenant_id", TenantId.ToString()));
        if (studioName is not null) claims.Add(new Claim("studio_name", studioName));
        var actor = Guid.NewGuid();
        claims.Add(new Claim("platform_actor_id", actor.ToString()));
        if (ownName is not null)
            Services.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>()
                .GetOwnProfileAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto?>(ProfileNamed(ownName)));
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<EventCreateModeSwitch>(child => child
                .Add(c => c.IsStudioForm, studioForm)
                .Add(c => c.Hidden, hidden)
                ));
    }
}
