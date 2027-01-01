// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Events;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Shop.Domain.Aggregates;

public sealed class Order : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<OrderLineItem> _lineItems = [];

    public OrderId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ShopClientId ClientId { get; private set; }
    public OrderStatus Status { get; private set; }
    public long TotalKopecks { get; private set; }
    public DateTimeOffset PlacedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public DateTimeOffset? IssuedAt { get; private set; }

    /// <summary>How long a placed order waits for its money before it lapses (DEC-445).</summary>
    public static readonly TimeSpan PaymentWindow = TimeSpan.FromDays(3);
    public IReadOnlyList<OrderLineItem> LineItems => _lineItems.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private Order() { }

    public static Order Place(TenantId tenantId, ShopClientId clientId, IEnumerable<OrderLineItem> items, DateTimeOffset now, OrderId? id = null)
    {
        var lineItems = items.ToList();
        if (lineItems.Count == 0) throw new InvalidOperationException("shop.order_empty");

        var order = new Order
        {
            Id = id ?? OrderId.New(),
            TenantId = tenantId,
            ClientId = clientId,
            Status = OrderStatus.Pending,
            PlacedAt = now
        };
        order._lineItems.AddRange(lineItems);
        order.TotalKopecks = lineItems.Sum(l => l.LineTotalKopecks);
        order._events.Add(new OrderPlaced(tenantId, order.Id, clientId, order.TotalKopecks, now));
        return order;
    }

    // #9392 — the money for a waiting order landed. Anything but a Pending order is left as it is: the settlement is delivered at least once,
    // and money for a cancelled order is the refund handlers' business, never a revival.
    public void Confirm(DateTimeOffset now)
    {
        if (Status != OrderStatus.Pending) return;
        Status = OrderStatus.Confirmed;
        _events.Add(new OrderConfirmed(TenantId, Id, now));
    }

    // «Видати» — the goods are handed to the buyer, once. A second call is refused, not ignored: a hand-over repeated
    // by a double tap must not look like a second hand-over (D30-S2, D30-K6). Only a confirmed order can be issued.
    public void Issue(DateTimeOffset now)
    {
        if (Status == OrderStatus.Issued) throw new InvalidOperationException("shop.order_already_issued");
        if (Status != OrderStatus.Confirmed) throw new InvalidOperationException("shop.order_not_issuable");
        Status = OrderStatus.Issued;
        IssuedAt = now;
        _events.Add(new OrderIssued(TenantId, Id, now));
    }

    // #7486 / DEC-277 item 5 — the host merged two clients: the order follows its buyer onto the survivor. Idempotent (a redelivery finds the
    // client already moved). Only the buyer changes — status, lines, total and timestamps are untouched, whatever the order's state.
    public void MoveToClient(ShopClientId newClientId, DateTimeOffset now)
    {
        if (ClientId == newClientId)
            return;

        var previous = ClientId;
        ClientId = newClientId;
        _events.Add(new OrderMovedOnClientMerge(TenantId, Id, previous, newClientId, now));
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status == OrderStatus.Cancelled) return;
        if (Status is not (OrderStatus.Pending or OrderStatus.Confirmed)) throw new InvalidOperationException("shop.order_not_cancellable");
        Status = OrderStatus.Cancelled;
        CancelledAt = now;
        _events.Add(new OrderCancelled(TenantId, Id, now));
    }
}
