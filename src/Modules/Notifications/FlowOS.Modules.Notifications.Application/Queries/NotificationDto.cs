// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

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
    string? FailureCode = null,
    // #4139 — the destination the dispatching handler decided and stored, for the surfaces that navigate
    // (the notification centre's card, and the EmailLetter CTA which has no viewer to ask). Only THIS key
    // is lifted out of Parameters: the bag also holds RecipientAddress, personal data held for the
    // delivery window (#3915), and exposing the whole bag to a page would put it on a read path that has
    // no business seeing it.
    string? TargetRoute = null,
    // #5502 — the free-form template data (Name, ClassName, …) a surface may hand to
    // `INotificationLabelResolver.Label` so the headline can name the subject instead of saying
    // «Хтось»/"Someone" — mirrors the email/messenger resolvers, which already substitute from this same
    // bag. RecipientAddress and TargetRoute are excluded: one is personal data scoped to the delivery
    // window (#3915), the other is not template data at all (#4139) — this is everything ELSE.
    IReadOnlyDictionary<string, string>? LabelParameters = null,
    // #6279 — every channel copy of this event, when the row stands for an event rather than one row
    // (GetNotificationsByRecipientQuery). Null means this row is its own only delivery.
    IReadOnlyList<NotificationDeliveryDto>? Deliveries = null)
{
    public IReadOnlyList<NotificationDeliveryDto> AllDeliveries
        => Deliveries ?? [new NotificationDeliveryDto(Channel, Status, WillRetry, FailureCode)];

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

    // #6412 — distinct from DeliveryFailedForGood: the recipient has no address on this channel at
    // all, an expected outcome rather than a transport that rejected the message.
    public bool DeliveryUndeliverable => Status == nameof(NotificationDeliveryStatus.Undeliverable);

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
        n.FailureCode,
        // #3942's lesson applies to every read of Parameters, not only the entity's own: a pre-#3890 row
        // can materialize with a null bag, so this is asked defensively rather than dereferenced.
        n.Parameters?.GetValueOrDefault(NotificationParameterKeys.TargetRoute),
        n.Parameters?
            .Where(p => p.Key is not (NotificationParameterKeys.RecipientAddress or NotificationParameterKeys.TargetRoute))
            .ToDictionary(p => p.Key, p => p.Value));
}
