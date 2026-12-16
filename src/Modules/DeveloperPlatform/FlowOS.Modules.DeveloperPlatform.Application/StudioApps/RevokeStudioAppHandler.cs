// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

public sealed class RevokeStudioAppHandler(ITenantAppInstallationRepository installations, ISpaceAuthority spaces, TimeProvider clock)
{
    // The token stops at once: every API call reads its installation (ResolveApiCallerHandler), no cache.
    public async Task HandleAsync(PlatformActorId actor, TenantId space, AppInstallationId installationId, CancellationToken cancellationToken)
    {
        await SpaceManagers.RequireAsync(spaces, actor, space, cancellationToken).ConfigureAwait(false);
        var installation = await installations.FindAsync(installationId, cancellationToken).ConfigureAwait(false);
        if (installation is null || installation.TenantId != space)
            throw new InvalidOperationException("developer_platform.studio_app_not_found");
        installation.Uninstall(actor, clock.GetUtcNow());
        await installations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
