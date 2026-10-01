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
/// <c>StudioName</c> carries the state word the row reads by («не оплачено» / «не оплачено · частково»),
/// mirroring how <c>PaymentFeedItem</c> carries the payment's localized status there; <c>Location</c>
/// carries the amount STILL OWED, not the order's total — the row must answer the question the host is
/// actually asking. A partially settled order says both numbers, because "400 of 900" and "400" mean
/// different things to whoever is collecting.
/// </remarks>
public sealed record DebtFeedItem(HostDebtView Debt) : IEventFeedItem
{
    public bool IsPartiallySettled => Debt.SettledKopecks > 0;

    Guid IFeedItem.Id => Debt.OrderId;
    string IFeedItem.Title => PaymentDescriptionFormatter.Localize(Debt.Description);
    DateTimeOffset IFeedItem.FeedTime => Debt.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Debt.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Debt.CreatedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — deliberately no face, even though Debt.ClientId/ClientDisplayName are known: the row's
    // subject is the unsettled ORDER (an absence of settlement), the same record-not-payer treatment as
    // its PaymentFeedItem/CreditFeedItem siblings in the same «Оплати» list, and StudioNameIsEntityName
    // below already marks the eyebrow as a status word rather than the client's name.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    string IEventFeedItem.StudioName => DebtStateFormatter.Localize(IsPartiallySettled);

    // #4046 / DEC-081 — StudioName carries the debt's STATE (unsettled / partially settled), not a name.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    string? IEventFeedItem.Location => OwningStudioLabel.AfterAmount(
        IsPartiallySettled
            ? string.Format(CultureInfo.CurrentCulture, AdminText.Get("Debt.OutstandingOf"), AdminMoneyDisplay.Format(Debt.OutstandingKopecks), AdminMoneyDisplay.Format(Debt.AmountDueKopecks))
            : AdminMoneyDisplay.Format(Debt.OutstandingKopecks),
        Debt.StudioName);

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
