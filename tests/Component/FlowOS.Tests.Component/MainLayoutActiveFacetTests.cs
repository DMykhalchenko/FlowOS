using System.Linq;
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1936 (follow-up to #1928) — a DEEP LINK must open on the facet its route implies (a bookmark to
// /practitioner/schedule opens on Teacher), not the sticky default. #4793 — that resolution runs ONCE,
// at circuit init, only. MainLayout's in-session navigation (OnLocationChanged) never reconciles the
// active facet again; it changes only via an explicit switch (FlowAccountMenu.SwitchToAsync) or
// FeedPage's own, separate `?group=` mechanism (#2479, FeedPagePaymentsTests — untouched here).
//
// #4793 deliberately REVERSES half of #1936's original premise: #1936 held that the top-bar label
// must always match the route being viewed, so it re-derived on every navigation. That is exactly the
// "changes on its own while navigating normally" bug #4793 reports — a label that can lie (the header
// reads Teacher while the person is looking at /admin/crm as Host) is judged the cheaper failure than a
// facet that moves under you. If the label itself needs a better answer, that belongs to #4794
// ("where a facet switch should land you"), not to this reconciliation mechanism.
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
    // #5404 — reached from FlowAccountMenu's «Зворотній зв'язок» row on EVERY facet's header; resolves
    // via the "me/feed" prefix arm above ("me/feed" is a literal prefix of "me/feedback", documented on
    // that arm) rather than a separate one, same shared-surface category as settings/feed/event/notifications.
    [InlineData("me/feedback", null)]
    [InlineData("discover", AppFacet.Student)]
    // #2752 — /practitioner/profile is SHARED between Teacher and Host (PractitionerProfilePage is
    // [Authorize(Policy=PractitionerOrHost)] and derives _isHost from the active facet itself), same
    // category as /me/settings/feed above. It must not reconcile, or a Host opening «Профіль» is
    // silently demoted to Teacher.
    [InlineData("practitioner/profile", null)]
    [InlineData("practitioner/profile/edit", null)]
    // #5743 — the folder's other PractitionerOrHost (shared) pages: none of them narrow the folder
    // default (`Practitioner/_Imports.razor`) to Practitioner-only, so a deep link to one must not
    // reconcile the facet either, exactly like practitioner/profile above. Before this fix they all
    // fell into the generic "practitioner/" → Teacher arm below and silently demoted a deep-linking
    // Host to Teacher — VenuesPage's #5596 Host-branch eyebrow was never reachable as a result.
    [InlineData("practitioner/venues", null)]
    [InlineData("practitioner/venues/new", null)]
    [InlineData("practitioner/collaborations", null)]
    [InlineData("practitioner/collaborations/new", null)]
    [InlineData("practitioner/instructors", null)]
    [InlineData("practitioner/instructors/new", null)]
    [InlineData("practitioner/calendar", null)]
    [InlineData("practitioner/host-leases", null)]
    [InlineData("practitioner/host-leases/new", null)]
    [InlineData("practitioner/rent-charges", null)]
    [InlineData("practitioner/spaces", null)]
    [InlineData("practitioner/settings", AppFacet.Teacher)]
    // #6951 — the unified /settings tree is shared by every facet, so the ROUTE implies none; a deep link whose
    // `?active=` names a category one facet owns opens on that facet, and one that every facet shows does not.
    [InlineData("settings", null)]
    [InlineData("settings?active=profile", null)]
    [InlineData("settings?active=disciplines", null)]
    [InlineData("settings?active=nonsense", null)]
    [InlineData("settings?active=google-calendar", AppFacet.Teacher)]
    [InlineData("settings?active=teach-disciplines", AppFacet.Teacher)]
    [InlineData("settings?active=space-profile", AppFacet.Host)]
    [InlineData("settings?messenger=connected&active=messenger", AppFacet.Host)]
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

    // #4793 — this used to assert the OPPOSITE (SwitchesToStudent): landing on a student-owned route
    // mid-session was treated as an implicit switch, which is exactly the "changes on its own while
    // navigating normally" bug class the owner reported. Post-mount navigation must never reconcile,
    // /me/bookings included.
    [Fact]
    public void NavigatingToOwnBookings_AfterMountedOnTeacherFacet_PreservesTeacher()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/schedule");

        RenderShell(FlowOSRoles.Teacher);
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);

        nav.NavigateTo("me/bookings");

        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    // #4793 — the general regression: no matter WHICH route is visited after mount, including ones whose
    // ResolveFacetFromRoute mapping would (at deep-link time) imply a different facet, the active facet
    // never moves once a circuit is live. This covers the whole class (#2222, #2752, #2771, #1936, and
    // any future route added under me/*, practitioner/*, admin/*) rather than one more named route.
    [Fact]
    public void PostMountNavigation_AcrossEveryRouteClass_NeverReconciles()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/schedule");

        RenderShell(FlowOSRoles.Host);
        Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);

        string[] routes =
        [
            "admin/crm",
            "me/bookings",
            "discover",
            "me/feed",
            "me/notifications",
            "practitioner/profile",
            "calendar",
            "account/security",
            "me/settings",
        ];

        foreach (var route in routes)
        {
            nav.NavigateTo(route);
            Assert.Equal(AppFacet.Teacher, Services.GetRequiredService<ActiveFacetState>().Active);
        }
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

    // #5743 — the reported bug, reproduced at the point it actually occurs: a FRESH circuit (deep link,
    // browser refresh, or the full-page navigation FlowAccountMenu's own facet switch performs — see its
    // spec) mounted directly on a shared Practitioner/-folder route, for an account holding BOTH facets
    // (like the staging demo host account the bug was found on — plain Host-only doesn't reproduce it,
    // since the override below is itself guarded by "is Teacher even in this account's wardrobe").
    // Pre-setting ActiveFacetState before render takes the same "already resolved" branch
    // BuildFacetsAsync's own persisted-preference restore would leave it in on a real fresh circuit —
    // what's under test is what runs AFTER that: before this fix, ResolveFacetFromRoute read
    // "practitioner/venues" as Teacher-owned on this ONE-TIME initial-mount call and overrode the
    // just-restored Host preference, so a Host who switched facet and reopened venues landed back on
    // Teacher — exactly what made #5596's Host-branch eyebrow unobservable.
    [Fact]
    public void HostDeepLinksToVenues_WhileAlsoHoldingTeacher_StaysHost()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("practitioner/venues");

        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Host);

        RenderShell(FlowOSRoles.Teacher, FlowOSRoles.Host);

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
    public void ExplicitFacetSwitch_WithoutNavigation_UpdatesTheRolesOfTheAccountScreen()
    {
        // #1994 — the facet switch can be driven directly via ActiveFacetState.SetFacet(), with no route navigation. MainLayout must resync its active facet from that event alone, not only from
        // the next Nav.LocationChanged (#1937's fix, covered by the tests above). The role chip left the header (owner 2026-10-21): the active facet is what the «Акаунт» screen's role rows are
        // computed against — the OTHER roles are the switch rows, so after the switch the rows swap places.
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("me/feed");

        var cut = RenderShell(FlowOSRoles.Teacher, withAccountScreen: true);
        Assert.Equal(AppFacet.Student, Services.GetRequiredService<ActiveFacetState>().Active);
        Assert.Contains("Teacher", cut.Find(".arr").TextContent);
        Assert.DoesNotContain("Student", cut.Find(".arr").TextContent);

        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);

        Assert.Contains("Student", cut.Find(".arr").TextContent);
        Assert.DoesNotContain("Teacher", cut.Find(".arr").TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(string role, bool withAccountScreen) => RenderShell(withAccountScreen, role);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(params string[] roles) => RenderShell(false, roles);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(bool withAccountScreen, params string[] roles)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Test user"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            .. roles.Select(role => new Claim(ClaimTypes.Role, role)),
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder =>
                {
                    if (withAccountScreen)
                    {
                        builder.OpenComponent<FlowOS.Web.Components.Pages.Account.AccountPage>(0);
                        builder.CloseComponent();
                    }
                    else
                    {
                        builder.AddContent(0, "Page body");
                    }
                }))));
    }
}
