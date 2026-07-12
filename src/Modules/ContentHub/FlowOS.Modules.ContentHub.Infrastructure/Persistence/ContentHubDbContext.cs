using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class ContentHubDbContext : DbContext
{
    public ContentHubDbContext(DbContextOptions<ContentHubDbContext> options) : base(options) { }

    public DbSet<ContentPage> ContentPages => Set<ContentPage>();
    public DbSet<ContentBlock> ContentBlocks => Set<ContentBlock>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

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

            b.ComplexProperty(p => p.Seo, seo =>
            {
                seo.Property(x => x.MetaTitle).HasColumnName("seo_meta_title").HasMaxLength(300);
                seo.Property(x => x.MetaDescription).HasColumnName("seo_meta_description").HasMaxLength(500);
                seo.Property(x => x.OgImageUrl).HasColumnName("seo_og_image_url").HasMaxLength(1000);
            });

            b.HasMany(p => p.Blocks)
             .WithOne()
             .HasForeignKey("ContentPageId")
             .OnDelete(DeleteBehavior.Cascade);

            b.Navigation(p => p.Blocks)
             .UsePropertyAccessMode(PropertyAccessMode.Field)
             .HasField("_blocks");

            b.Ignore(p => p.DomainEvents);

            b.HasIndex(nameof(ContentPage.TenantId), nameof(ContentPage.Slug))
             .IsUnique()
             .HasDatabaseName("uq_content_pages_tenant_slug");
            b.HasIndex(nameof(ContentPage.TenantId), nameof(ContentPage.Status))
             .HasDatabaseName("ix_content_pages_tenant_status");
        });

        builder.Entity<ContentBlock>(b =>
        {
            b.ToTable("content_blocks", "content_hub");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new BlockId(raw))
             .HasColumnName("id");
            b.Property<ContentPageId>("ContentPageId")
             .HasConversion(id => id.Value, raw => new ContentPageId(raw))
             .HasColumnName("content_page_id");
            b.Property(x => x.Order).HasColumnName("order");
            b.Property(x => x.BlockType)
             .HasConversion<string>()
             .HasColumnName("block_type")
             .HasMaxLength(32);

            b.Property(x => x.Heading)
             .HasColumnName("heading")
             .HasMaxLength(10_000)
             .HasConversion(
                 v => v == null ? null : $"{v.Value.Level}|{v.Value.Text}",
                 s => s == null ? (HeadingPayload?)null : ParseHeading(s));

            b.Property(x => x.RichText)
             .HasColumnName("rich_text")
             .HasMaxLength(RichTextPayload.MaxLength)
             .HasConversion(
                 v => v == null ? null : v.Value.Markdown,
                 s => s == null ? (RichTextPayload?)null : new RichTextPayload(s));

            b.Property(x => x.Cta)
             .HasColumnName("cta")
             .HasMaxLength(CtaPayload.LabelMaxLength + CtaPayload.UrlMaxLength + 1)
             .HasConversion(
                 v => v == null ? null : $"{v.Value.Label}\n{v.Value.Url}",
                 s => s == null ? (CtaPayload?)null : ParseCta(s));

            b.Property(x => x.Embed)
             .HasColumnName("embed")
             .HasMaxLength(EmbedPayload.UrlMaxLength + 500)
             .HasConversion(
                 v => v == null ? null : (v.Value.Caption == null ? v.Value.Url : v.Value.Url + "\n" + v.Value.Caption),
                 s => s == null ? (EmbedPayload?)null : ParseEmbed(s));

            b.Property(x => x.Image)
             .HasColumnName("image")
             .HasColumnType("text")
             .HasConversion(
                 v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                 s => s == null ? (ImagePayload?)null : JsonSerializer.Deserialize<ImagePayload>(s, (JsonSerializerOptions?)null));

            b.Property(x => x.Gallery)
             .HasColumnName("gallery_items")
             .HasColumnType("text")
             .HasConversion(
                 v => v == null ? null : JsonSerializer.Serialize(v.Value.Items, (JsonSerializerOptions?)null),
                 s => s == null ? (GalleryPayload?)null : new GalleryPayload(
                     JsonSerializer.Deserialize<List<GalleryItem>>(s, (JsonSerializerOptions?)null) ?? new List<GalleryItem>()));

            b.HasIndex("ContentPageId").HasDatabaseName("ix_content_blocks_page_id");
        });
    }

    private static HeadingPayload ParseHeading(string s)
    {
        var idx = s.IndexOf('|');
        if (idx < 0) return new HeadingPayload(s, 2);
        var level = int.TryParse(s[..idx], out var l) ? l : 2;
        return new HeadingPayload(s[(idx + 1)..], level);
    }

    private static CtaPayload ParseCta(string s)
    {
        var idx = s.IndexOf('\n');
        if (idx < 0) return new CtaPayload(s, s);
        return new CtaPayload(s[..idx], s[(idx + 1)..]);
    }

    private static EmbedPayload ParseEmbed(string s)
    {
        var idx = s.IndexOf('\n');
        if (idx < 0) return new EmbedPayload(s, null);
        return new EmbedPayload(s[..idx], s[(idx + 1)..]);
    }
}
