// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Modules.Notifications.Application.Queries;

// #6279 — one channel's delivery of an event. A card is one event however many channels carried it, and
// it states what happened on each of them, so the delivery half of a row travels on its own.
public sealed record NotificationDeliveryDto(string Channel, string Status, bool WillRetry, string? FailureCode)
{
    // Same verdicts as NotificationDto's (#3672): Failed alone is not the failure test, WillRetry is.
    public bool DeliveryFailedForGood => Status == nameof(NotificationDeliveryStatus.Failed) && !WillRetry;

    public bool DeliveryRetrying => Status == nameof(NotificationDeliveryStatus.Failed) && WillRetry;

    public bool DeliveryConfirmed => Status == nameof(NotificationDeliveryStatus.Sent);
}
