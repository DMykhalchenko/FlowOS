// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

public sealed class PlatformContentPage : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<ContentBlock> _blocks = [];

    public ContentPageId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PlatformActorId AuthorActorId { get; private set; }
    public Slug Slug { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public IReadOnlyList<ContentBlock> Blocks => _blocks.AsReadOnly();
    public SeoMetadata Seo { get; private set; }
    public ContentPageStatus Status { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public EffectiveSeo EffectiveSeo => Seo.Effective(Title, _blocks.FirstRichTextMarkdown(), _blocks.FirstImageMediaRef());

    /// <summary>D52-X36 — the line under the page's title in a space's «Сторінки» list (the twin of <see cref="ContentPage.ListExcerpt"/>).</summary>
    public string? ListExcerpt => MarkdownExcerpt.FirstParagraphOf(_blocks.FirstRichTextMarkdown(), ContentPage.ListExcerptMaxLength);

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    private PlatformContentPage() { }

    private PlatformContentPage(ContentPageId id, PlatformActorId actorId, Slug slug, string title, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        AuthorActorId = actorId;
        Slug = slug;
        Title = title;
        Seo = SeoMetadata.Empty;
        Status = ContentPageStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static PlatformContentPage Create(PlatformActorId actorId, Slug slug, string title, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var page = new PlatformContentPage(ContentPageId.New(), actorId, slug, title.Trim(), now);
        page._events.Add(new PlatformContentPageCreated(actorId, page.Id, slug, page.Title, now));
        return page;
    }

    public void UpdateContent(string title, IReadOnlyList<ContentBlock> blocks, SeoMetadata? seo, DateTimeOffset now)
    {
        EnsureEditable();
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        Title = title.Trim();
        _blocks.Clear();
        _blocks.AddRange(blocks);
        Seo = seo ?? SeoMetadata.Empty;
        UpdatedAt = now;
        _events.Add(new PlatformContentPageContentUpdated(ActorId, Id, Title, now));
    }

    public void ChangeSlug(Slug newSlug, DateTimeOffset now)
    {
        if (newSlug == Slug) return;

        var oldSlug = Slug;
        Slug = newSlug;
        UpdatedAt = now;
        _events.Add(new PlatformContentPageSlugChanged(ActorId, Id, oldSlug, newSlug, now));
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
        _events.Add(new PlatformContentPagePublished(ActorId, Id, now));
    }

    public void Unpublish(DateTimeOffset now)
    {
        if (Status != ContentPageStatus.Published)
            throw new InvalidOperationException("content.invalid_status_transition");

        Status = ContentPageStatus.Draft;
        UpdatedAt = now;
        _events.Add(new PlatformContentPageUnpublished(ActorId, Id, now));
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status == ContentPageStatus.Archived)
            throw new InvalidOperationException("content.invalid_status_transition");

        Status = ContentPageStatus.Archived;
        UpdatedAt = now;
        _events.Add(new PlatformContentPageArchived(ActorId, Id, now));
    }

    private void EnsureEditable()
    {
        if (Status == ContentPageStatus.Archived)
            throw new InvalidOperationException("content.invalid_status_transition");
    }
}
