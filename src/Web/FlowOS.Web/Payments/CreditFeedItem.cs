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
    string IFeedItem.Title => PaymentDescriptionFormatter.Localize(Credit.Description);
    DateTimeOffset IFeedItem.FeedTime => Credit.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Credit.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Credit.CreatedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — deliberately no face, same record-not-payer treatment as PaymentFeedItem/DebtFeedItem in
    // the same «Оплати» list: the row's subject is the over-settlement itself, and StudioName below
    // already marks the eyebrow as a status word rather than the payer's name.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    string IEventFeedItem.StudioName => CreditStateFormatter.Localize();

    // #4046 / DEC-081 — StudioName carries the credit's STATE word («переплата»), not a name, the same
    // convention DebtFeedItem uses for «не оплачено».
    bool IEventFeedItem.StudioNameIsEntityName => false;

    string? IEventFeedItem.Location => OwningStudioLabel.AfterAmount(AdminMoneyDisplay.Format(-Credit.OutstandingKopecks), Credit.StudioName);

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
