using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.ContentHub;

public interface IPublicContentClient
{
    Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken);
}

public sealed class PublicContentClient : IPublicContentClient
{
    private readonly ITenantRepository _tenants;
    private readonly GetPublishedPageBySlugQueryHandler _handler;

    public PublicContentClient(ITenantRepository tenants, GetPublishedPageBySlugQueryHandler handler)
    {
        _tenants = tenants;
        _handler = handler;
    }

    public async Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
        string tenantSlug, string slug, CancellationToken cancellationToken)
    {
        var tenant = await _tenants.FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null) return null;

        Slug pageSlug;
        try { pageSlug = Slug.Create(slug); }
        catch (InvalidOperationException) { return null; }

        var page = await _handler.HandleAsync(
            new GetPublishedPageBySlugQuery(tenant.Id, pageSlug), cancellationToken).ConfigureAwait(false);

        return page is null ? null : page with { TenantName = tenant.Name };
    }
}
