// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Shop;

// Adapts an order to IEventFeedItem for FlowCard rendering in the «Замовлення» cell (#2520).
//
// An order IS an event (it was placed at an instant), so it keeps its clock. A placed order waits for its money (#9392, DEC-445): IsPending rows
// stand in «Чекають оплати».
public sealed record OrderFeedItem(TenantOrderView Order, string Summary, string StatusLabel, string ClientName, string? FaceRef = null) : IEventFeedItem
{
    public bool IsPending => Order.Status == nameof(Modules.Shop.Domain.Aggregates.OrderStatus.Pending);

    // An order not yet closed — the shop's own panel opens it (ShopOrderFlow), a waiting one too: the desk takes the money there.
    public bool IsOpen => Order.Status is nameof(Modules.Shop.Domain.Aggregates.OrderStatus.Confirmed) or nameof(Modules.Shop.Domain.Aggregates.OrderStatus.Pending);

    public bool IsIssued => Order.Status == nameof(Modules.Shop.Domain.Aggregates.OrderStatus.Issued);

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

    // Board FeedOrders (#13661): the client is the name, «what was ordered · total» is the detail, the state stands at the end. No pill: the row asks for nothing, «Видати» is on the order's panel.
    ListRowFacts? IEventFeedItem.ListRow => new(
        ClientName,
        ListRowFacts.JoinDetail(Summary, AdminMoneyDisplay.Format(Order.TotalKopecks)),
        null,
        Word: StatusLabel,
        Status: IsIssued ? RowWordTone.Take : IsOpen ? RowWordTone.Ink : RowWordTone.Muted);

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
