// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Events;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Shop.Domain.Aggregates;

public sealed class Product : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public ProductId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public long PriceKopecks { get; private set; }
    public int StockCount { get; private set; }
    public bool IsAvailable { get; private set; }

    /// <summary>The stock level at or below which the product reads as «running low»; null — the studio set none.</summary>
    public int? LowStockThreshold { get; private set; }

    // Low is not out: a product with nothing left is «закінчився», a different state the operator acts on differently.
    public bool IsLowStock => LowStockThreshold is { } threshold && StockCount > 0 && StockCount <= threshold;

    /// <summary>
    /// Optional product image, held inline as an opaque <see cref="MediaRef"/> (ADR-0011). The
    /// asset's scope is inherited from this tenant-owned aggregate — the upload tags the owning
    /// tenant into the key, so serving enforces tenant isolation without a cross-context FK.
    /// </summary>
    public MediaRef? Image { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    private Product() { }

    private Product(ProductId id, TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable)
    {
        Id = id; TenantId = tenantId; Name = name; Category = category;
        PriceKopecks = priceKopecks; StockCount = stock; IsAvailable = isAvailable;
    }

    public static Product Create(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);

        if (priceKopecks <= 0) throw new InvalidOperationException("shop.product_price_invalid");
        if (stock < 0) throw new InvalidOperationException("shop.product_stock_invalid");

        var p = new Product(ProductId.New(), tenantId, name, category, priceKopecks, stock, isAvailable);
        p._events.Add(new ProductCreated(tenantId, p.Id, name, category, priceKopecks, DateTimeOffset.UtcNow));
        return p;
    }

    // Edit an existing product's editable fields (#1414). Re-runs the same invariants Create enforces —
    // name/category required, a positive price, a non-negative stock — so editing can never move a
    // product into a state the create path would have rejected. Availability is set directly (the
    // «Статус» toggle); Discontinue remains the dedicated retire path.
    public void UpdateDetails(string name, string category, long priceKopecks, int stock, bool isAvailable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);

        if (priceKopecks <= 0) throw new InvalidOperationException("shop.product_price_invalid");
        if (stock < 0) throw new InvalidOperationException("shop.product_stock_invalid");

        Name = name.Trim();
        Category = category.Trim();
        PriceKopecks = priceKopecks;
        StockCount = stock;
        IsAvailable = isAvailable;
    }

    public void SetLowStockThreshold(int? threshold)
    {
        if (threshold is < 0) throw new InvalidOperationException("shop.product_low_threshold_invalid");
        LowStockThreshold = threshold;
    }

    public void ReserveStock(int qty)
    {
        if (qty <= 0) throw new InvalidOperationException("shop.order_qty_invalid");
        if (!IsAvailable) throw new InvalidOperationException("shop.product_unavailable");
        if (StockCount < qty) throw new InvalidOperationException("shop.product_out_of_stock");
        StockCount -= qty;
    }

    public void ReleaseStock(int qty)
    {
        if (qty <= 0) throw new InvalidOperationException("shop.order_qty_invalid");
        StockCount += qty;
    }

    // #7602 (DEC-329 S6) — «Немає в наявності» / «Є в наявності»: the same flag the «Статус» toggle sets, reversible and idempotent, without rewriting the rest of the product.
    public void MarkUnavailable() => IsAvailable = false;

    public void MarkAvailable() => IsAvailable = true;

    public void Discontinue() => MarkUnavailable();

    public void SetImage(MediaRef image)
    {
        if (image.IsEmpty) throw new InvalidOperationException("shop.product_image_invalid");
        Image = image;
    }

    public void ClearImage()
    {
        Image = null;
    }
}
