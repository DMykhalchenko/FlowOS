using FlowOS.Modules.Notifications.Domain.Aggregates;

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
}
