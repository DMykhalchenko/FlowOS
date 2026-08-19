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
    public IReadOnlyList<OrderLineItem> LineItems => _lineItems.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private Order() { }

    public static Order Place(TenantId tenantId, ShopClientId clientId, IEnumerable<OrderLineItem> items, DateTimeOffset now)
    {
        var lineItems = items.ToList();
        if (lineItems.Count == 0) throw new InvalidOperationException("shop.order_empty");

        var order = new Order
        {
            Id = OrderId.New(),
            TenantId = tenantId,
            ClientId = clientId,
            Status = OrderStatus.Confirmed,
            PlacedAt = now
        };
        order._lineItems.AddRange(lineItems);
        order.TotalKopecks = lineItems.Sum(l => l.LineTotalKopecks);
        order._events.Add(new OrderPlaced(tenantId, order.Id, clientId, order.TotalKopecks, now));
        return order;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status == OrderStatus.Cancelled) return;
        if (Status != OrderStatus.Confirmed) throw new InvalidOperationException("shop.order_not_cancellable");
        Status = OrderStatus.Cancelled;
        CancelledAt = now;
        _events.Add(new OrderCancelled(TenantId, Id, now));
    }
}
