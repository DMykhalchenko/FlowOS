using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Tests.TestKit;

/// <summary>In-memory <see cref="IContentPageRepository"/> for application-layer tests.</summary>
public sealed class FakeContentPageRepository : IContentPageRepository
{
    private readonly List<ContentPage> _pages = [];

    public IReadOnlyList<ContentPage> Pages => _pages;

    public void Seed(ContentPage page) => _pages.Add(page);

    public Task<ContentPage?> FindAsync(TenantId tenantId, ContentPageId pageId, CancellationToken cancellationToken)
        => Task.FromResult(_pages.FirstOrDefault(p => p.TenantId == tenantId && p.Id == pageId));

    public Task<ContentPage?> FindBySlugAsync(TenantId tenantId, Slug slug, CancellationToken cancellationToken)
        => Task.FromResult(_pages.FirstOrDefault(p => p.TenantId == tenantId && p.Slug == slug));

    public Task<bool> SlugExistsAsync(TenantId tenantId, Slug slug, CancellationToken cancellationToken)
        => Task.FromResult(_pages.Any(p => p.TenantId == tenantId && p.Slug == slug));

    public Task<IReadOnlyList<ContentPage>> GetAllByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ContentPage>>(
            _pages.Where(p => p.TenantId == tenantId)
                  .OrderBy(p => p.Status == ContentPageStatus.Draft ? 0 : 1)
                  .ThenByDescending(p => p.UpdatedAt)
                  .ToList());

    public Task<IReadOnlySet<TenantId>> ListTenantIdsWithPublishedPageAsync(IReadOnlyCollection<TenantId> candidateTenantIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlySet<TenantId>>(
            _pages.Where(p => candidateTenantIds.Contains(p.TenantId) && p.Status == ContentPageStatus.Published)
                  .Select(p => p.TenantId)
                  .ToHashSet());

    public Task<IReadOnlyList<PublishedContentPageRef>> ListPublishedPagesAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PublishedContentPageRef>>(
            _pages.Where(p => p.Status == ContentPageStatus.Published)
                  .Select(p => new PublishedContentPageRef(p.TenantId, p.Slug.Value, p.UpdatedAt))
                  .ToList());

    public Task<(IReadOnlyList<ContentPage> Items, int TotalCount)> GetPagedAsync(
        TenantId tenantId, ContentPageStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
    {
        var filtered = _pages
            .Where(p => p.TenantId == tenantId)
            .Where(p => statusFilter is null || p.Status == statusFilter)
            .ToList();
        var items = filtered.Skip(page.Skip).Take(page.PageSize).ToList();
        return Task.FromResult(((IReadOnlyList<ContentPage>)items, filtered.Count));
    }

    public Task<IReadOnlyList<ContentPage>> GetPublishedWithBlocksAsync(TenantId tenantId, int take, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ContentPage>>(
            _pages.Where(p => p.TenantId == tenantId && p.Status == ContentPageStatus.Published)
                  .OrderByDescending(p => p.UpdatedAt)
                  .Take(take)
                  .ToList());

    public Task AddAsync(ContentPage page, CancellationToken cancellationToken)
    {
        _pages.Add(page);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
