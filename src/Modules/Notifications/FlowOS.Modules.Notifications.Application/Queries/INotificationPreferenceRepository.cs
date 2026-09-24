// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface INotificationPreferenceRepository
{
    Task<NotificationPreference?> FindAsync(TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken cancellationToken);
    // #6095, DEC-137 §4/§6 — the account-merge step needs every tenant's rows for a recipient, not one
    // tenant's, since the same platform actor's preferences are tenant-owned and may exist in several.
    Task<IReadOnlyList<NotificationPreference>> GetByRecipientAcrossTenantsAsync(string recipientId, CancellationToken cancellationToken);
    Task AddAsync(NotificationPreference preference, CancellationToken cancellationToken);
    Task RemoveRangeAsync(IReadOnlyList<NotificationPreference> preferences, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
