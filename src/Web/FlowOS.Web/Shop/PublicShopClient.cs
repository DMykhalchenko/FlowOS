// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Shop.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Shop;

public interface IPublicShopClient
{
    // The public storefront's read (#4765): a tenant's published catalogue only. Mirrors
    // IPublicScheduleClient.GetPublicCalendarAsync's (StudioName, Items) shape so the storefront page
    // reads the same way as the classes page it sits beside.
    Task<(string? StudioName, IReadOnlyList<ProductDto> Products)> GetPublicProductsAsync(
        string tenantSlug, CancellationToken cancellationToken);
}

// ADR-0014 (#2454): resolves handlers/repositories from a fresh DI child scope per operation, never
// constructor-injected, so this client never races the circuit-scoped DbContext with a sibling component.
public sealed class PublicShopClient : IPublicShopClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PublicShopClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<(string? StudioName, IReadOnlyList<ProductDto> Products)> GetPublicProductsAsync(
        string tenantSlug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenant = await sp.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is null) return (null, []);

        // #3181 — Shop is a Pro capability, enforced here too (defense-in-depth alongside the admin
        // form pages' own IsProAsync check): a tenant that downgraded from Pro can still hold old
        // products with IsAvailable == true, and this is the read that would otherwise still show them
        // to an anonymous visitor. Not-Pro reads as an empty shop, not a 404 — the studio itself is real.
        // D52-X66 (#12216): with the limits on, the shelf is public whatever the plan — what the studio already sells keeps selling.
        var isPro = sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.PlatformProLimits)
            || await sp.GetRequiredService<IProEntitlementQuery>().IsProAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        if (!isPro) return (tenant.Name, []);

        var products = await sp.GetRequiredService<GetPublicProductsQueryHandler>()
            .HandleAsync(new GetPublicProductsQuery(tenant.Id), cancellationToken).ConfigureAwait(false);

        return (tenant.Name, products);
    }
}
