using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Security;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-N1 / DEC-395 / #9332 — there is no active role. The resolver answers three questions and none of them reads a facet that was worn:
//
//   HoldsAsync / HeldRolesAsync — what the person HAS (the rail, the menu, every gate);
//   RolesForFacetAsync          — what ONE cell's view needs (FeedPage's lens for a `?group=`);
//   DefaultFacetAsync / DefaultViewRolesAsync — what a page opens on when nothing asks for another: the space, else the teaching, else the consumer view.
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

    private static ActiveFacetRoles Build() => new(new RoleBackedPermissionCheck());

    [Fact]
    public async Task Holds_ReadsTheRolesOfTheAccount_AndEveryoneIsAStudent()
    {
        var roles = Build();
        var teacher = User(FlowOSRoles.Student, FlowOSRoles.Teacher);

        Assert.True(await roles.HoldsAsync(teacher, AppFacet.Student));
        Assert.True(await roles.HoldsAsync(teacher, AppFacet.Teacher));
        Assert.False(await roles.HoldsAsync(teacher, AppFacet.Host));
        Assert.True(await roles.HoldsAsync(User(), AppFacet.Student));
    }

    [Fact]
    public async Task HeldRoles_ForAnOwnerWhoAlsoTeaches_AreAllThree()
    {
        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host],
            await Build().HeldRolesAsync(User(FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host)));
    }

    [Fact]
    public async Task HeldRoles_ForAPureHost_AreStudentAndHost()
    {
        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Host], await Build().HeldRolesAsync(User(FlowOSRoles.Student, FlowOSRoles.Host)));
    }

    [Fact]
    public async Task HeldRoles_ForAPureTeacher_AreStudentAndTeacher_AndNeverGainHost()
    {
        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Teacher], await Build().HeldRolesAsync(User(FlowOSRoles.Student, FlowOSRoles.Teacher)));
    }

    [Fact]
    public async Task HeldRoles_ForAStudent_AreStudentOnly()
    {
        Assert.Equal([FlowOSRoles.Student], await Build().HeldRolesAsync(User(FlowOSRoles.Student)));
    }

    [Theory]
    [InlineData(AppFacet.Host, FlowOSRoles.Host)]
    [InlineData(AppFacet.Teacher, FlowOSRoles.Teacher)]
    public async Task RolesForFacet_AreStudentPlusThatFacetsRole_WhenHeld(AppFacet facet, string role)
    {
        var owner = User(FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host);

        Assert.Equal([FlowOSRoles.Student, role], await Build().RolesForFacetAsync(owner, facet));
    }

    [Fact]
    public async Task RolesForFacet_AFacetThePersonDoesNotHold_IsTheConsumerSetAlone()
    {
        var teacher = User(FlowOSRoles.Student, FlowOSRoles.Teacher);

        Assert.Equal([FlowOSRoles.Student], await Build().RolesForFacetAsync(teacher, AppFacet.Host));
    }

    // The default view follows the rail's precedence, so the two never disagree: the space when the person owns one, else the teaching, else the consumer view.
    [Theory]
    [InlineData(AppFacet.Host, FlowOSRoles.Host, FlowOSRoles.Teacher)]
    [InlineData(AppFacet.Host, FlowOSRoles.Host)]
    [InlineData(AppFacet.Teacher, FlowOSRoles.Teacher)]
    [InlineData(AppFacet.Student)]
    public async Task TheDefaultFacet_IsTheSpace_ElseTheTeaching_ElseTheConsumerView(AppFacet expected, params string[] held)
    {
        var roles = Build();
        var user = User([FlowOSRoles.Student, .. held]);

        Assert.Equal(expected, await roles.DefaultFacetAsync(user));
    }

    [Fact]
    public async Task DefaultViewRoles_AreTheConsumerRolePlusOneCreatorRole_NeverTheUnion()
    {
        var roles = Build();

        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Host], await roles.DefaultViewRolesAsync(User(FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host)));
        Assert.Equal([FlowOSRoles.Student, FlowOSRoles.Teacher], await roles.DefaultViewRolesAsync(User(FlowOSRoles.Student, FlowOSRoles.Teacher)));
        Assert.Equal([FlowOSRoles.Student], await roles.DefaultViewRolesAsync(User(FlowOSRoles.Student)));
    }
}
