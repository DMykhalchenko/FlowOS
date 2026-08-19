// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Domain.Aggregates;

public sealed class OrderLineItem
{
    public ProductId ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public long UnitPriceKopecks { get; private set; }
    public long LineTotalKopecks => UnitPriceKopecks * Quantity;

    private OrderLineItem() { }

    public OrderLineItem(ProductId productId, string productName, int quantity, long unitPriceKopecks)
    {
        ProductId = productId; ProductName = productName;
        Quantity = quantity; UnitPriceKopecks = unitPriceKopecks;
    }
}
