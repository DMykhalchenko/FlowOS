// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class EfTenantAppInstallationRepository(DeveloperPlatformDbContext db) : ITenantAppInstallationRepository
{
    public Task<TenantAppInstallation?> FindLiveAsync(TenantId tenantId, AppRegistrationId appId, CancellationToken cancellationToken) =>
        db.TenantAppInstallations.FirstOrDefaultAsync(
            i => i.TenantId == tenantId && i.AppId == appId && i.RevokedAt == null, cancellationToken);

    public async Task<IReadOnlyList<TenantAppInstallation>> GetLiveOfDeveloperAsync(
        DeveloperAccountId developerId, CancellationToken cancellationToken) =>
        await db.TenantAppInstallations
            .Where(i => i.RevokedAt == null
                && db.AppRegistrations.Any(a => a.Id == i.AppId && a.DeveloperId == developerId))
            .OrderBy(i => i.InstalledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TenantAppInstallation>> GetLiveOfAppAsync(AppRegistrationId appId, CancellationToken cancellationToken) =>
        await db.TenantAppInstallations
            .Where(i => i.AppId == appId && i.RevokedAt == null)
            .OrderBy(i => i.InstalledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<TenantAppInstallation?> FindAsync(AppInstallationId id, CancellationToken cancellationToken) =>
        db.TenantAppInstallations.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TenantAppInstallation>> GetLiveOfTenantAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        await db.TenantAppInstallations
            .Where(i => i.TenantId == tenantId && i.RevokedAt == null)
            .OrderBy(i => i.InstalledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(TenantAppInstallation installation) => db.TenantAppInstallations.Add(installation);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
