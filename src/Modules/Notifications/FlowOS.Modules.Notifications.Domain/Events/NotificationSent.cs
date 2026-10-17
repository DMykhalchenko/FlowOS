// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

public sealed record NotificationSent(
    // Null for a request with no studio (DEC-366): a class with no studio sends its reminder and closed-class email to a person, not under a tenant.
    TenantId? TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    DateTimeOffset DeliveredAtUtc,
    string ProviderMessageId,
    string AttemptKey);
