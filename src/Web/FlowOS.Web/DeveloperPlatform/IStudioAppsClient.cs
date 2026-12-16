// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.StudioApps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Web.DeveloperPlatform;

public interface IStudioAppsClient
{
    Task<IReadOnlyList<StudioAppRow>> ListAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);

    Task<string> SpaceNameAsync(TenantId space, CancellationToken cancellationToken);

    Task<StudioAppDetail?> ReadAsync(PlatformActorId actor, TenantId space, AppInstallationId installation, CancellationToken cancellationToken);

    Task<bool> RevokeAsync(PlatformActorId actor, TenantId space, AppInstallationId installation, CancellationToken cancellationToken);

    Task<bool> ReportAsync(PlatformActorId actor, TenantId space, AppInstallationId installation, string description, CancellationToken cancellationToken);
}
