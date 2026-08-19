// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public sealed record NotificationPreferenceDto(
    Guid Id,
    string RecipientId,
    string NotificationType,
    string Channel,
    bool IsEnabled)
{
    public static NotificationPreferenceDto From(NotificationPreference p) =>
        new(p.Id.Value, p.RecipientId, p.NotificationType, p.Channel.ToString(), p.IsEnabled);

    // A platform preference has no tenant, but it does have a recipient — the person — and that is what
    // the read side needs (#2678). Same `actor:<guid>` form the notification itself is addressed by, so a
    // caller cannot tell the two aggregates apart here, and does not need to.
    public static NotificationPreferenceDto From(PlatformNotificationPreference p) =>
        new(p.Id.Value, RecipientRef.ForActor(p.ActorId.Value).ToString(), p.NotificationType, p.Channel.ToString(), p.IsEnabled);
}
