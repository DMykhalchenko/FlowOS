using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Web.ContentHub;

public interface IContentAdminClient
{
    Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
    Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken);
    Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken);
    Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken);
    Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken);
    Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken);
    Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
    Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
    Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
}

public sealed class ContentAdminClient : IContentAdminClient
{
    private readonly GetTenantContentPagesQueryHandler _getPages;
    private readonly GetContentPageQueryHandler _getPage;
    private readonly CreateContentPageHandler _create;
    private readonly UpdateContentPageHandler _update;
    private readonly ChangeContentPageSlugHandler _changeSlug;
    private readonly PublishContentPageHandler _publish;
    private readonly UnpublishContentPageHandler _unpublish;
    private readonly ArchiveContentPageHandler _archive;

    public ContentAdminClient(
        GetTenantContentPagesQueryHandler getPages,
        GetContentPageQueryHandler getPage,
        CreateContentPageHandler create,
        UpdateContentPageHandler update,
        ChangeContentPageSlugHandler changeSlug,
        PublishContentPageHandler publish,
        UnpublishContentPageHandler unpublish,
        ArchiveContentPageHandler archive)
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
        TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken)
        => _getPages.HandleAsync(
            new GetTenantContentPagesQuery(tenantId, status, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)),
            cancellationToken);

    public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        => _getPage.HandleAsync(new GetContentPageQuery(tenantId, new ContentPageId(id)), cancellationToken);

    // Convenience overload: wraps the body string as a single RichText block.
    public Task<ContentPageDto> CreatePageAsync(
        TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken)
        => _create.HandleAsync(
            new CreateContentPageCommand(tenantId, slug, title,
                string.IsNullOrWhiteSpace(body)
                    ? []
                    : [new ContentBlockRequest("RichText", 1, null, null, body, null, null, null, null, null, null, null, null)]),
            cancellationToken);

    public Task<ContentPageDto> CreatePageWithBlocksAsync(
        TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateContentPageCommand(tenantId, slug, title, blocks), cancellationToken);

    // Convenience overload: replaces all blocks with a single RichText block.
    public Task<ContentPageDto> UpdatePageAsync(
        TenantId tenantId, Guid id, string title, string body,
        string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
        => _update.HandleAsync(
            new UpdateContentPageCommand(tenantId, new ContentPageId(id), title,
                string.IsNullOrWhiteSpace(body)
                    ? []
                    : [new ContentBlockRequest("RichText", 1, null, null, body, null, null, null, null, null, null, null, null)],
                metaTitle, metaDescription, ogImageUrl),
            cancellationToken);

    public Task<ContentPageDto> UpdatePageWithBlocksAsync(
        TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks,
        string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
        => _update.HandleAsync(
            new UpdateContentPageCommand(tenantId, new ContentPageId(id), title, blocks, metaTitle, metaDescription, ogImageUrl),
            cancellationToken);

    public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken)
        => _changeSlug.HandleAsync(
            new ChangeContentPageSlugCommand(tenantId, new ContentPageId(id), slug),
            cancellationToken);

    public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        => _publish.HandleAsync(new PublishContentPageCommand(tenantId, new ContentPageId(id)), cancellationToken);

    public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        => _unpublish.HandleAsync(new UnpublishContentPageCommand(tenantId, new ContentPageId(id)), cancellationToken);

    public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        => _archive.HandleAsync(new ArchiveContentPageCommand(tenantId, new ContentPageId(id)), cancellationToken);
}
