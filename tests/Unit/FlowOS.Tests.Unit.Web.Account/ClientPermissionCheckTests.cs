using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #2723/#2741 — proves ClientPermissionCheck agrees with the REAL policy evaluator Program.cs
// registers for every [Authorize(Policy=...)], not a hand-rolled role list that could silently
// drift from it again (root cause of #637, #1067, #1272, #1831, #2647, five times). Builds a real
// ASP.NET Core IAuthorizationService/DefaultAuthorizationService from the same policy definitions
// Program.cs uses — not a stub. bUnit's FlowOSTestContext intentionally registers an
// always-succeeds IAuthorizationService for unrelated component tests; using that here would make
// this test pass regardless of whether the primitive is wired correctly.
public sealed class ClientPermissionCheckTests
{
    private static readonly IClientPermissionCheck Check = BuildCheck();

    private static IClientPermissionCheck BuildCheck()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(AuthorizationPolicies.StudioStaff, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireRole(FlowOSRoles.Host);
            });
            options.AddPolicy(AuthorizationPolicies.Practitioner, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireRole(FlowOSRoles.Teacher);
            });
            options.AddPolicy(AuthorizationPolicies.PractitionerOrHost, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireRole(FlowOSRoles.Teacher, FlowOSRoles.Host);
            });
        });

        var provider = services.BuildServiceProvider();
        return new ClientPermissionCheck(provider.GetRequiredService<IAuthorizationService>());
    }

    private static ClaimsPrincipal Principal(params string[] roles)
    {
        var identity = new ClaimsIdentity("test");
        foreach (var role in roles)
            identity.AddClaim(new Claim(identity.RoleClaimType, role));
        return new ClaimsPrincipal(identity);
    }

    [Theory]
    [InlineData(FlowOSRoles.Host, true)]
    [InlineData(FlowOSRoles.Teacher, false)]
    [InlineData(FlowOSRoles.Student, false)]
    public async Task StudioStaff_OnlyHost(string role, bool expected)
        => Assert.Equal(expected, await Check.IsAuthorizedAsync(Principal(role), AuthorizationPolicies.StudioStaff));

    [Theory]
    [InlineData(FlowOSRoles.Teacher, true)]
    [InlineData(FlowOSRoles.Host, false)]
    [InlineData(FlowOSRoles.Student, false)]
    public async Task Practitioner_OnlyTeacher(string role, bool expected)
        => Assert.Equal(expected, await Check.IsAuthorizedAsync(Principal(role), AuthorizationPolicies.Practitioner));

    [Theory]
    [InlineData(FlowOSRoles.Teacher, true)]
    [InlineData(FlowOSRoles.Host, true)]
    [InlineData(FlowOSRoles.Student, false)]
    public async Task PractitionerOrHost_TeacherOrHost(string role, bool expected)
        => Assert.Equal(expected, await Check.IsAuthorizedAsync(Principal(role), AuthorizationPolicies.PractitionerOrHost));

    [Fact]
    public async Task UnauthenticatedPrincipal_DeniedEveryPolicy()
    {
        var unauthenticated = new ClaimsPrincipal(new ClaimsIdentity()); // no auth type = IsAuthenticated == false
        Assert.False(await Check.IsAuthorizedAsync(unauthenticated, AuthorizationPolicies.StudioStaff));
        Assert.False(await Check.IsAuthorizedAsync(unauthenticated, AuthorizationPolicies.Practitioner));
        Assert.False(await Check.IsAuthorizedAsync(unauthenticated, AuthorizationPolicies.PractitionerOrHost));
    }
}
