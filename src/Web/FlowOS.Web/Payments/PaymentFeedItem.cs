// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Payments;

// Adapts PaymentDto to IEventFeedItem for FlowCard rendering — the admin payment list and the
// Стрічка «Оплати» feed group (#2434) both reuse this.
// #6846 — a FIGURE-focus row: the essence line is the AMOUNT (large), the eyebrow is the class title, the
// status is a coloured mark in the right column (StatusSuffix + StatusTone, localized via
// PaymentStatusFormatter, #2440). Location carries only the owning studio.
// EndUtc = CompletedAt when successful, FailedAt when failed, CreatedAt otherwise.
// #6743 — OwningStudioName is set only where a list spans studios (the teacher's «Оплати»); it is the detail
// line and a «Студія» row in PaymentDetail. Null = every row is the viewer's own studio.
public sealed record PaymentFeedItem(PaymentDto Payment, string? OwningStudioName = null) : IEventFeedItem
{
    Guid IFeedItem.Id => Payment.Id;
    // #6846 — the amount is the essence. #5727 — AdminMoneyDisplay's grouped uk-UA money shape, not the
    // internal "150.50 UAH" form.
    string IFeedItem.Title => AdminMoneyDisplay.Format(Payment.AmountKopecks);
    bool IEventFeedItem.EssenceIsFigure => true;
    DateTimeOffset IFeedItem.FeedTime => Payment.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Payment.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Payment.CompletedAt ?? Payment.FailedAt ?? Payment.CreatedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — deliberately no face: the row's subject is the payment RECORD (its status), not one
    // identifiable payer. Payment.ClientId is a placeholder Guid.Empty in this view for exactly that
    // reason (see PaymentsFeedSource.ToDto).
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The class title, small, above the amount; row data, so the constant-eyebrow collapse never drops it (#6845).
    // It names the ENTITY the money is for, so it is the accent letter's source (#4046) — never the amount.
    string IEventFeedItem.StudioName => PaymentDescriptionFormatter.Localize(Payment.Description);
    bool IEventFeedItem.EyebrowIsRowData => true;
    bool IEventFeedItem.StudioNameIsEntityName => true;

    string? IEventFeedItem.StatusSuffix => PaymentStatusFormatter.Localize(Payment.Status);
    FeedStatusTone IEventFeedItem.StatusTone => PaymentStatusFormatter.Tone(Payment.Status);

    string? IEventFeedItem.Location => OwningStudioLabel.Detail(null, OwningStudioName);

    // #8757 — the ListRow board: the payer is the name, the class, the state and (on a teacher's list) the studio are the detail, the amount is the figure. A payment the
    // studio owes back asks for «Повернути» (RefundOwed); every other payment is history and carries no move.
    ListRowFacts? IEventFeedItem.ListRow => new(
        Payment.ClientDisplayName is { Length: > 0 } payer ? payer : PaymentDescriptionFormatter.Localize(Payment.Description),
        ListRowFacts.JoinDetail(
            Payment.ClientDisplayName is { Length: > 0 } ? PaymentDescriptionFormatter.Localize(Payment.Description) : null,
            PaymentsWeek.IsReceived(Payment) || PaymentsWeek.IsReturned(Payment) ? null : PaymentStatusFormatter.Localize(Payment.Status),
            OwningStudioName),
        AdminMoneyDisplay.FormatCompact(Payment.AmountKopecks),
        string.Equals(Payment.Status, nameof(PaymentStatus.RefundOwed), StringComparison.OrdinalIgnoreCase) ? FeedRowAction.Refund : null,
        // Money that moved (kept or going back) is a history row of the board Payments; a payment still in flight or failed keeps the disc row with its state in words.
        At: PaymentsWeek.IsReceived(Payment) || PaymentsWeek.IsReturned(Payment) ? Payment.CreatedAt : null,
        Mark: PaymentsWeek.MarkOf(Payment),
        MarkLabel: PaymentsWeek.MarkLabelOf(Payment),
        Struck: PaymentsWeek.IsReturned(Payment));

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
