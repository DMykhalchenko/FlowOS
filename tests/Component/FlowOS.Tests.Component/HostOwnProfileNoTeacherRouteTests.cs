// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Profile;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #4735 — a HOST's own «Профіль» dock destination handed them a guaranteed 403.
//
// /practitioner/profile is deliberately PractitionerOrHost, because FacetRoutes.Profile maps BOTH facets
// here (page-canon §5a). But its hero came from ProfileHeroClient, which returned null the moment there
// was no PractitionerProfile — and in the product only Teacher activation creates one. So a real host
// fell into the "no profile yet" empty state, whose single action links to
// /practitioner/settings/disciplines: a Teacher-policy'd route, i.e. /error/403.
//
// The demo seed hid this for a year by giving its hosts a practitioner profile
// (DemoHostActivationScenario), so every screenshot sweep photographed a host who had one.
//
// THE FACET CANNOT DECIDE THIS, and the first fix for this bug wrongly asked it to. `ActiveFacetState`
// resolves asynchronously — it is still null while this page's own OnInitializedAsync runs (#2583) — and
// MainLayout falls back to held[0] (Student) for an account with no stored preference. So a host with no
// stored facet sat on the empty state permanently. `NoStoredFacet_...` below is that case, and it is the
// reason these tests render with the facet UNSET rather than helpfully pre-set.
public sealed class HostOwnProfileNoTeacherRouteTests : FlowOSTestContext
{
    // Every route under Pages/Practitioner that re-narrows to AuthorizationPolicies.Practitioner
    // (Teacher-only). A non-Teacher following any of these lands on /error/403, so none may appear in
    // this page's markup for one.
    private static readonly string[] TeacherOnlyRoutes =
    [
        "/practitioner/settings/disciplines",
        "/practitioner/settings",
        "/practitioner/profile/edit",
        "/practitioner/schedule",
        "/practitioner/payments",
        "/practitioner/trust",
        "/practitioner/media-library",
        "/practitioner/find-space",
    ];

    private readonly PlatformActorId _actorId = new(Guid.NewGuid());
    private readonly RecordingProfileHeroClient _heroes = new();

    public HostOwnProfileNoTeacherRouteTests()
    {
        // FlowOSTestContext installs an always-succeeds IAuthorizationService, which would make every
        // principal here a Teacher and quietly turn the whole suite green against the defect. Its own
        // comment says a test that needs a real allow/deny split must bring real policies — this one
        // does, since the split IS the subject.
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(FlowOSAuthorizationPolicies.Configure);

        Services.AddSingleton<IPractitionerClient>(Substitute.For<IPractitionerClient>());
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IProfileHeroClient>(_heroes);
    }

    [Fact]
    public void NoStoredFacet_HostStillGetsTheirOwnProfile_NotTheTeacherOnlyCreateLink()
    {
        // The facet is deliberately left UNSET — the state a fresh circuit is in, and the state a host who
        // has never chosen a facet stays in. The page must not need it to answer this.
        _heroes.Hero = HostHero(hasPractitionerProfile: false);

        var cut = RenderPage(isTeacher: false);

        // The positive half, in the same render: an absence assertion passes for every reason the element
        // could be missing, including a page that rendered nothing at all. The host's own name proves it
        // rendered a hero — which is the fix.
        cut.WaitForAssertion(() => Assert.Contains("Оксана Господар", cut.Markup, StringComparison.Ordinal));

        foreach (var route in TeacherOnlyRoutes)
            Assert.DoesNotContain($"href=\"{route}\"", cut.Markup, StringComparison.Ordinal);

        // And they are rendered AS A HOST, not as a teacher. With the facet unresolved, ResolveIsHost
        // returns false and the page used to label a host-only account «ВИКЛАДАЧ» and head their list
        // «Де викладає» — false about someone who holds no Teacher role at all.
        // The role label / list heading are NOT asserted here: `IStringLocalizer<PublicResource>` resolves
        // to neither the key nor the resource value under bUnit, so an assertion on either passes or fails
        // for reasons that have nothing to do with the facet. That the host renders AS A HOST with the
        // facet unset («ХОСТ», halls, «Заняття в студії») was measured on a live dev server instead.
    }

