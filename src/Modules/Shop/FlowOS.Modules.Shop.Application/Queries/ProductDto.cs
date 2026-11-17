// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Shop.Domain.Aggregates;

namespace FlowOS.Modules.Shop.Application.Queries;

public sealed record ProductDto(Guid Id, string Name, string Category, long PriceKopecks, int StockCount, bool IsAvailable, string? ImageRef, int? LowStockThreshold = null, bool IsLowStock = false)
{
    public static ProductDto From(Product p) =>
        new(p.Id.Value, p.Name, p.Category, p.PriceKopecks, p.StockCount, p.IsAvailable, p.Image?.Key, p.LowStockThreshold, p.IsLowStock);
}
