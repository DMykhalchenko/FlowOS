using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

/// <summary>
/// A tenant-owned public content page (e.g. an about, pricing, or policy page).
/// Drafts are editable; publishing exposes the page to the public read model.
/// </summary>
public sealed class ContentPage : ITenantOwned
{
    private readonly List<object> _events = [];

    public ContentPageId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Slug Slug { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public ContentBody Body { get; private set; }
    public SeoMetadata Seo { get; private set; }
    public ContentPageStatus Status { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    // Required by EF Core for materialization.
    private ContentPage() { }

    private ContentPage(
        ContentPageId id, TenantId tenantId, Slug slug, string title, ContentBody body, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Slug = slug;
        Title = title;
        Body = body;
        Seo = SeoMetadata.Empty;
        Status = ContentPageStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static ContentPage Create(TenantId tenantId, Slug slug, string title, ContentBody body, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var page = new ContentPage(ContentPageId.New(), tenantId, slug, title.Trim(), body, now);
        page._events.Add(new ContentPageCreated(tenantId, page.Id, slug, page.Title, now));
        return page;
    }

    public void UpdateContent(string title, ContentBody body, SeoMetadata seo, DateTimeOffset now)
    {
        EnsureEditable();
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        Title = title.Trim();
        Body = body;
        Seo = seo;
        UpdatedAt = now;
        _events.Add(new ContentPageContentUpdated(TenantId, Id, Title, now));
    }

    public void ChangeSlug(Slug newSlug, DateTimeOffset now)
    {
        if (newSlug == Slug) return;

        var oldSlug = Slug;
        Slug = newSlug;
        UpdatedAt = now;
        _events.Add(new ContentPageSlugChanged(TenantId, Id, oldSlug, newSlug, now));
    }

    public void Publish(DateTimeOffset now)
    {
        if (Status == ContentPageStatus.Published)
            throw new InvalidOperationException("content.invalid_status_transition");

        if (string.IsNullOrWhiteSpace(Title))
            throw new InvalidOperationException("content.title_required");
        if (Body.IsEmpty)
            throw new InvalidOperationException("content.body_required");

        Status = ContentPageStatus.Published;
        PublishedAt = now;
        UpdatedAt = now;
        _events.Add(new ContentPagePublished(TenantId, Id, Slug, now));
    }

    public void Unpublish(DateTimeOffset now)
    {
        if (Status != ContentPageStatus.Published)
            throw new InvalidOperationException("content.invalid_status_transition");

        Status = ContentPageStatus.Draft;
        UpdatedAt = now;
        _events.Add(new ContentPageUnpublished(TenantId, Id, now));
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status == ContentPageStatus.Archived)
            throw new InvalidOperationException("content.invalid_status_transition");

        Status = ContentPageStatus.Archived;
        UpdatedAt = now;
        _events.Add(new ContentPageArchived(TenantId, Id, now));
    }

    private void EnsureEditable()
    {
        if (Status == ContentPageStatus.Archived)
            throw new InvalidOperationException("content.invalid_status_transition");
    }
}
