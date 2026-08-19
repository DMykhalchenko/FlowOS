// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

public sealed record NotificationSent(
    TenantId TenantId,
    NotificationId NotificationId,
    NotificationChannel Channel,
    DateTimeOffset DeliveredAtUtc,
    string ProviderMessageId,
    string AttemptKey);
