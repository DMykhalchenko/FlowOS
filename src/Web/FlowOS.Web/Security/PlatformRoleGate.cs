// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;

namespace FlowOS.Web.Security;

/// <summary>
/// The DEC-138 graded read of "how much of the platform backoffice may this account see" — Support ⊇
/// Operator ⊇ Admin ⊇ Owner. The same standing as <see cref="IPlatformAdminGate"/>: none of the four
/// levels is a facet (DEC-075, same reasoning `PlatformAdminGate`'s own header carries), so membership is
/// exactly the right question and this is the one place it is asked (#5990 — the first page to use the
/// graded levels rather than the flat Admin-only check).
/// </summary>
public interface IPlatformRoleGate
{
    Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user);

    // #5985/DEC-140 — every operator action on /platform/subscriptions except Confirm settlement gates at
    // this level. Added alongside its first caller rather than speculatively with the other two.
    Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user);

    Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user);
}

public sealed class PlatformRoleGate : IPlatformRoleGate
{
    private readonly IClientPermissionCheck _permissions;

    public PlatformRoleGate(IClientPermissionCheck permissions) => _permissions = permissions;

    public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user)
        => _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.PlatformSupport);

    public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user)
        => _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.PlatformOperator);

    public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user)
        => _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.PlatformAdmin);
}
