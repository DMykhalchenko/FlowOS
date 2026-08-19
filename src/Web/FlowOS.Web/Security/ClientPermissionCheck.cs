// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace FlowOS.Web.Security;

// #2723/#2637-class fix — the shared "can I do X" primitive. Every UI surface that used to hand-roll
// its own IsInRole check (nav visibility, page-adjacent edit gates, settings tabs) drifted from the
// server's own [Authorize(Policy=...)] the moment the two disagreed (#637, #1067, #1272, #1831,
// #2647 — same root cause five times). This wraps IAuthorizationService — the SAME evaluator that
// backs every [Authorize(Policy=...)] in Program.cs — so a nav/gate check can never diverge from the
// policy it is standing in for: there is only one place AuthorizationPolicies.* is interpreted.
public interface IClientPermissionCheck
{
    Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName);
}

public sealed class ClientPermissionCheck : IClientPermissionCheck
{
    private readonly IAuthorizationService _authorization;

    public ClientPermissionCheck(IAuthorizationService authorization) => _authorization = authorization;

    public async Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName)
    {
        var result = await _authorization.AuthorizeAsync(user, policyName).ConfigureAwait(false);
        return result.Succeeded;
    }
}
