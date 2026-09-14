// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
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
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;
    string IEventFeedItem.StudioName => CreditStateFormatter.Localize();

    // #4046 / DEC-081 — StudioName carries the credit's STATE word («переплата»), not a name, the same
    // convention DebtFeedItem uses for «не оплачено».
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // #5626 — EndUtc above (Credit.CreatedAt) is always in the past; see PaymentFeedItem's own note.
    bool IEventFeedItem.ShowPastMark => false;

    string? IEventFeedItem.Location => Money.FromKopecks(-Credit.OutstandingKopecks).ToDisplay();

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
