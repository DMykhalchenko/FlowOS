using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public interface IContentPageRepository
{
    Task<ContentPage?> FindAsync(TenantId tenantId, ContentPageId pageId, CancellationToken cancellationToken);
    Task<ContentPage?> FindBySlugAsync(TenantId tenantId, Slug slug, CancellationToken cancellationToken);
    Task<bool> SlugExistsAsync(TenantId tenantId, Slug slug, CancellationToken cancellationToken);

    Task<(IReadOnlyList<ContentPage> Items, int TotalCount)> GetPagedAsync(
        TenantId tenantId, ContentPageStatus? statusFilter, PageRequest page, CancellationToken cancellationToken);

    Task AddAsync(ContentPage page, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
