// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Payments;

// Adapts PaymentDto to IEventFeedItem for FlowCard rendering — the admin payment list and the
// Стрічка «Оплати» feed group (#2434) both reuse this.
// StudioName carries the payment status, localized via PaymentStatusFormatter (#2440 — was a raw
// enum-serialized string leaking to the UI); Location carries the formatted amount.
// EndUtc = CompletedAt when successful, FailedAt when failed, CreatedAt otherwise.
// #6743 — OwningStudioName is set only where a list spans studios (the teacher's «Оплати»); it rides on the detail
// line after the amount and as a «Студія» row in PaymentDetail. Null = every row is the viewer's own studio.
public sealed record PaymentFeedItem(PaymentDto Payment, string? OwningStudioName = null) : IEventFeedItem
{
    Guid IFeedItem.Id => Payment.Id;
    string IFeedItem.Title => PaymentDescriptionFormatter.Localize(Payment.Description);
    DateTimeOffset IFeedItem.FeedTime => Payment.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Payment.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Payment.CompletedAt ?? Payment.FailedAt ?? Payment.CreatedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — deliberately no face: the row's subject is the payment RECORD (its status), not one
    // identifiable payer. Payment.ClientId is a placeholder Guid.Empty in this view for exactly that
    // reason (see PaymentsFeedSource.ToDto), and StudioNameIsEntityName below already marks the eyebrow
    // as a status word rather than a name.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    string IEventFeedItem.StudioName => PaymentStatusFormatter.Localize(Payment.Status);
    // #5727 — was Money.ToDisplay() ("150.50 UAH"), the internal invariant form; this row is what the
    // operator actually reads, so it gets AdminMoneyDisplay's grouped uk-UA money shape instead.
    string? IEventFeedItem.Location => OwningStudioName is { Length: > 0 } studio
        ? $"{AdminMoneyDisplay.Format(Payment.AmountKopecks)} · {studio}"
        : AdminMoneyDisplay.Format(Payment.AmountKopecks);

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "payment";

    // #4046 / DEC-081 — StudioName carries the payment's STATE, not a name; the accent letter must fall
    // through to the essence instead of spelling the status.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
