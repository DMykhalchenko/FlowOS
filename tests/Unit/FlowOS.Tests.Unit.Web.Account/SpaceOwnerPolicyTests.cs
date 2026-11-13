// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// DEC-257 / #7435 — «an administrator can do everything except the tariff and the invoices, the payment providers and deleting the space».
// The policy is evaluated through the real IAuthorizationService: an administrator passes StudioStaff (they hold Host) and is refused SpaceOwner.
public class SpaceOwnerPolicyTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Space = Guid.NewGuid();

    private sealed class FixedOwnership(bool isOwner) : ISpaceOwnership
    {
        public Task<bool> IsOwnerAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
            => Task.FromResult(isOwner && actor.Value == Actor && space.Value == Space);
    }

    private static IAuthorizationService Authorization(bool isOwner) =>
        new ServiceCollection()
            .AddLogging()
            .AddAuthorization(FlowOSAuthorizationPolicies.Configure)
            .AddSingleton<ISpaceOwnership>(new FixedOwnership(isOwner))
            .AddSingleton<IAuthorizationHandler, SpaceOwnerAuthorizationHandler>()
            .BuildServiceProvider()
            .GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal Person(string role, bool withTenant = true) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "someone@flowos.local"),
                new Claim(ClaimTypes.Role, role),
                new Claim("platform_actor_id", Actor.ToString()),
                .. withTenant ? [new Claim("tenant_id", Space.ToString())] : Array.Empty<Claim>(),
            ],
            authenticationType: "Test"));

    [Fact]
    public async Task TheOwner_PassesBothTheStaffGateAndTheOwnerGate()
    {
        var service = Authorization(isOwner: true);

        Assert.True((await service.AuthorizeAsync(Person(FlowOSRoles.Host), resource: null, AuthorizationPolicies.StudioStaff)).Succeeded);
        Assert.True((await service.AuthorizeAsync(Person(FlowOSRoles.Host), resource: null, AuthorizationPolicies.SpaceOwner)).Succeeded);
    }

    [Fact]
    public async Task AnAdministrator_PassesTheStaffGate_AndIsRefusedTheOwnerGate()
    {
        var service = Authorization(isOwner: false);

        Assert.True((await service.AuthorizeAsync(Person(FlowOSRoles.Host), resource: null, AuthorizationPolicies.StudioStaff)).Succeeded);
        Assert.False((await service.AuthorizeAsync(Person(FlowOSRoles.Host), resource: null, AuthorizationPolicies.SpaceOwner)).Succeeded);
    }

    [Fact]
    public async Task OwnershipAlone_WithoutTheHostRole_OpensNothing()
    {
        var service = Authorization(isOwner: true);

        Assert.False((await service.AuthorizeAsync(Person(FlowOSRoles.Teacher), resource: null, AuthorizationPolicies.SpaceOwner)).Succeeded);
    }

    [Fact]
    public async Task APersonWithNoSpaceInTheirClaims_IsNotAnOwner()
    {
        var service = Authorization(isOwner: true);

        Assert.False((await service.AuthorizeAsync(Person(FlowOSRoles.Host, withTenant: false), resource: null, AuthorizationPolicies.SpaceOwner)).Succeeded);
    }
}
