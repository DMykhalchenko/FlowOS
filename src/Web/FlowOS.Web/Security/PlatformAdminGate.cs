// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.Web.Security;

/// <summary>
/// Answers "is this account a platform administrator" — the one place that question is asked.
/// </summary>
/// <remarks>
/// <para>Deliberately NOT a facet question, and so deliberately not <c>ActiveFacetRoles</c>. #2762's rule
/// is that a gate must look at what the EFFECT looks at, and the effect here — amending the platform's
/// legal instruments — reaches the platform whatever hat the person is wearing. <c>PlatformAdmin</c> is
/// authorization, not a facet: <c>FlowOSUser</c> refuses to wear it (#2583, DEC-075), so there is no
/// active facet for the resolver to compare against and membership is the correct question.</para>
///
/// <para>It exists as a named primitive rather than an inline check in each page for the same reason
/// <c>ActiveFacetRoles</c> does: two surfaces deriving the same gate by hand is how four surfaces got it
/// wrong in #2762. One entry on the <c>ActiveFacetGateGuardTests</c> allowlist, not one per page.</para>
/// </remarks>
public interface IPlatformAdminGate
{
    Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask);

    /// <summary>DEC-319 (#7580): may the caller work the privacy requests and the legal documents — an Owner, an Admin or a holder of «Юрист».</summary>
    Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask);
}

public sealed class PlatformAdminGate : IPlatformAdminGate
{
    private readonly IClientPermissionCheck _permissions;

    public PlatformAdminGate(IClientPermissionCheck permissions) => _permissions = permissions;

    public async Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
    {
        if (authenticationStateTask is null)
            return false;

        var state = await authenticationStateTask.ConfigureAwait(false);

        // The same IAuthorizationService that backs every [Authorize(Policy = …)] — one interpretation
        // of the policy, never a second hand-rolled copy (#2723).
        return await _permissions.IsAuthorizedAsync(state.User, AuthorizationPolicies.PlatformAdmin)
            .ConfigureAwait(false);
    }

    public async Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask)
    {
        if (authenticationStateTask is null)
            return false;

        var state = await authenticationStateTask.ConfigureAwait(false);
        return await _permissions.IsAuthorizedAsync(state.User, AuthorizationPolicies.PlatformLegal)
            .ConfigureAwait(false);
    }
}
