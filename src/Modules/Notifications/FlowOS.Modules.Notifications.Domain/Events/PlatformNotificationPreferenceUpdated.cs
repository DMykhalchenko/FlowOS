// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// The platform-scoped twin of NotificationPreferenceUpdated (#2678). It carries no TenantId — not an
// omission: the preference it announces belongs to a PERSON, in every studio and in none.
public sealed record PlatformNotificationPreferenceUpdated(
    PlatformActorId ActorId,
    NotificationPreferenceId PreferenceId,
    string NotificationType,
    NotificationChannel Channel,
    bool IsEnabled);
