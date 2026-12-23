// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3478 — an unsettled order as a feed row in the «Оплати» cell: money the studio is OWED, sitting in
/// the same list as money it received. It is its own kind, never a <see cref="PaymentFeedItem"/> built
/// over a synthesized payment — a debt is the ABSENCE of a settlement, and dressing it as a payment is
/// how something nobody paid gets counted as a payment (canon: components/DebtDetail/spec.md).
/// </summary>
/// <remarks>
/// #6846 — figure-focus, like <c>PaymentFeedItem</c>: the essence is the amount STILL OWED, not the order's
/// total — the row must answer the question the host is actually asking. The state word («не оплачено» /
/// «оплачено частково») is the right-column status mark; the eyebrow is the class title. A partially settled
/// order says both numbers on the detail line, because "400 of 900" and "400" mean different things to
/// whoever is collecting.
/// </remarks>
public sealed record DebtFeedItem(HostDebtView Debt, string? Age = null) : IEventFeedItem
{
    public bool IsPartiallySettled => Debt.SettledKopecks > 0;

    Guid IFeedItem.Id => Debt.OrderId;
    string IFeedItem.Title => AdminMoneyDisplay.FormatCompact(Debt.OutstandingKopecks);
    bool IEventFeedItem.EssenceIsFigure => true;
    DateTimeOffset IFeedItem.FeedTime => Debt.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Debt.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Debt.CreatedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — deliberately no face, even though Debt.ClientId/ClientDisplayName are known: the row's
    // subject is the unsettled ORDER (an absence of settlement), the same record-not-payer treatment as
    // its PaymentFeedItem/CreditFeedItem siblings in the same «Оплати» list.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The class title, small, above the amount; an entity and row data (#6846, as PaymentFeedItem).
    string IEventFeedItem.StudioName => PaymentDescriptionFormatter.Localize(Debt.Description);
    bool IEventFeedItem.EyebrowIsRowData => true;
    bool IEventFeedItem.StudioNameIsEntityName => true;

    // #8757 — the ListRow board: the payer is the name, the class, the state and (on a teacher's list) the studio are the detail, what is STILL owed is the figure, and the
    // move is «Нагадати».
    ListRowFacts? IEventFeedItem.ListRow => new(
        Debt.ClientDisplayName is { Length: > 0 } payer ? payer : PaymentDescriptionFormatter.Localize(Debt.Description),
        ListRowFacts.JoinDetail(
            Debt.ClientDisplayName is { Length: > 0 } ? PaymentDescriptionFormatter.Localize(Debt.Description) : null,
            DebtStateFormatter.Localize(IsPartiallySettled),
            Debt.StudioName),
        AdminMoneyDisplay.FormatCompact(Debt.OutstandingKopecks),
        Debt.Remindable ? FeedRowAction.Remind : null,
        Age);

    // An unsettled order asks the operator to collect — a warning ink either way.
    string? IEventFeedItem.StatusSuffix => DebtStateFormatter.Localize(IsPartiallySettled);
    FeedStatusTone IEventFeedItem.StatusTone => FeedStatusTone.Warning;

    string? IEventFeedItem.Location => OwningStudioLabel.Detail(
        IsPartiallySettled
            ? string.Format(CultureInfo.CurrentCulture, AdminText.Get("Debt.OfTotal"), AdminMoneyDisplay.FormatCompact(Debt.AmountDueKopecks))
            : null,
        Debt.StudioName);

    // #6323 — a part-paid order's detail leads with an amount (the order's total), not a place. The glyph stays
    // constant (FeedItemMetaIconLawTests reads it off an uninitialized instance), so a whole debt's studio-only
    // detail also sits under it; Payment and Credit, whose detail is only ever the studio, use the pin.
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
