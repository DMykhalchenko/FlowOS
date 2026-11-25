// SPDX-License-Identifier: Apache-2.0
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

    // D52-X36 — the newest Published pages of the tenant WITH their blocks, for the one-line excerpt of a space's «Сторінки» list.
    // `GetPagedAsync` does not load blocks (a list does not need them); this one does, and is bounded by `take`.
    Task<IReadOnlyList<ContentPage>> GetPublishedWithBlocksAsync(TenantId tenantId, int take, CancellationToken cancellationToken);

    // Every page of the tenant, unpaged (#2510). The «Сторінки» cell has no date window — a page is a
    // document, not an event, so a window would hide the studio's About page for being old (page-canon §6
    // requires a non-time-shaped cell to state what bounds it instead). What bounds this read is the
    // tenant's page set itself, which is small by nature. Deliberately NOT "paged with a big page size":
    // a cap that silently drops the 21st page is not a bound, it is a lie.
    Task<IReadOnlyList<ContentPage>> GetAllByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #3610 — the public studio directory's listability check: which of a CANDIDATE set of tenants
    // already has at least one Published page. A set, not a list of pages — the directory only needs
    // membership, and a tenant with 10 published pages must not count 10 times or require the caller
    // to de-duplicate.
    Task<IReadOnlySet<TenantId>> ListTenantIdsWithPublishedPageAsync(IReadOnlyCollection<TenantId> candidateTenantIds, CancellationToken cancellationToken);

    // #3726 — every Published page on the platform, across all tenants, for /sitemap.xml. The one read
    // here that is deliberately NOT tenant-scoped: a sitemap is a cross-tenant document by definition,
    // and a per-tenant loop would issue one query per studio to build one file.
    //
    // Unpaged for the same reason GetAllByTenantAsync is (#2510): the sitemap protocol's own bound is
    // 50,000 URLs per file, so a cap below that would silently drop pages from the index while the file
    // still looked valid — the failure this issue exists to fix, reintroduced one layer down. When the
    // platform approaches that bound the answer is a sitemap index, not a LIMIT.
    Task<IReadOnlyList<PublishedContentPageRef>> ListPublishedPagesAsync(CancellationToken cancellationToken);

    Task AddAsync(ContentPage page, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
