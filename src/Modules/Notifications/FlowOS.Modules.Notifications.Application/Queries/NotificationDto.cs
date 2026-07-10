using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Modules.Notifications.Application.Queries;

public sealed record NotificationDto(
    Guid Id,
    string Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey,
    string Status,
    DateTimeOffset RequestedAtUtc,
    bool IsRead = false)
{
    public static NotificationDto From(NotificationRequest n) => new(
        n.Id.Value,
        n.Channel.ToString(),
        n.TemplateKey,
        n.RecipientRef,
        n.CorrelationKey,
        n.Status.ToString(),
        n.RequestedAtUtc,
        n.IsRead);
}
