// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class ContentHubPlatformDbContext : DbContext
{
    public ContentHubPlatformDbContext(DbContextOptions<ContentHubPlatformDbContext> options) : base(options) { }

    public DbSet<PlatformContentPage> PlatformContentPages => Set<PlatformContentPage>();
    public DbSet<ContentBlock> PlatformContentBlocks => Set<ContentBlock>();
    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();
    public DbSet<LegalDocumentTranslation> LegalDocumentTranslations => Set<LegalDocumentTranslation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<PlatformContentPage>(b =>
        {
            b.ToTable("platform_content_pages", "content_hub");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new ContentPageId(raw))
             .HasColumnName("id");
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.AuthorActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("author_actor_id");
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
             .HasForeignKey("PlatformContentPageId")
             .OnDelete(DeleteBehavior.Cascade);

            b.Navigation(p => p.Blocks)
             .UsePropertyAccessMode(PropertyAccessMode.Field)
             .HasField("_blocks");

            b.Ignore(p => p.DomainEvents);

            b.HasIndex(nameof(PlatformContentPage.ActorId), nameof(PlatformContentPage.Slug))
             .IsUnique()
             .HasDatabaseName("uq_platform_content_pages_actor_slug");
            b.HasIndex(nameof(PlatformContentPage.ActorId), nameof(PlatformContentPage.Status))
             .HasDatabaseName("ix_platform_content_pages_actor_status");
        });

        builder.Entity<LegalDocument>(b =>
        {
            b.ToTable("legal_documents", "content_hub");
            b.HasKey(d => d.Id);
            b.Property(d => d.Id)
             .HasConversion(id => id.Value, raw => new LegalDocumentId(raw))
             .HasColumnName("id");
            b.Property(d => d.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(32);
            b.Property(d => d.Version)
             .HasConversion(v => v.Value, raw => DocumentVersion.Create(raw))
             .HasColumnName("version");
            b.Property(d => d.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(d => d.EffectiveFrom).HasColumnName("effective_from");
            b.Property(d => d.PublishedAt).HasColumnName("published_at");
            b.Property(d => d.CreatedAt).HasColumnName("created_at");
            b.Property(d => d.UpdatedAt).HasColumnName("updated_at");

            b.HasMany(d => d.Translations)
             .WithOne()
             .HasForeignKey("LegalDocumentId")
             .OnDelete(DeleteBehavior.Cascade);

            b.Navigation(d => d.Translations)
             .UsePropertyAccessMode(PropertyAccessMode.Field)
             .HasField("_translations");

            b.Ignore(d => d.DomainEvents);

            // Versions are monotonic per kind (INV-LEGAL-008). A cross-row rule the aggregate cannot
            // see, so the database is what actually enforces it.
            b.HasIndex(nameof(LegalDocument.Kind), nameof(LegalDocument.Version))
             .IsUnique()
             .HasDatabaseName("uq_legal_documents_kind_version");

            // At most one Published version per kind (INV-LEGAL-007) — a PARTIAL unique index, so
            // any number of Draft and Superseded rows coexist while two live policies cannot.
            b.HasIndex(nameof(LegalDocument.Kind))
             .IsUnique()
             .HasDatabaseName("uq_legal_documents_kind_published")
             .HasFilter("status = 'Published'");

            // At most one Announced version per kind (DEC-304 item 3): the next version waits behind the one in force,
            // and a second announcement would leave two dates and no rule about which one wins. Over (Kind, Status), not Kind alone: EF
            // keys an index by its properties, so a second index on Kind would silently rewrite the Published one above.
            b.HasIndex(nameof(LegalDocument.Kind), nameof(LegalDocument.Status))
             .IsUnique()
             .HasDatabaseName("uq_legal_documents_kind_announced")
             .HasFilter("status = 'Announced'");
        });

        builder.Entity<LegalDocumentTranslation>(b =>
        {
            b.ToTable("legal_document_translations", "content_hub");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new LegalTranslationId(raw))
             .HasColumnName("id");
            b.Property<LegalDocumentId>("LegalDocumentId")
             .HasConversion(id => id.Value, raw => new LegalDocumentId(raw))
             .HasColumnName("legal_document_id");
            b.Property(t => t.Locale)
             .HasConversion(l => l.Value, raw => LocaleCode.Create(raw))
             .HasColumnName("locale")
             .HasMaxLength(LocaleCode.MaxLength);
            b.Property(t => t.Title).HasColumnName("title").HasMaxLength(300);
            // `text`, not varchar: a full policy is prose, and LegalBody.MaxLength (200k) is a domain
            // guard rather than a column width.
            b.Property(t => t.Body)
             .HasConversion(v => v.Markdown, raw => new LegalBody(raw))
             .HasColumnName("body")
             .HasColumnType("text");

            // #7534 (D32-K-L2) — «Що змінилося»: nullable, so every translation written before it stays valid; a version that follows another must carry it to publish.
            b.Property(t => t.ChangeSummary)
             .HasColumnName("change_summary")
             .HasMaxLength(LegalDocumentTranslation.ChangeSummaryMaxLength);

            // One translation per locale per version (INV-LEGAL-006).
            b.HasIndex("LegalDocumentId", nameof(LegalDocumentTranslation.Locale))
             .IsUnique()
             .HasDatabaseName("uq_legal_document_translations_document_locale");
        });

        builder.Entity<ContentBlock>(b =>
        {
            b.ToTable("platform_content_blocks", "content_hub");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id)
             .HasConversion(id => id.Value, raw => new BlockId(raw))
             .HasColumnName("id");
            b.Property<ContentPageId>("PlatformContentPageId")
             .HasConversion(id => id.Value, raw => new ContentPageId(raw))
             .HasColumnName("platform_content_page_id");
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
             .HasMaxLength(CtaPayload.LabelMaxLength + CtaPayload.UrlMaxLength + 10)
             .HasConversion(
                 v => v == null ? null : SerializeCta(v.Value),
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
                 v => ContentBlockPayloadJson.SerializeImage(v),
                 s => ContentBlockPayloadJson.DeserializeImage(s));

            b.Property(x => x.Gallery)
             .HasColumnName("gallery_items")
             .HasColumnType("text")
             .HasConversion(
                 v => ContentBlockPayloadJson.SerializeGallery(v),
                 s => ContentBlockPayloadJson.DeserializeGallery(s));

            b.HasIndex("PlatformContentPageId").HasDatabaseName("ix_platform_content_blocks_page_id");
        });
    }

    private static HeadingPayload ParseHeading(string s)
    {
        var idx = s.IndexOf('|');
        if (idx < 0) return new HeadingPayload(s, 2);
        var level = int.TryParse(s[..idx], out var l) ? l : 2;
        return new HeadingPayload(s[(idx + 1)..], level);
    }

    // Same wire format as ContentHubDbContext — see its SerializeCta/ParseCta for the rationale.
    private static string SerializeCta(CtaPayload cta) => cta.HrefKind == CtaHrefKind.TenantFact
        ? $"{cta.Label}\nfact:{cta.Fact}"
        : $"{cta.Label}\nurl:{cta.LiteralUrl}";

    private static CtaPayload ParseCta(string s)
    {
        var idx = s.IndexOf('\n');
        if (idx < 0) return CtaPayload.ReconstituteLegacyLiteral(s, s);

        var label = s[..idx];
        var rest = s[(idx + 1)..];
        if (rest.StartsWith("fact:", StringComparison.Ordinal))
            return CtaPayload.AddressingFact(label, Enum.Parse<TenantFact>(rest["fact:".Length..]));
        if (rest.StartsWith("url:", StringComparison.Ordinal))
            return CtaPayload.ReconstituteLegacyLiteral(label, rest["url:".Length..]); // #14085 — an address no longer followed is still read, so the page opens and can be corrected

        // Legacy row written before #4593 introduced the prefix — reconstituted as-is; re-validated
        // (via CtaPayload.Literal) the next time this page is saved.
        return CtaPayload.ReconstituteLegacyLiteral(label, rest);
    }

    private static EmbedPayload ParseEmbed(string s)
    {
        var idx = s.IndexOf('\n');
        if (idx < 0) return EmbedPayload.Reconstitute(s, null);
        return EmbedPayload.Reconstitute(s[..idx], s[(idx + 1)..]);
    }
}
