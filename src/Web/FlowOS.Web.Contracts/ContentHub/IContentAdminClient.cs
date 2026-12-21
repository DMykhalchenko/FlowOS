// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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
