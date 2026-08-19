// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Attendance;

// #3142 — resolves the actor to anchor a clock-opened class's Host part, when there is no acting human
// (owner ruling: the tenant's owner/host actor). Abstracted behind an interface so the sweep logic stays
// testable without Identity: only the Web implementation touches UserManager, never a module.
public interface ITenantHostResolver
{
    // The tenant's host actor, or null when the studio has no Host account (in which case the sweep must
    // skip the slot rather than anchor the class on nobody).
    Task<PlatformActorId?> ResolveHostActorAsync(TenantId tenantId, CancellationToken cancellationToken);
}

internal sealed class IdentityTenantHostResolver : ITenantHostResolver
{
    private readonly UserManager<FlowOSUser> _users;

    public IdentityTenantHostResolver(UserManager<FlowOSUser> users) => _users = users;

    public async Task<PlatformActorId?> ResolveHostActorAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        // FlowOS has no "owner" marker distinct from the Host role, so the host actor IS the tenant's
        // Host-role account. A studio can in principle have more than one Host (owner + host staff); the
        // choice is DETERMINISTIC (ordered by id) so the same class always anchors on the same actor across
        // sweeps, and the part is Pending anyway — the anchored host still confirms through the closing
        // form (#3144) before any host trust moves. Cross-module rule: only this Web class reads Identity.
        var hosts = await _users.GetUsersInRoleAsync(FlowOSRoles.Host).ConfigureAwait(false);
        var hostUser = hosts
            .Where(u => u.TenantId == tenantId)
            .OrderBy(u => u.Id)
            .FirstOrDefault();

        return hostUser is null ? null : new PlatformActorId(hostUser.Id);
    }
}
