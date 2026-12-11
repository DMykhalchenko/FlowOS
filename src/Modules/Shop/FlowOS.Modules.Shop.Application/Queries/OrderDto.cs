// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Shop.Domain.Aggregates;

namespace FlowOS.Modules.Shop.Application.Queries;

public sealed record OrderLineItemDto(Guid ProductId, string ProductName, int Quantity, long UnitPriceKopecks, long LineTotalKopecks);

// IssuedAt / CancelledAt (#10828 layer 4): when the order was handed over or cancelled — the record of a closed order (boards ShopOrderIssued, ShopOrderCancelled) says when.
public sealed record OrderDto(
    Guid Id, Guid ClientId, string Status, long TotalKopecks, DateTimeOffset PlacedAt, IReadOnlyList<OrderLineItemDto> LineItems,
    DateTimeOffset? IssuedAt = null, DateTimeOffset? CancelledAt = null)
{
    public static OrderDto From(Order o) => new(
        o.Id.Value, o.ClientId.Value, o.Status.ToString(), o.TotalKopecks, o.PlacedAt,
        o.LineItems.Select(l => new OrderLineItemDto(l.ProductId.Value, l.ProductName, l.Quantity, l.UnitPriceKopecks, l.LineTotalKopecks)).ToList(),
        o.IssuedAt, o.CancelledAt);
}
