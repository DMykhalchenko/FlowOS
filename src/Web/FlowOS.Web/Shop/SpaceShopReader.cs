// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Shop;

// The shelf for a request of the app (#14019), from the same two clients as the page /s/{slug}/shop.
internal sealed class SpaceShopReader(IPublicShopClient shelf, IStudioPublicHomeClient homes, PublicSpaceGate gate) : ISpaceShopReader
{
    public async Task<SpaceShop?> ReadAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        if (await gate.FindAsync(slug, viewer, cancellationToken) is null
            || await shelf.GetPublicProductsAsync(slug, cancellationToken) is not { StudioName: { } name } read)
            return null;

        var home = await homes.GetAsync(slug, cancellationToken);
        return new SpaceShop(name, [.. read.Products.Select(AsABuyerSees)], home?.GalleryImagesOrEmpty.FirstOrDefault(), home?.CoverFocusX, home?.CoverFocusY);
    }

    // When to order more is the space's own business.
    internal static ProductDto AsABuyerSees(ProductDto product) => product with { LowStockThreshold = null, IsLowStock = false };
}
