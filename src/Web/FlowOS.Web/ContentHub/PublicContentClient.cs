using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IPublicContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken);
}

// Resolves its handler and repository from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class PublicContentClient : IPublicContentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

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
}
