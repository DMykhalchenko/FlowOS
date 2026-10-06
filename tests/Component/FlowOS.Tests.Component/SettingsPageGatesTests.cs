using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Security;
using FlowOS.Web.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6951 — the three hard gates (page-canon §5) open their category INSIDE the unified /settings tree: the
// account key on «Безпека», the new-account name on «Профіль» (`?gate=new-account`), disciplines on the active
// facet's own «Дисципліни». Each assertion is paired with its control: a test that only proved "the gate holds"
// would pass for a page that locks everyone.
public sealed class SettingsPageGatesTests : FlowOSTestContext
{
    private readonly Task<AuthenticationState> _authState;

    public SettingsPageGatesTests()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        _authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager());
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(_authState));
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        // A Teacher/Host is exempt from the student gate (#2687); the shared context allows every policy, so the
        // student-gate tests below run as the blank person the gate exists for.
        Services.AddScoped<IClientPermissionCheck>(_ => new HoldsNothing());
        Services.AddSingleton(Substitute.For<FlowOS.Web.Privacy.IPrivacyRequestClient>());
        // The bodies under test reach for browser APIs (theme, cookies); this suite is about the gates.
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void AccountKeyGate_ForcesSecurity_AndLocksEveryOtherCategory()
    {
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);
        Services.GetRequiredService<ShellGateState>().SetHardGate(true, SettingsTree.Security);
        Navigation.NavigateTo("/settings?active=notifications");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ss-li")));
        // The requested category did not open; the one that releases the gate did.
        Assert.Equal("page", cut.Find(".ss-li[aria-current=page]").GetAttribute("aria-current"));
        var locked = cut.FindAll(".ss-li.is-locked").Count;
        Assert.Equal(cut.FindAll(".ss-li").Count - 1, locked);
        Assert.Contains("is-active", cut.Find(".ss-li[aria-current=page]").GetAttribute("class"));
    }

    // The control: with no gate at all, nothing is locked and the requested category opens.
    [Fact]
    public void NoGate_LocksNothing_AndOpensTheRequestedCategory()
    {
        Services.AddSingleton<FlowOS.Web.Student.StudentOnboardingState>();
        Services.AddSingleton(StudentWhoHasChosen());
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);
        Navigation.NavigateTo("/settings?active=notifications");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ss-li")));
        Assert.Empty(cut.FindAll(".ss-li.is-locked"));
        Assert.Contains("Notifications", cut.Find(".ss-li[aria-current=page]").TextContent);
    }

    [Fact]
    public void NewAccountGate_ForcesProfile_RaisesTheShellGate_AndReleasesItOnLeaving()
    {
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);
        var shell = Services.GetRequiredService<ShellGateState>();
        Navigation.NavigateTo("/settings?active=profile&gate=new-account");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.True(shell.HardGateActive));
        Assert.Equal(SettingsTree.Profile, shell.HardGateCategory);
        // The name gate's own form is the body — a real POST to the endpoint that records the name.
        Assert.Equal("/account/complete-profile", cut.Find("form#np").GetAttribute("action"));
        Assert.Equal(cut.FindAll(".ss-li").Count - 1, cut.FindAll(".ss-li.is-locked").Count);

        cut.Instance.Dispose();

        Assert.False(shell.HardGateActive);
    }

    // The control for the gate above: the SAME category, reached without `?gate=`, is the ordinary profile body —
    // no gate form, no lock.
    [Fact]
    public void ProfileWithoutTheGateParameter_IsTheOrdinaryBody()
    {
        Services.AddSingleton<FlowOS.Web.Student.StudentOnboardingState>();
        Services.AddSingleton(StudentWhoHasChosen());
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);
        Navigation.NavigateTo("/settings?active=profile");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ss-li")));
        Assert.Empty(cut.FindAll("form#np"));
        Assert.Empty(cut.FindAll(".ss-li.is-locked"));
    }

    [Fact]
    public void TeacherDisciplinesGate_ForcesTeachDisciplines_AndIsReleasedOnLeaving()
    {
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => new PractitionerProfileDto(
                Guid.NewGuid(), call.Arg<PlatformActorId>().Value, "Practitioner", "practitioner", "Draft",
                [], [], null, null, DateTimeOffset.UtcNow));
        practitioners.GetDisciplineTaxonomy().Returns([new DisciplineTaxonomyEntry("Yoga", "wood")]);
        Services.AddSingleton(practitioners);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);
        var shell = Services.GetRequiredService<ShellGateState>();
        Navigation.NavigateTo("/settings?active=notifications");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.True(shell.HardGateActive));
        Assert.Contains("Disciplines", cut.Find(".ss-li[aria-current=page]").TextContent);
        Assert.Equal(cut.FindAll(".ss-li").Count - 1, cut.FindAll(".ss-li.is-locked").Count);
        // The gate's one manual action: it activates the profile, so it is the only save key on the page.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".settings-save-row")));

        cut.Instance.Dispose();

        Assert.False(shell.HardGateActive);
    }

    // The control: an ACTIVE profile that already has disciplines is not gated, so the gate above is about the
    // missing disciplines and not about being a teacher.
    [Fact]
    public void ActiveTeacherWithDisciplines_IsNotGated()
    {
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => new PractitionerProfileDto(
                Guid.NewGuid(), call.Arg<PlatformActorId>().Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow));
        Services.AddSingleton(practitioners);
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Teacher);
        Navigation.NavigateTo("/settings?active=notifications");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ss-li")));
        Assert.Empty(cut.FindAll(".ss-li.is-locked"));
        Assert.False(Services.GetRequiredService<ShellGateState>().HardGateActive);
    }

    // A person who lands on the page BEFORE MainLayout has resolved the active facet sees a skeleton, not the
    // student's sections that a null facet would otherwise read as — and the page fills in when it resolves.
    [Fact]
    public void FacetStillUnresolved_ShowsASkeleton_ThenResolvesWhenTheFacetLands()
    {
        Navigation.NavigateTo("/settings");

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".ss-li"));
        Assert.NotEmpty(cut.FindAll(".stg-loading"));

        cut.InvokeAsync(() => Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ss-li")));
        Assert.Empty(cut.FindAll(".stg-loading"));
    }

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<SettingsPage> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
                .Add(p => p.Value, _authState)
                .AddChildContent<SettingsPage>())
            .FindComponent<SettingsPage>();

    // A student who already chose disciplines, so the first-run gate does not hold.
    private static FlowOS.Web.Student.IStudentClient StudentWhoHasChosen()
    {
        var client = Substitute.For<FlowOS.Web.Student.IStudentClient>();
        client.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => new FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto(
                Guid.NewGuid(), call.Arg<PlatformActorId>().Value, "Student", "Active", ["Yoga"], false, null, DateTimeOffset.UtcNow));
        return client;
    }

    private sealed class HoldsNothing : IClientPermissionCheck
    {
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName) => Task.FromResult(false);
    }
}
