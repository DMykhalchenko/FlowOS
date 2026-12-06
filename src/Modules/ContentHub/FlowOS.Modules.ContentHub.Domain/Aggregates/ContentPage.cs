// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

public sealed class ContentPage : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<ContentBlock> _blocks = [];

    public ContentPageId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Slug Slug { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public IReadOnlyList<ContentBlock> Blocks => _blocks.AsReadOnly();
    public SeoMetadata Seo { get; private set; }
    public ContentPageStatus Status { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public EffectiveSeo EffectiveSeo => Seo.Effective(Title, _blocks.FirstRichTextMarkdown(), _blocks.FirstImageMediaRef());

    /// <summary>D52-X36 — the line under the page's title in a space's «Сторінки» list: the first paragraph of the first rich-text block, without markup, about a hundred characters; null when the page has no text. It reads <see cref="Blocks"/>, so it is only as good as what was loaded with the page.</summary>
    public string? ListExcerpt => MarkdownExcerpt.FirstParagraphOf(_blocks.FirstRichTextMarkdown(), ListExcerptMaxLength);

    public const int ListExcerptMaxLength = 100;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    private ContentPage() { }

    private ContentPage(ContentPageId id, TenantId tenantId, Slug slug, string title, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Slug = slug;
        Title = title;
        Seo = SeoMetadata.Empty;
        Status = ContentPageStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static ContentPage Create(
        TenantId tenantId, Slug slug, string title,
        IReadOnlyList<ContentBlock> blocks, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var page = new ContentPage(ContentPageId.New(), tenantId, slug, title.Trim(), now);
        page._blocks.AddRange(blocks);
        page._events.Add(new ContentPageCreated(tenantId, page.Id, slug, page.Title, now));
        return page;
    }

    public void UpdateContent(
        string title, IReadOnlyList<ContentBlock> blocks, SeoMetadata seo, DateTimeOffset now)
    {
        EnsureEditable();
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        Title = title.Trim();
        _blocks.Clear();
        _blocks.AddRange(blocks);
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
        if (_blocks.Count == 0)
            throw new InvalidOperationException("content.blocks_required");
        if (!_blocks.EndsWithClosingAction())
            throw new InvalidOperationException("content.closing_action_required");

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
