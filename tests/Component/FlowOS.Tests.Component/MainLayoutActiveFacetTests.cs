using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1936 (follow-up to #1928) — the top-bar active-facet label must follow whichever facet's route
// is actually being viewed, not just the last explicitly-chosen facet. MainLayout only initializes
// once per circuit, so this covers both the deep-link (initial load) and in-session-navigation paths.
public sealed class MainLayoutActiveFacetTests : FlowOSTestContext
{
    public MainLayoutActiveFacetTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    // The shared /me/settings shell (reached from the header for any facet) must NOT reconcile the active
    // facet — else a Teacher/Host opening Settings is silently reset to Student (Smith 2026-07-06). A
    // facet's OWN settings under its prefix (/practitioner/settings) still reconciles.
    [Theory]
    [InlineData("me/settings", null)]
    [InlineData("me/settings/disciplines", null)]
    // #2222 — стрічка + its item-open detail are the shared cross-facet home; they must NOT reconcile
    // (the selected role persists until the next explicit switch).
    [InlineData("me/feed", null)]
    [InlineData("me/event/00000000-0000-0000-0000-000000000000", null)]
    // #2771 — the bell is an account-level per-person surface (#2673); opening it must NOT reconcile the
    // facet, or a Host/Teacher who taps the bell is silently demoted (it fell into the generic me/→Student
    // rule). Same cross-facet category as settings/feed/event.
    [InlineData("me/notifications", null)]
    [InlineData("discover", AppFacet.Student)]
    // #2752 — /practitioner/profile is SHARED between Teacher and Host (PractitionerProfilePage is
    // [Authorize(Policy=PractitionerOrHost)] and derives _isHost from the active facet itself), same
    // category as /me/settings/feed above. It must not reconcile, or a Host opening «Профіль» is
    // silently demoted to Teacher.
    [InlineData("practitioner/profile", null)]
    [InlineData("practitioner/profile/edit", null)]
    [InlineData("practitioner/settings", AppFacet.Teacher)]
    [InlineData("practitioner/schedule", AppFacet.Teacher)]
    [InlineData("admin/crm", AppFacet.Host)]
    [InlineData("calendar", null)]
    [InlineData("account/security", null)]
    public void ResolveFacetFromRoute_SettingsIsCrossFacet(string path, AppFacet? expected)
        => Assert.Equal(expected, MainLayout.ResolveFacetFromRoute(path));

    [Fact]
    public void DeepLinkToPractitionerRoute_SetsActiveFacetToTeacher()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/schedule");

        RenderShell(FlowOSRoles.Teacher);

        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    [Fact]
    public void DeepLinkToAdminRoute_SetsActiveFacetToHost()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("admin/settings");

        RenderShell(FlowOSRoles.Host);

        Assert.Equal(AppFacet.Host, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    // #2222 — navigating to стрічка (/me/feed) must PRESERVE the active facet: the selected role holds
    // until the next explicit switch. A Teacher opening the feed stays Teacher (and sees the Teacher-scoped
    // Актуальне) — it must not silently reset to Student.
    [Fact]
    public void NavigatingToStrichka_AfterMountedOnTeacherFacet_PreservesTeacher()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/schedule");

        RenderShell(FlowOSRoles.Teacher);
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);

        nav.NavigateTo("me/feed");
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);

        // …and opening an event from the feed keeps the facet too.
        nav.NavigateTo("me/event/00000000-0000-0000-0000-000000000000");
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    // A genuinely student-owned /me/* page (own bookings) is still an implicit switch into the student space.
    [Fact]
    public void NavigatingToOwnBookings_AfterMountedOnTeacherFacet_SwitchesToStudent()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/schedule");

        RenderShell(FlowOSRoles.Teacher);
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);

        nav.NavigateTo("me/bookings");

        Assert.Equal(AppFacet.Student, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    // #2752 — a Host who opens their own «Профіль» (the shared /practitioner/profile page) must stay
    // Host, not silently switch to Teacher. Reported live: "роль меняется только пользователем и
    // только в соответствующем меню" — role changes only via explicit user action.
    [Fact]
    public void HostOpensSharedProfile_StaysHost()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("admin/settings");

        RenderShell(FlowOSRoles.Host);
        Assert.Equal(AppFacet.Host, Services.GetRequiredService<ActiveFacetState>().Active);

        nav.NavigateTo("practitioner/profile");

        Assert.Equal(AppFacet.Host, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    [Fact]
    public void CrossFacetRoute_DoesNotOverrideTheActiveFacet()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/schedule");

        RenderShell(FlowOSRoles.Teacher);
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);

        // /calendar is every facet's shared home surface — must not force it back to Student.
        nav.NavigateTo("calendar");

        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    [Fact]
    public void ExplicitFacetSwitch_WithoutNavigation_UpdatesRenderedAccountMenuHeader()
    {
        // #1994 — the facet switch (now inside FlowAccountMenu, #2611) can be driven directly via
        // ActiveFacetState.SetFacet(), with no route navigation. MainLayout/FlowAccountMenu must
        // resync the rendered active-facet header from that event alone, not only from the next
        // Nav.LocationChanged (#1937's fix, covered by the tests above). The active facet renders
        // as the popover's identity header now (#2691), not a .fam-item--current row.
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("me/feed");

        var cut = RenderShell(FlowOSRoles.Teacher);
        Assert.Equal(AppFacet.Student, Services.GetRequiredService<ActiveFacetState>().Active);

        cut.Find(".fam-trigger").Click();
        Assert.Contains("Student", cut.Find(".fam-header").TextContent);

        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        Assert.Contains("Teacher", cut.Find(".fam-header").TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(string role)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Test user"),
            new Claim(ClaimTypes.Role, role),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }
}
