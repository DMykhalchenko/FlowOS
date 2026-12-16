// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

internal static class SpaceManagers
{
    // The apps of a space are read and changed by its owner or an administrator only (ADR-0028, owner ruling 2026-12-14).
    internal static async Task RequireAsync(ISpaceAuthority spaces, PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        if (!await spaces.IsOwnerOrAdminAsync(actor, space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("developer_platform.space_manager_required");
    }
}
