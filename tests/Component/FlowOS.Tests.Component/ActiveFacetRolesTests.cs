using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Security;
using Xunit;

namespace FlowOS.Tests.Component;

// #2762 — the semantics four surfaces each derived by hand, and three derived wrong. Pinned here once so
// that nobody has to derive them again: a gate must look at what the effect looks at.
//
//   IsActiveAsync — "is this the hat I am WEARING" → gates anything the facet does.
//   HoldsAsync    — "is this hat in my WARDROBE"  → gates anything whose effect reaches the PERSON
//                    regardless of facet (the collaboration.invited switch: the mail arrives either way,
//                    so hiding the switch by facet would leave an effect you cannot turn off).
public sealed class ActiveFacetRolesTests
{
    private static ClaimsPrincipal User(params string[] roles) =>
        new(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "test"));

    // Stands in for the policy evaluator: the policies map 1:1 onto the facet roles under test.
    private sealed class RoleBackedPermissionCheck : IClientPermissionCheck
    {
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName) => Task.FromResult(policyName switch
        {
            AuthorizationPolicies.Practitioner => user.IsInRole(FlowOSRoles.Teacher),
            AuthorizationPolicies.StudioStaff => user.IsInRole(FlowOSRoles.Host),
            _ => false,
        });
    }

    private static (ActiveFacetRoles Roles, ActiveFacetState State) Build(AppFacet? active)
    {
        var state = new ActiveFacetState();
        if (active is { } facet)
            state.SetFacet(facet);

        return (new ActiveFacetRoles(state, new RoleBackedPermissionCheck()), state);
    }

    // The bug itself, as a test: holding a role is not wearing it. A Student-active teacher was shown the
    // Creator day-menu, the Колаборації row, and a Host «Редагувати» key, because three surfaces asked the
    // left-hand question and meant the right-hand one.
    [Fact]
    public async Task IsActive_IsFalseForAHeldButInactiveFacet()
    {
        var (roles, _) = Build(AppFacet.Student);
        var teacher = User(FlowOSRoles.Student, FlowOSRoles.Teacher);

        Assert.True(await roles.HoldsAsync(teacher, AppFacet.Teacher));
        Assert.False(await roles.IsActiveAsync(teacher, AppFacet.Teacher));
    }

    [Fact]
    public async Task IsActive_IsFalseForAnActiveFacetTheAccountDoesNotHold()
    {
        // A stored facet is a lens, never an authorisation — the role can be revoked after the choice.
        var (roles, _) = Build(AppFacet.Host);
        var student = User(FlowOSRoles.Student);

        Assert.False(await roles.IsActiveAsync(student, AppFacet.Host));
    }

    // Roles never mix (#2061/#2072). CalendarPage used to union every held facet's roles, so a teacher who
    // is also a host saw both facets' event feeds merged into one calendar.
    [Fact]
    public async Task EffectiveRoles_NeverUnionsTheFacetsAnAccountHolds()
    {
        var (roles, _) = Build(AppFacet.Teacher);
        var both = User(FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host);

        var effective = await roles.EffectiveRolesAsync(both);

        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Teacher], effective);
        Assert.DoesNotContain(FlowOSRoles.Host, effective);
    }

    [Fact]
    public async Task EffectiveRoles_AlwaysCarryTheConsumerRole()
    {
        var (roles, _) = Build(AppFacet.Host);

        Assert.Contains(FlowOSRoles.Student, await roles.EffectiveRolesAsync(User(FlowOSRoles.Student, FlowOSRoles.Host)));
    }

    // Before MainLayout restores the stored facet (#2583), Active is null — and a surface must show NOTHING
    // creator-scoped in that window rather than guess from role membership. Guessing is what
    // PractitionerProfilePage did, and its guess showed a Teacher-active host the Host profile.
    [Fact]
    public async Task EffectiveRoles_AreConsumerOnlyWhileTheFacetIsUnresolved()
    {
        var (roles, _) = Build(active: null);
        var host = User(FlowOSRoles.Student, FlowOSRoles.Host);

        Assert.Equal([FlowOSRoles.Student], await roles.EffectiveRolesAsync(host));
        Assert.False(await roles.IsActiveAsync(host, AppFacet.Host));
        // …but the hat is still in the wardrobe, and a person-scoped setting must still be reachable.
        Assert.True(await roles.HoldsAsync(host, AppFacet.Host));
    }

    // The surfaces resolve in OnInitializedAsync, which routinely runs BEFORE the facet is restored. Without
    // this event they would have no way to correct themselves — which is precisely why they each grew a
    // raw-role fallback, which is the bug.
    [Fact]
    public async Task Changed_FiresSoASurfaceCanReResolveWhenTheFacetArrives()
    {
        var (roles, state) = Build(active: null);
        var host = User(FlowOSRoles.Student, FlowOSRoles.Host);
        var fired = 0;

        void OnChanged() => fired++;
        roles.Changed += OnChanged;

        Assert.False(await roles.IsActiveAsync(host, AppFacet.Host));

        state.SetFacet(AppFacet.Host);

        Assert.Equal(1, fired);
        Assert.True(await roles.IsActiveAsync(host, AppFacet.Host));

        roles.Changed -= OnChanged;
        state.SetFacet(AppFacet.Student);
        Assert.Equal(1, fired);
    }

    // D52-N1 / #9332 — the chrome is built from what the person HAS. Whatever hat the last implicit switch left on,
    // the same person gets the same roles, so the rail cannot change under a click.
    [Theory]
    [InlineData(null)]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public async Task HeldRoles_DoNotDependOnTheActiveFacet(AppFacet? active)
    {
        var (roles, _) = Build(active);
        var owner = User(FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host);

        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host], await roles.HeldRolesAsync(owner));
    }

    [Fact]
    public async Task HeldRoles_ForAPureHost_AreStudentAndHost_EvenWhileTeacherIsActive()
    {
        var (roles, _) = Build(AppFacet.Teacher);
        var host = User(FlowOSRoles.Student, FlowOSRoles.Host);

        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Host], await roles.HeldRolesAsync(host));
        Assert.Equal([FlowOSRoles.Student], await roles.EffectiveRolesAsync(host));
    }

    [Fact]
    public async Task HeldRoles_ForAPureTeacher_AreStudentAndTeacher_AndNeverGainHost()
    {
        var (roles, _) = Build(AppFacet.Host);
        var teacher = User(FlowOSRoles.Student, FlowOSRoles.Teacher);

        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Teacher], await roles.HeldRolesAsync(teacher));
    }

    [Fact]
    public async Task HeldRoles_ForAStudent_AreStudentOnly()
    {
        var (roles, _) = Build(null);

        Assert.Equal([FlowOSRoles.Student], await roles.HeldRolesAsync(User(FlowOSRoles.Student)));
    }

    // #9332 layer 3 — the lens FeedPage opens a `?group=` under: Student plus that facet's creator role, only when the person holds it.
    [Theory]
    [InlineData(AppFacet.Host, FlowOSRoles.Host)]
    [InlineData(AppFacet.Teacher, FlowOSRoles.Teacher)]
    public async Task RolesForFacet_AreStudentPlusThatFacetsRole_WhenHeld(AppFacet facet, string role)
    {
        var (roles, _) = Build(AppFacet.Student);
        var owner = User(FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host);

        Assert.Equal([FlowOSRoles.Student, role], await roles.RolesForFacetAsync(owner, facet));
    }

    [Fact]
    public async Task RolesForFacet_AFacetThePersonDoesNotHold_IsTheConsumerSetAlone()
    {
        var (roles, _) = Build(AppFacet.Host);
        var teacher = User(FlowOSRoles.Student, FlowOSRoles.Teacher);

        Assert.Equal([FlowOSRoles.Student], await roles.RolesForFacetAsync(teacher, AppFacet.Host));
    }
}