    [Fact]
    public void HeroSourceIsDecidedByRoleMembership_NotByTheAsyncFacet()
    {
        // The load-bearing half of the fix, and the one the first attempt got wrong: what the page ASKS
        // the hero builder. With no facet stored, `_isHost` is false — so a test that only reads markup
        // cannot tell a role-keyed decision from a facet-keyed one. This reads the argument itself.
        _heroes.Hero = HostHero(hasPractitionerProfile: false);

        RenderPage(isTeacher: false);

        Assert.True(_heroes.Called);
        Assert.False(_heroes.LastIsTeacher);
    }

    [Fact]
    public void NonTeacherFallingThroughToTheEmptyState_IsNotOfferedTheTeacherOnlyLink()
    {
        // Defence in depth, and the only test that exercises the guard in the markup itself: the two
        // above cannot, because with a hero present the empty branch never renders at all. The fixed hero
        // builder should make this state unreachable for a non-Teacher — so this asserts that if it is
        // ever reached anyway (a hero read that failed, a future caller), the page still does not hand
        // them a route their role cannot open.
        _heroes.Hero = null;

        var cut = RenderPage(isTeacher: false);

        cut.WaitForAssertion(() => Assert.Contains("pp-state", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("href=\"/practitioner/settings/disciplines\"", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TeacherWithNoProfile_StillSeesTheCreateLink()
    {
        // The control that lets the first test say NO. A Teacher with no practitioner profile SHOULD be
        // sent to /practitioner/settings/disciplines — they hold the role the route asks for, and creating
        // a profile is genuinely their next step. Without this, "no Teacher-only link" would pass for a
        // page that had simply stopped rendering the empty state at all.
        _heroes.Hero = null;

        var cut = RenderPage(isTeacher: true);

        cut.WaitForAssertion(() => Assert.Contains(
            "href=\"/practitioner/settings/disciplines\"", cut.Markup, StringComparison.Ordinal));
        Assert.True(_heroes.LastIsTeacher);
    }

    [Fact]
    public void PractitionerBackedHero_StillOffersTheEditKey()
    {
        // Second control: «Редагувати» IS rendered when a practitioner profile backs the hero, so the
        // absence asserted in the first test is measuring the condition and not a selector that never
        // matches. #6958 repointed it to settings' «Профіль» (where handle/«про себе»/practice-since/
        // соцмережі now live); the gallery keeps a separate hero entry.
        _heroes.Hero = HostHero(hasPractitionerProfile: true);

        var cut = RenderPage(isTeacher: true);

        cut.WaitForAssertion(() =>
            Assert.Contains("href=\"/settings?active=profile\"", cut.Markup, StringComparison.Ordinal));
    }

    private static ProfileHeroDto HostHero(bool hasPractitionerProfile) => new(
        DisplayName: "Оксана Господар", Location: null, Bio: null, PracticeYears: null, ClassCount: 0,
        ShowPracticeTime: true, ShowGallery: hasPractitionerProfile, GalleryRefs: [], AvatarRef: null,
        DisciplineNames: [], PrimaryElement: "wood", AuraWeights: new Dictionary<string, double>(),
        IsHost: true, Slug: null, AttendedEvents: [], TaughtEvents: [], Halls: [],
        DefaultGalleryRef: null, HasPractitionerProfile: hasPractitionerProfile);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(bool isTeacher)
    {
        Claim[] claims = isTeacher
            ? [new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
               new Claim(ClaimTypes.Role, FlowOSRoles.Teacher)]
            : [new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
               new Claim(ClaimTypes.Role, FlowOSRoles.Host)];

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerProfilePage>());
    }

    private sealed class RecordingProfileHeroClient : IProfileHeroClient
    {
        public ProfileHeroDto? Hero { get; set; }
        public bool Called { get; private set; }
        public bool LastIsTeacher { get; private set; }

        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(
            PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct)
        {
            Called = true;
            LastIsTeacher = isTeacher;
            return Task.FromResult(Hero);
        }

        public Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
