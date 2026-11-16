// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// DEC-279 D27-A2 (#7482) — the role policy on the lists of a space: a tenant_id claim alone is refused, an owner and an administrator (both Host) pass, and the guard the Blazor
// clients ask also requires the space to be the person's own.
public class StudioStaffPolicyTests
{
    private static readonly Guid Space = Guid.NewGuid();

    private static ClaimsPrincipal Person(string? role, Guid? tenant)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "someone@flowos.local") };
        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role));
        if (tenant is { } t)
            claims.Add(new Claim("tenant_id", t.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
    }

    private sealed class FixedAuthenticationState(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private static ServiceProvider Circuit(ClaimsPrincipal user) =>
        new ServiceCollection()
            .AddLogging()
            .AddAuthorization(FlowOSAuthorizationPolicies.Configure)
            .AddSingleton<AuthenticationStateProvider>(new FixedAuthenticationState(user))
            .BuildServiceProvider();

    [Fact]
    public async Task AnAccountWithTheTenantClaimAndNoRole_IsRefused()
    {
        using var circuit = Circuit(Person(role: null, Space));
        var service = circuit.GetRequiredService<IAuthorizationService>();

        Assert.False((await service.AuthorizeAsync(Person(null, Space), null, AuthorizationPolicies.StudioStaff)).Succeeded);
        Assert.False(await new SpaceStaffGuard(circuit).IsStaffOfAsync(new TenantId(Space), default));
    }

    [Fact]
    public async Task AStudentAccountWithTheTenantClaim_IsRefused()
    {
        using var circuit = Circuit(Person(FlowOSRoles.Student, Space));

        Assert.False(await new SpaceStaffGuard(circuit).IsStaffOfAsync(new TenantId(Space), default));
    }

    [Fact]
    public async Task AHost_OwnerOrAdministrator_PassesForTheirOwnSpace_AndNotForAnother()
    {
        using var circuit = Circuit(Person(FlowOSRoles.Host, Space));
        var guard = new SpaceStaffGuard(circuit);

        Assert.True(await guard.IsStaffOfAsync(new TenantId(Space), default));
        Assert.False(await guard.IsStaffOfAsync(new TenantId(Guid.NewGuid()), default));
    }

    [Fact]
    public async Task AHostWithoutATenantClaim_IsRefused()
    {
        using var circuit = Circuit(Person(FlowOSRoles.Host, tenant: null));

        Assert.False(await new SpaceStaffGuard(circuit).IsStaffOfAsync(new TenantId(Space), default));
    }
}
