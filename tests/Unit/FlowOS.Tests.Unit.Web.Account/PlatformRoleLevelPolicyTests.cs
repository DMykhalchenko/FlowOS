using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// DEC-138: Owner ⊇ Admin ⊇ Operator ⊇ Support. Each policy is evaluated through the real
// IAuthorizationService for every role, so a policy that names the right roles but admits the wrong
// person — the case a builder read-back cannot see — fails here.
public class PlatformRoleLevelPolicyTests
{
    private static IAuthorizationService AuthorizationService() =>
        new ServiceCollection()
            .AddLogging()
            .AddAuthorization(FlowOSAuthorizationPolicies.Configure)
            .BuildServiceProvider()
            .GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal SignedInAs(params string[] roles) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "someone@flowos.local"), .. roles.Select(r => new Claim(ClaimTypes.Role, r))],
            authenticationType: "Test"));

    [Theory]
    [InlineData(AuthorizationPolicies.PlatformSupport, FlowOSRoles.SupportAdmin, true)]
    [InlineData(AuthorizationPolicies.PlatformSupport, FlowOSRoles.PlatformOperator, true)]
    [InlineData(AuthorizationPolicies.PlatformSupport, FlowOSRoles.PlatformAdmin, true)]
    [InlineData(AuthorizationPolicies.PlatformSupport, FlowOSRoles.PlatformOwner, true)]
    [InlineData(AuthorizationPolicies.PlatformOperator, FlowOSRoles.SupportAdmin, false)]
    [InlineData(AuthorizationPolicies.PlatformOperator, FlowOSRoles.PlatformOperator, true)]
    [InlineData(AuthorizationPolicies.PlatformOperator, FlowOSRoles.PlatformAdmin, true)]
    [InlineData(AuthorizationPolicies.PlatformOperator, FlowOSRoles.PlatformOwner, true)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, FlowOSRoles.SupportAdmin, false)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, FlowOSRoles.PlatformOperator, false)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, FlowOSRoles.PlatformAdmin, true)]
    [InlineData(AuthorizationPolicies.PlatformAdmin, FlowOSRoles.PlatformOwner, true)]
    [InlineData(AuthorizationPolicies.PlatformOwner, FlowOSRoles.SupportAdmin, false)]
    [InlineData(AuthorizationPolicies.PlatformOwner, FlowOSRoles.PlatformOperator, false)]
    [InlineData(AuthorizationPolicies.PlatformOwner, FlowOSRoles.PlatformAdmin, false)]
    [InlineData(AuthorizationPolicies.PlatformOwner, FlowOSRoles.PlatformOwner, true)]
    public async Task Policy_AdmitsItsLowestRoleAndEveryRoleAbove(string policy, string role, bool expected)
    {
        var result = await AuthorizationService().AuthorizeAsync(SignedInAs(role), resource: null, policy);

        Assert.Equal(expected, result.Succeeded);
    }

    [Theory]
    [InlineData(AuthorizationPolicies.PlatformSupport)]
    [InlineData(AuthorizationPolicies.PlatformOperator)]
    [InlineData(AuthorizationPolicies.PlatformOwner)]
    public async Task NoPlatformPolicy_AdmitsAHost_OrBillingAdmin(string policy)
    {
        var service = AuthorizationService();

        Assert.False((await service.AuthorizeAsync(SignedInAs(FlowOSRoles.Host), resource: null, policy)).Succeeded);
        Assert.False((await service.AuthorizeAsync(SignedInAs(FlowOSRoles.BillingAdmin), resource: null, policy)).Succeeded);
    }

    // DEC-319 (#7580): «Юрист» is a right over ANY grade — a Support person who holds it reaches privacy requests and documents, one who does not, does not.
    [Theory]
    [InlineData(new[] { FlowOSRoles.SupportAdmin, FlowOSRoles.PlatformLegal }, true)]
    [InlineData(new[] { FlowOSRoles.PlatformOperator, FlowOSRoles.PlatformLegal }, true)]
    [InlineData(new[] { FlowOSRoles.PlatformLegal }, true)]
    [InlineData(new[] { FlowOSRoles.PlatformAdmin }, true)]
    [InlineData(new[] { FlowOSRoles.PlatformOwner }, true)]
    [InlineData(new[] { FlowOSRoles.SupportAdmin }, false)]
    [InlineData(new[] { FlowOSRoles.PlatformOperator }, false)]
    [InlineData(new[] { FlowOSRoles.Host }, false)]
    public async Task TheLegalPolicy_AdmitsTheRightOverAnyGrade_AndAdminAbove_ButNotAGradeAlone(string[] roles, bool expected)
    {
        var result = await AuthorizationService().AuthorizeAsync(SignedInAs(roles), resource: null, AuthorizationPolicies.PlatformLegal);

        Assert.Equal(expected, result.Succeeded);
    }

    [Fact]
    public async Task TheRightAlone_OpensNoOtherPlatformPolicy()
    {
        var service = AuthorizationService();

        foreach (var policy in new[]
        {
            AuthorizationPolicies.PlatformSupport, AuthorizationPolicies.PlatformOperator,
            AuthorizationPolicies.PlatformAdmin, AuthorizationPolicies.PlatformOwner,
        })
            Assert.False((await service.AuthorizeAsync(SignedInAs(FlowOSRoles.PlatformLegal), resource: null, policy)).Succeeded);
    }
}
