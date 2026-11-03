// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Shop;

// Adapts an order to IEventFeedItem for FlowCard rendering in the «Замовлення» cell (#2520).
//
// An order IS an event (it was placed at an instant), so it keeps its clock. Today every shop order is Confirmed
// at birth, so every row is history, below «зараз». IsPending is dormant: it is what a PENDING order — one the
// operator has yet to settle — would use to sit above «зараз», as in «Оплати», once shop orders are paid for
// (ADR-0017, its own Feature); no order can be Pending until then.
public sealed record OrderFeedItem(TenantOrderView Order, string Summary, string StatusLabel, string ClientName, string? FaceRef = null) : IEventFeedItem
{
    public bool IsPending => Order.Status == nameof(Modules.Shop.Domain.Aggregates.OrderStatus.Pending);

    // ONLY a CONFIRMED order can be cancelled — Order.Cancel() throws "shop.order_not_cancellable" for a
    // Pending one and no-ops for an already-cancelled one. The RETIRED PAGE GOT THIS WRONG: it hid the
    // button only for a Cancelled order, so it offered «Скасувати» on a Pending order where the domain
    // refuses — a button that could only ever produce an error. Found by driving the action live (#2520);
    // no unit test asserted it, because the page's own rule was the thing being asserted.
    // The cell asks the DOMAIN, not the retired screen.
    public bool CanCancel => Order.Status == nameof(Modules.Shop.Domain.Aggregates.OrderStatus.Confirmed);

    Guid IFeedItem.Id => Order.OrderId;
    string IFeedItem.Title => Summary;
    DateTimeOffset IFeedItem.FeedTime => Order.PlacedAt;
    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    DateTimeOffset IEventFeedItem.StartUtc => Order.PlacedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Order.PlacedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is the CLIENT who ordered; their face (Order.ClientActorId, resolved by
    // OrdersFeedSource) fills the person slot.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // Context = who ordered and where the order stands; detail = what it came to.
    string IEventFeedItem.StudioName => $"{ClientName} · {StatusLabel}";
    string? IEventFeedItem.Location => AdminMoneyDisplay.Format(Order.TotalKopecks);

    // #8757 — the ListRow board: the client is the name, what was ordered and where the order stands are the detail, the total is the figure. No pill: the board's «Видати» needs an
    // issue-the-order move the domain does not have yet (#7514), so the row asks for nothing.
    ListRowFacts? IEventFeedItem.ListRow => new(ClientName, ListRowFacts.JoinDetail(Summary, StatusLabel), AdminMoneyDisplay.Format(Order.TotalKopecks));

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
