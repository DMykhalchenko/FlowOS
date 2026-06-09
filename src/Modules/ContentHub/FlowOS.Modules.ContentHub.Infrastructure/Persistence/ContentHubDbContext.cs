using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class ContentHubDbContext : DbContext
{
    public ContentHubDbContext(DbContextOptions<ContentHubDbContext> options) : base(options) { }

    public DbSet<ContentPage> ContentPages => Set<ContentPage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ContentPage>(b =>
        {
            b.ToTable("content_pages", "content_hub");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new ContentPageId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.Slug)
             .HasConversion(slug => slug.Value, raw => Slug.Create(raw))
             .HasColumnName("slug")
             .HasMaxLength(Slug.MaxLength);
            b.Property(p => p.Title).HasColumnName("title").HasMaxLength(300);
            b.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(p => p.PublishedAt).HasColumnName("published_at");
            b.Property(p => p.CreatedAt).HasColumnName("created_at");
            b.Property(p => p.UpdatedAt).HasColumnName("updated_at");

            b.ComplexProperty(p => p.Body, body =>
            {
                body.Property(x => x.Value).HasColumnName("body").HasMaxLength(ContentBody.MaxLength);
                body.Property(x => x.Format).HasColumnName("body_format").HasConversion<string>().HasMaxLength(32);
                body.Ignore(x => x.IsEmpty);
            });

            b.ComplexProperty(p => p.Seo, seo =>
            {
                seo.Property(x => x.MetaTitle).HasColumnName("seo_meta_title").HasMaxLength(300);
                seo.Property(x => x.MetaDescription).HasColumnName("seo_meta_description").HasMaxLength(500);
                seo.Property(x => x.OgImageUrl).HasColumnName("seo_og_image_url").HasMaxLength(1000);
            });

            b.Ignore(p => p.DomainEvents);

            b.HasIndex(nameof(ContentPage.TenantId), nameof(ContentPage.Slug))
             .IsUnique()
             .HasDatabaseName("uq_content_pages_tenant_slug");
            b.HasIndex(nameof(ContentPage.TenantId), nameof(ContentPage.Status))
             .HasDatabaseName("ix_content_pages_tenant_status");
        });
    }
}
