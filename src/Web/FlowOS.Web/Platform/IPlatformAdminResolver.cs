// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Platform;

// #3883 — addresses THE SET of platform administrators. Recipients elsewhere in FlowOS are individual
// actors, and a platform-scoped obligation (a GDPR request has no tenant and no one owner) is owed to
// whoever currently holds the role, not to a person named when the code was written.
//
// The roster is ROLE MEMBERSHIP, deliberately not `Platform:Admins` configuration. That key is the
// SEEDER's input and PlatformAdminSeeder grants only — it never revokes — so the config list is a record
// of who was once granted the role, which is a different set from who holds it now. Reading it as a
// roster is how a revoked administrator keeps being told about legal deadlines they can no longer act on,
// and a directly-granted one is never told at all. (#3922 moved the conversion lead alert — the last
// caller still reading that key — onto this resolver, so no roster is read from configuration anywhere;
// `Platform:Admins` is the seeder's input and nothing else.)
//
// Both roles the `PlatformAdmin` authorization policy accepts are included, so the set told about a
// privacy request is exactly the set that can open the queue to act on it — one place to change, not two
// that can disagree.
public interface IPlatformAdminResolver
{
    // May be empty: an environment with no platform administrator has nobody to tell, which is a state a
    // caller must handle (and say so) rather than a failure to raise.
    Task<IReadOnlyList<PlatformActorId>> ResolveAdminActorsAsync(CancellationToken cancellationToken);
}

internal sealed class IdentityPlatformAdminResolver : IPlatformAdminResolver
{
    private static readonly string[] AdminRoles = [FlowOSRoles.PlatformOwner, FlowOSRoles.PlatformAdmin];

    private readonly UserManager<FlowOSUser> _users;

    public IdentityPlatformAdminResolver(UserManager<FlowOSUser> users) => _users = users;

    public async Task<IReadOnlyList<PlatformActorId>> ResolveAdminActorsAsync(CancellationToken cancellationToken)
    {
        // Cross-module rule: only a Web class reads Identity (see IdentityTenantHostResolver, #3142).
        var actorIds = new List<Guid>();
        foreach (var role in AdminRoles)
        {
            var holders = await _users.GetUsersInRoleAsync(role).ConfigureAwait(false);
            actorIds.AddRange(holders.Select(u => u.Id));
        }

        // Distinct because one person commonly holds both roles, and ordered so the fan-out is stable
        // across replays — the same event notifies the same people in the same order.
        return actorIds
            .Distinct()
            .OrderBy(id => id)
            .Select(id => new PlatformActorId(id))
            .ToList();
    }
}
