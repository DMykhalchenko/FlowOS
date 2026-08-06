using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

// What a storefront link needs and nothing else. `ContentPageListItemDto` also carries `Id`, `Status`
// and `UpdatedAt`; a public page has no use for any of them, and the narrow shape is what keeps a
// future caller from rendering an internal id into anonymous HTML.
public sealed record PublicContentPageLink(string Slug, string Title);

public interface IPublicContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(
        string tenantSlug, CancellationToken cancellationToken);
}

// Resolves its handler and repository from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class PublicContentClient : IPublicContentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public const int MaxLinks = 12;

    public PublicContentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublishedPageBySlugQueryHandler>();

        var tenant = await tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null) return null;

        Slug pageSlug;
        try { pageSlug = Slug.Create(slug); }
        catch (InvalidOperationException) { return null; }

        var page = await handler.HandleAsync(
            new GetPublishedPageBySlugQuery(tenant.Id, pageSlug), cancellationToken).ConfigureAwait(false);

        return page is null ? null : page with { TenantName = tenant.Name };
    }

    // The storefront's "Сторінки" region (#3720). Two things here are load-bearing:
    //
    // · `ContentPageStatus.Published` is passed EXPLICITLY. The sibling `GetAllTenantContentPagesQuery`
    //   takes no filter, and using it would put drafts on an anonymous page — a null filter here means
    //   "every status", not "the safe default".
    // · The page size is a BOUND, not paging. This region is a doorway into the studio's content, not
    //   its archive; there is no "show more" on a storefront front door. The repository orders by
    //   `UpdatedAt` descending, so what survives the bound is what the studio last worked on.
    public async Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantContentPagesQueryHandler>();

        var tenant = await tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null) return [];

        var result = await handler.HandleAsync(
            new GetTenantContentPagesQuery(tenant.Id, ContentPageStatus.Published, PageRequest.Of(1, MaxLinks)),
            cancellationToken).ConfigureAwait(false);

        return result.Items.Select(p => new PublicContentPageLink(p.Slug, p.Title)).ToList();
    }
}
