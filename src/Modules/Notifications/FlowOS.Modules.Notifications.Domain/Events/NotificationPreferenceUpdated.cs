// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

public sealed record NotificationPreferenceUpdated(
    TenantId TenantId,
    NotificationPreferenceId PreferenceId,
    string RecipientId,
    string NotificationType,
    NotificationChannel Channel,
    bool IsEnabled);
