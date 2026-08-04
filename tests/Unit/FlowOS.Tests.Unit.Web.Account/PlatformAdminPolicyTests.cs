using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

/// <summary>
/// Who may act on the PLATFORM, as opposed to on a studio (#3567, DEC-075).
/// </summary>
/// <remarks>
/// These evaluate the real policies through the real <see cref="IAuthorizationService"/> — the same
/// object the framework consults — rather than reading the requirement list back out of the builder.
/// A test that asserts "the policy names these two roles" restates the registration code and cannot
/// catch the case that matters: a policy that names the right roles and still admits the wrong person.
/// </remarks>
public class PlatformAdminPolicyTests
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

    private static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    [Theory]
    [InlineData(FlowOSRoles.PlatformOwner)]
    [InlineData(FlowOSRoles.PlatformAdmin)]
    public async Task PlatformRoles_MayAdministerThePlatform(string role)
    {
        var result = await AuthorizationService()
            .AuthorizeAsync(SignedInAs(role), resource: null, AuthorizationPolicies.PlatformAdmin);

        Assert.True(result.Succeeded);
    }

    // The assertion this file exists for. A Host runs a STUDIO, and a studio is a tenant — letting one
    // publish the platform's Privacy Policy is the TenantId defect DEC-075 refused, arriving through
    // authorization instead of through the model. Host is also the widest role the product actually
    // grants today, so "gate it on Host" is the natural shortcut this forbids.
    [Theory]
    [InlineData(FlowOSRoles.Host)]
    [InlineData(FlowOSRoles.Teacher)]
    [InlineData(FlowOSRoles.Student)]
    public async Task FacetRoles_MayNotAdministerThePlatform(string role)
    {
        var result = await AuthorizationService()
            .AuthorizeAsync(SignedInAs(role), resource: null, AuthorizationPolicies.PlatformAdmin);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task AnAnonymousVisitor_MayNotAdministerThePlatform()
    {
        var result = await AuthorizationService()
            .AuthorizeAsync(Anonymous(), resource: null, AuthorizationPolicies.PlatformAdmin);

        Assert.False(result.Succeeded);
    }

    // The control for the three above: the same principals, the same service, a policy that SHOULD admit
    // a Host. Without it, every "denied" result here is equally explained by a harness that denies
    // everything — a misspelled policy name, an unbuilt service provider, a principal with no identity.
    [Fact]
    public async Task TheHarnessCanAlsoSayYes_AHostPassesTheStudioPolicy()
    {
        var result = await AuthorizationService()
            .AuthorizeAsync(SignedInAs(FlowOSRoles.Host), resource: null, AuthorizationPolicies.StudioStaff);

        Assert.True(result.Succeeded);
    }
}
