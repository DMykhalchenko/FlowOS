// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.Installations;

public interface ITenantAppInstallationRepository
{
    Task<TenantAppInstallation?> FindLiveAsync(TenantId tenantId, AppRegistrationId appId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantAppInstallation>> GetLiveOfDeveloperAsync(DeveloperAccountId developerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantAppInstallation>> GetLiveOfAppAsync(AppRegistrationId appId, CancellationToken cancellationToken);
    Task<TenantAppInstallation?> FindAsync(AppInstallationId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantAppInstallation>> GetLiveOfTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    void Add(TenantAppInstallation installation);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
