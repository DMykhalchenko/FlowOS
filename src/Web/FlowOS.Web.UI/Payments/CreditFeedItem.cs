// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Payments;

/// <summary>
/// #4904 — an over-settled order as a feed row in the «Оплати» cell: money the studio has collected
/// TWICE, the inverse of <see cref="DebtFeedItem"/>. Its own kind, never a negative debt or a
/// synthesized payment — a credit's next-move question ("will this be given back?") differs from
/// both siblings' (canon: components/CreditDetail/spec.md).
/// </summary>
/// <remarks>
/// <c>Location</c> carries the credit amount (<c>-OutstandingKopecks</c>), never the order's total —
/// the same "answer what the host is actually asking" rule <see cref="DebtFeedItem"/> follows.
/// Unlike every other row in this cell, a credit row carries no window (see feed spec → «Оплати»):
/// <see cref="FeedTime"/> is the order's own creation instant so it still sorts sensibly among windowed
/// rows, not a proxy for "how long this has been overdue".
/// </remarks>
public sealed record CreditFeedItem(HostCreditView Credit) : IEventFeedItem
{
    Guid IFeedItem.Id => Credit.OrderId;
    string IFeedItem.Title => AdminMoneyDisplay.FormatCompact(-Credit.OutstandingKopecks);
    bool IEventFeedItem.EssenceIsFigure => true;
    DateTimeOffset IFeedItem.FeedTime => Credit.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Credit.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Credit.CreatedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — deliberately no face, same record-not-payer treatment as PaymentFeedItem/DebtFeedItem in
    // the same «Оплати» list: the row's subject is the over-settlement itself.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The class title, small, above the amount; an entity and row data (#6846, as PaymentFeedItem).
    string IEventFeedItem.StudioName => PaymentDescriptionFormatter.Localize(Credit.Description);
    bool IEventFeedItem.EyebrowIsRowData => true;
    bool IEventFeedItem.StudioNameIsEntityName => true;

    // Money received twice and still to be given back — the operator's move, so a warning ink.
    string? IEventFeedItem.StatusSuffix => CreditStateFormatter.Localize();
    FeedStatusTone IEventFeedItem.StatusTone => FeedStatusTone.Warning;

    string? IEventFeedItem.Location => OwningStudioLabel.Detail(null, Credit.StudioName);

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
