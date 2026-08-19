// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface INotificationPreferenceRepository
{
    Task<NotificationPreference?> FindAsync(TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken cancellationToken);
    Task AddAsync(NotificationPreference preference, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
