// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Shop.Infrastructure.Persistence;

public sealed class ShopDbContext : DbContext
{
    public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options) { }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Product>(b =>
        {
            b.ToTable("products", "shop");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id).HasConversion(id => id.Value, raw => new ProductId(raw)).HasColumnName("id");
            b.Property(p => p.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(p => p.Name).HasColumnName("name").HasMaxLength(256);
            b.Property(p => p.Category).HasColumnName("category").HasMaxLength(128);
            b.Property(p => p.PriceKopecks).HasColumnName("price_kopecks");
            b.Property(p => p.StockCount).HasColumnName("stock_count");
            b.Property(p => p.IsAvailable).HasColumnName("is_available");
            b.Property(p => p.LowStockThreshold).HasColumnName("low_stock_threshold");
            // #12073 / ADR-0029 — two orders for the last unit, or a sale beside an edit: the loser is refused instead of both decrementing.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(p => p.IsLowStock);
            b.Property(p => p.Image)
                .HasConversion(
                    image => image.HasValue ? image.Value.Key : null,
                    raw => string.IsNullOrEmpty(raw) ? null : MediaRef.From(raw))
                .HasColumnName("image_ref")
                .HasMaxLength(128);
            b.Ignore(p => p.DomainEvents);
            b.HasIndex(nameof(Product.TenantId)).HasDatabaseName("ix_products_tenant_id");
        });

        builder.Entity<Order>(b =>
        {
            b.ToTable("orders", "shop");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id).HasConversion(id => id.Value, raw => new OrderId(raw)).HasColumnName("id");
            b.Property(o => o.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(o => o.ClientId).HasConversion(id => id.Value, raw => new ShopClientId(raw)).HasColumnName("client_id");
            b.Property(o => o.Status).HasColumnName("status");
            b.Property(o => o.TotalKopecks).HasColumnName("total_kopecks");
            b.Property(o => o.PlacedAt).HasColumnName("placed_at");
            b.Property(o => o.CancelledAt).HasColumnName("cancelled_at");
            b.Property(o => o.IssuedAt).HasColumnName("issued_at");
            // #12073 / ADR-0029 — issuing and cancelling one order at the same moment: the second writer is refused, so it is never both.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(o => o.DomainEvents);
            b.HasIndex(nameof(Order.TenantId)).HasDatabaseName("ix_orders_tenant_id");

            b.OwnsMany(o => o.LineItems, li =>
            {
                li.ToTable("order_line_items", "shop");
                li.WithOwner().HasForeignKey("order_id");
                li.Property(l => l.ProductId).HasConversion(id => id.Value, raw => new ProductId(raw)).HasColumnName("product_id");
                li.Property(l => l.ProductName).HasColumnName("product_name").HasMaxLength(256);
                li.Property(l => l.Quantity).HasColumnName("quantity");
                li.Property(l => l.UnitPriceKopecks).HasColumnName("unit_price_kopecks");
                li.Ignore(l => l.LineTotalKopecks);
            });
        });
    }
}
