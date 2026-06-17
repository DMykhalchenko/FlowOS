using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Web.ContentHub;

public interface IPlatformContentAdminClient
{
    Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct);
    Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
    Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct);
    Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct);
    Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct);
    Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
    Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
    Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct);
}

public sealed class PlatformContentAdminClient : IPlatformContentAdminClient
{
    private readonly GetPlatformContentPagesQueryHandler _getPages;
    private readonly GetPlatformContentPageQueryHandler _getPage;
    private readonly CreatePlatformContentPageHandler _create;
    private readonly UpdatePlatformContentPageHandler _update;
    private readonly ChangePlatformContentPageSlugHandler _changeSlug;
    private readonly PublishPlatformContentPageHandler _publish;
    private readonly UnpublishPlatformContentPageHandler _unpublish;
    private readonly ArchivePlatformContentPageHandler _archive;

    public PlatformContentAdminClient(
        GetPlatformContentPagesQueryHandler getPages,
        GetPlatformContentPageQueryHandler getPage,
        CreatePlatformContentPageHandler create,
        UpdatePlatformContentPageHandler update,
        ChangePlatformContentPageSlugHandler changeSlug,
        PublishPlatformContentPageHandler publish,
        UnpublishPlatformContentPageHandler unpublish,
        ArchivePlatformContentPageHandler archive)
    {
        _getPages = getPages;
        _getPage = getPage;
        _create = create;
        _update = update;
        _changeSlug = changeSlug;
        _publish = publish;
        _unpublish = unpublish;
        _archive = archive;
    }

    public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
        PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
        => _getPages.HandleAsync(
            new GetPlatformContentPagesQuery(actorId, status, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)),
            ct);

    public Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
        => _getPage.HandleAsync(new GetPlatformContentPageQuery(actorId, new ContentPageId(id)), ct);

    public Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
        => _create.HandleAsync(new CreatePlatformContentPageCommand(actorId, slug, title), ct);

    public Task<ContentPageDto> UpdatePageAsync(
        PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks,
        string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
        => _update.HandleAsync(
            new UpdatePlatformContentPageCommand(actorId, new ContentPageId(id), title, blocks, metaTitle, metaDescription, ogImageUrl),
            ct);

    public Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
        => _changeSlug.HandleAsync(new ChangePlatformContentPageSlugCommand(actorId, new ContentPageId(id), slug), ct);

    public Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
        => _publish.HandleAsync(new PublishPlatformContentPageCommand(actorId, new ContentPageId(id)), ct);

    public Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
        => _unpublish.HandleAsync(new UnpublishPlatformContentPageCommand(actorId, new ContentPageId(id)), ct);

    public Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
        => _archive.HandleAsync(new ArchivePlatformContentPageCommand(actorId, new ContentPageId(id)), ct);
}
