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
    bool IsRead = false,
    // #3672 — the delivery half of the row, which the personal centre used to omit entirely: it rendered
    // the channel name and nothing else, so a notification whose delivery had failed for good looked
    // exactly like one that arrived, over a caption naming the channel that failed to carry it.
    bool WillRetry = false,
    string? FailureCode = null)
{
    // #3672 — the question a surface actually has: is this delivery over, and did it fail?
    //
    // NOT `Status == "Failed"`, which is the trap: MarkFailed sets Failed on EVERY failed attempt, so a
    // row can read Failed and be a minute away from arriving. Telling someone their notification did not
    // reach them, when it is about to, replaces one lie with another. The retry ceiling that decides this
    // lives per-channel in the Web dispatchers (Telegram 3, Email 5) and is deliberately not restated
    // here — `WillRetry` carries the dispatcher's own verdict instead, taken at the moment of failure.
    public bool DeliveryFailedForGood => Status == nameof(NotificationDeliveryStatus.Failed) && !WillRetry;

    // Failed, but another attempt is scheduled. Distinct from the above because the two ask different
    // things of the reader: one is news, the other is nothing to act on yet.
    public bool DeliveryRetrying => Status == nameof(NotificationDeliveryStatus.Failed) && WillRetry;

    public bool DeliveryConfirmed => Status == nameof(NotificationDeliveryStatus.Sent);

    public static NotificationDto From(NotificationRequest n) => new(
        n.Id.Value,
        n.Channel.ToString(),
        n.TemplateKey,
        n.RecipientRef,
        n.CorrelationKey,
        n.Status.ToString(),
        n.RequestedAtUtc,
        n.IsRead,
        n.WillRetry,
        n.FailureCode);
}
