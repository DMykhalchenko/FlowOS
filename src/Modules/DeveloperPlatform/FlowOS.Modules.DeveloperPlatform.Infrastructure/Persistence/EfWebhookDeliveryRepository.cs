// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class EfWebhookDeliveryRepository(DeveloperPlatformDbContext db) : IWebhookDeliveryRepository
{
    public Task<bool> ExistsAsync(AppInstallationId installationId, Guid sourceMessageId, CancellationToken cancellationToken) =>
        db.WebhookDeliveries.AnyAsync(
            d => d.InstallationId == installationId && d.SourceMessageId == sourceMessageId, cancellationToken);

    public async Task<IReadOnlyList<WebhookDelivery>> GetDueAsync(DateTimeOffset now, int batch, CancellationToken cancellationToken) =>
        await db.WebhookDeliveries
            .Where(d => d.Status == WebhookDeliveryStatus.Pending && d.NextAttemptAt <= now)
            .OrderBy(d => d.NextAttemptAt)
            .Take(batch)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<AppInstallationId, int>> CountFailedAsync(
        TenantId tenantId, IReadOnlyCollection<AppInstallationId> installationIds, CancellationToken cancellationToken) =>
        await db.WebhookDeliveries
            .Where(d => d.TenantId == tenantId && d.Status == WebhookDeliveryStatus.Failed && installationIds.Contains(d.InstallationId))
            .GroupBy(d => d.InstallationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<WebhookDelivery>> GetFailedAsync(
        TenantId tenantId, AppInstallationId installationId, int take, CancellationToken cancellationToken) =>
        await db.WebhookDeliveries
            .Where(d => d.TenantId == tenantId && d.InstallationId == installationId && d.Status == WebhookDeliveryStatus.Failed)
            .OrderByDescending(d => d.FinishedAt)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(WebhookDelivery delivery) => db.WebhookDeliveries.Add(delivery);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
