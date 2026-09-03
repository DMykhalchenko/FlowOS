// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IContentAdminClient
{
    Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken);

    // The «Сторінки» cell's read (#2510): every page of the tenant, newest-updated first, UNPAGED —
    // a page is a document, not an event, so the cell has no date window; the tenant's (small) page set
    // is what bounds it. See docs/ui/pages/admin/content/spec.md.
    Task<IReadOnlyList<ContentPageListItemDto>> GetAllPagesAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
    Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken);
    Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken);
    Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken);
    Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken);

    /// Uploads an OG/share image and returns its `/media/{ref}` URL — tenant-**public**-scoped (#4846),
    /// because the OG image is read by anonymous social crawlers on the page's public route, unlike the
    /// tenant-claim-gated media a `ForTenant` upload would produce.
    Task<string> UploadOgImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken);

    Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken);
    Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
    Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
    Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken);
}

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one circuit-scoped
// DbContext — the hazard behind #2453. See ADR-0014, #2454. Migrated as part of the «Сторінки» fold
// (#2510): folding this surface puts its read on the same Blazor circuit as the rest of the feed drum,
// which is precisely the shape that crashes.
public sealed class ContentAdminClient : IContentAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ContentAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
        TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTenantContentPagesQueryHandler>()
            .HandleAsync(
                new GetTenantContentPagesQuery(tenantId, status, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ContentPageListItemDto>> GetAllPagesAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetAllTenantContentPagesQueryHandler>()
            .HandleAsync(new GetAllTenantContentPagesQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetContentPageQueryHandler>()
            .HandleAsync(new GetContentPageQuery(tenantId, new ContentPageId(id)), cancellationToken)
            .ConfigureAwait(false);
    }

    // Convenience overload: wraps the body string as a single RichText block.
    public Task<ContentPageDto> CreatePageAsync(
        TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken)
        => CreatePageWithBlocksAsync(tenantId, slug, title, AsSingleRichTextBlock(body), cancellationToken);

    public async Task<ContentPageDto> CreatePageWithBlocksAsync(
        TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CreateContentPageHandler>()
            .HandleAsync(new CreateContentPageCommand(tenantId, slug, title, blocks), cancellationToken)
            .ConfigureAwait(false);
    }

    // Convenience overload: replaces all blocks with a single RichText block.
    public Task<ContentPageDto> UpdatePageAsync(
        TenantId tenantId, Guid id, string title, string body,
        string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
        => UpdatePageWithBlocksAsync(tenantId, id, title, AsSingleRichTextBlock(body), metaTitle, metaDescription, ogImageUrl, cancellationToken);

    public async Task<ContentPageDto> UpdatePageWithBlocksAsync(
        TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks,
        string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UpdateContentPageHandler>()
            .HandleAsync(
                new UpdateContentPageCommand(tenantId, new ContentPageId(id), title, blocks, metaTitle, metaDescription, ogImageUrl),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string> UploadOgImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        var mediaRef = await uploads
            .UploadAsync(new MediaContent(buffer.ToArray(), contentType), MediaScope.ForPublicTenant(tenantId), cancellationToken)
            .ConfigureAwait(false);

        return $"/media/{mediaRef.Key}";
    }

    public async Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ChangeContentPageSlugHandler>()
            .HandleAsync(new ChangeContentPageSlugCommand(tenantId, new ContentPageId(id), slug), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PublishContentPageHandler>()
            .HandleAsync(new PublishContentPageCommand(tenantId, new ContentPageId(id)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UnpublishContentPageHandler>()
            .HandleAsync(new UnpublishContentPageCommand(tenantId, new ContentPageId(id)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ArchiveContentPageHandler>()
            .HandleAsync(new ArchiveContentPageCommand(tenantId, new ContentPageId(id)), cancellationToken)
            .ConfigureAwait(false);
    }

    private static IReadOnlyList<ContentBlockRequest> AsSingleRichTextBlock(string body) =>
        string.IsNullOrWhiteSpace(body)
            ? []
            : [new ContentBlockRequest("RichText", 1, null, null, body, null, null, null, null, null, null, null, null, null)];
}
