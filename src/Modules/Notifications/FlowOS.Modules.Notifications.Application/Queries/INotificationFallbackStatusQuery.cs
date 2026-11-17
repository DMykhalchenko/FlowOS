// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// DEC-265 (D22-R4) — the delivery status of the request of ONE channel for the same matter (recipient + correlation key), or null when there is none.
// A fallback request (Telegram, Messenger, Email) asks it about the push before it goes out. A narrow port of its own rather than a member of
// INotificationRepository, which a dozen test doubles implement for reasons that have nothing to do with fallbacks.
public interface INotificationFallbackStatusQuery
{
    Task<NotificationDeliveryStatus?> GetStatusForCorrelationAsync(
        TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, CancellationToken cancellationToken);
}
