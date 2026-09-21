// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Security;

// #5976 / DEC-141 §6 — «sign out everywhere» has to end an OPEN Blazor circuit, not only a cookie.
//
// A circuit snapshots the principal when it starts and never looks at the account again: the default
// ServerAuthenticationStateProvider does no revalidation, and the security-stamp cookie check runs on HTTP
// requests, which a live circuit mostly does not make. So rotating the stamp ended cookies at their next
// check and left every already-open tab working until its user reloaded — for a lock meant to stop someone
// NOW, that is the whole gap. This is the framework's own revalidating provider, pointed at the stamp.
//
// Each check resolves its user manager from its OWN fresh scope (ADR-0014): the circuit's scoped DbContext is
// shared by every component on screen, and a background check overlapping a render is the crash that rule
// exists for.
internal sealed class FlowOSRevalidatingAuthenticationStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopeFactory,
    IOptions<IdentityOptions> options)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override TimeSpan RevalidationInterval => Interval;

    protected override async Task<bool> ValidateAuthenticationStateAsync(
        AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return await StampStillMatchesAsync(userManager, authenticationState.User);
    }

    private async Task<bool> StampStillMatchesAsync(UserManager<FlowOSUser> userManager, ClaimsPrincipal principal)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
            return false;
        // An account an operator locked is refused on its stamp alone (locking rotates it), but say so
        // directly too: a stamp that somehow survived must not keep a locked person's circuit alive.
        if (user.IsOperatorLocked)
            return false;
        if (!userManager.SupportsUserSecurityStamp)
            return true;

        var principalStamp = principal.FindFirstValue(options.Value.ClaimsIdentity.SecurityStampClaimType);
        var userStamp = await userManager.GetSecurityStampAsync(user);
        return principalStamp == userStamp;
    }
}
