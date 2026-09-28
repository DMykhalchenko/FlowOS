// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6496 — reproduced live: granting <see cref="FlowOSRoles.Teacher"/> straight through
/// <see cref="UserManager{TUser}.AddToRoleAsync"/>, the way <c>SyntezProductionProvisioner.AttachHostAsync</c>
/// does at boot, is invisible to an ALREADY-SIGNED-IN session — ASP.NET Identity bakes role claims into the
/// auth cookie at sign-in and never re-reads them, so the person keeps hitting a genuine 403 on
/// <c>[Authorize(Policy = AuthorizationPolicies.PractitionerOrHost)]</c> until they sign out and back in on
/// their own. <see cref="SyntezProductionProvisioner.GrantRolesAndInvalidateStaleSessionsAsync"/> is the fix:
/// rotate the security stamp whenever a role was actually newly granted, so the app's own
/// FlowOSRevalidatingAuthenticationStateProvider (and the cookie's own zero-interval SecurityStampValidator)
/// end the stale session and send the person back to sign in — where they pick up the role instead of a
/// dead-end 403.
/// </summary>
public sealed class SyntezProvisionerRoleGrantSessionInvalidationTests : IClassFixture<AccountKeyWebFactory>
{
    private readonly AccountKeyWebFactory _factory;

    public SyntezProvisionerRoleGrantSessionInvalidationTests(AccountKeyWebFactory factory) => _factory = factory;

    [Fact]
    public async Task GrantingANewRole_RotatesTheSecurityStamp()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380506660006"), "host6496a@example.com");
        Assert.True((await users.CreateAsync(host)).Succeeded);
        var stampBeforeGrant = await users.GetSecurityStampAsync(host);

        var grantedNewRole = await SyntezProductionProvisioner.GrantRolesAndInvalidateStaleSessionsAsync(
            users, roles, host, [FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.True(grantedNewRole);
        Assert.True(await users.IsInRoleAsync(host, FlowOSRoles.Teacher));
        Assert.True(await users.IsInRoleAsync(host, FlowOSRoles.Host));
        Assert.NotEqual(stampBeforeGrant, await users.GetSecurityStampAsync(host));
    }

    [Fact]
    public async Task ReRunningWithNothingNewToGrant_LeavesTheStampAlone()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380507770007"), "host6496b@example.com");
        Assert.True((await users.CreateAsync(host)).Succeeded);

        await SyntezProductionProvisioner.GrantRolesAndInvalidateStaleSessionsAsync(
            users, roles, host, [FlowOSRoles.Teacher, FlowOSRoles.Host]);
        var stampAfterFirstGrant = await users.GetSecurityStampAsync(host);

        // An idempotent re-run on every later boot must not keep logging out an already-correct session.
        var grantedNewRole = await SyntezProductionProvisioner.GrantRolesAndInvalidateStaleSessionsAsync(
            users, roles, host, [FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.False(grantedNewRole);
        Assert.Equal(stampAfterFirstGrant, await users.GetSecurityStampAsync(host));
    }
}
