// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Privacy;

/// <summary>
/// The Identity-backed reader for <see cref="IAccountProfileSource"/> (#4698). Lives in the composition
/// root because that is where identity is reachable: <c>FlowOSUser</c> is ASP.NET Identity's entity, and
/// no module owns a repository over it.
/// </summary>
internal sealed class IdentityAccountProfileSource : IAccountProfileSource
{
    private readonly UserManager<FlowOSUser> _users;

    public IdentityAccountProfileSource(UserManager<FlowOSUser> users) => _users = users;

    public async Task<AccountProfileExport?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // PlatformActorId IS the account id — the same equality every dispatch worker resolves a
        // recipient by.
        var user = await _users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        if (user is null)
            return null;

        var roles = await _users.GetRolesAsync(user).ConfigureAwait(false);

        return new AccountProfileExport(
            user.Id,
            user.Email,
            user.EmailConfirmed,
            user.UserName,
            user.PhoneNumber,
            user.PhoneNumberConfirmed,
            user.TwoFactorEnabled,
            user.TenantId?.Value,
            user.ActiveFacetRole,
            user.AvatarRef,
            user.Attribution is { } a
                ? new AccountAttributionExport(a.UtmSource, a.UtmMedium, a.UtmCampaign, a.UtmTerm, a.UtmContent, a.ReferrerHost)
                : null,
            user.DeauthorizedFacebookUserId,
            [.. roles.OrderBy(r => r, StringComparer.Ordinal)]);
    }
}
