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
