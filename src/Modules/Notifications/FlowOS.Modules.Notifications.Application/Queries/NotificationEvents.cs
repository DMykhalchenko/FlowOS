// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// #6279 — one event is one notification to its reader (owner, 2026-09-25). A NotificationRequest is one
// row per CHANNEL, so without this one event sent on Telegram, email and in-app was three cards. The event
// is (tenant, template, CorrelationKey) — the same rule the bell's count and the per-card mark-read use —
// and deliberately not RecipientRef, because one person is addressed by several refs (actor: + client:).
// A row with an empty CorrelationKey has no subject to share and stands alone.
public static class NotificationEvents
{
    public static IReadOnlyList<NotificationDto> Group(IEnumerable<NotificationRequest> rows)
        => [.. rows
            .GroupBy(EventKey)
            .Select(ToEvent)
            .OrderByDescending(n => n.RequestedAtUtc)];

    private static (Guid Tenant, string Template, string Correlation, Guid Row) EventKey(NotificationRequest n)
        => n.CorrelationKey.Length == 0
            ? (n.TenantId.Value, n.TemplateKey, n.CorrelationKey, n.Id.Value)
            : (n.TenantId.Value, n.TemplateKey, n.CorrelationKey, Guid.Empty);

    // The card reads as its in-app copy when there is one (that copy is the notification centre's own),
    // else its newest; it is unread while ANY copy is, and dated by its newest copy.
    private static NotificationDto ToEvent(IEnumerable<NotificationRequest> copies)
    {
        var ordered = copies.OrderByDescending(n => n.RequestedAtUtc).ToList();
        var representative = ordered.FirstOrDefault(n => n.Channel == NotificationChannel.InApp) ?? ordered[0];

        return NotificationDto.From(representative) with
        {
            RequestedAtUtc = ordered[0].RequestedAtUtc,
            IsRead = ordered.TrueForAll(n => n.IsRead),
            Deliveries = [.. ordered.Select(n => new NotificationDeliveryDto(
                n.Channel.ToString(), n.Status.ToString(), n.WillRetry, n.FailureCode))],
        };
    }
}
