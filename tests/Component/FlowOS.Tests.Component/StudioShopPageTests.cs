using Bunit;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4765 — the public storefront: browses a tenant's PUBLISHED products only (IsAvailable == true is
// enforced server-side, in GetPublicProductsQueryHandler — this page never sees a discontinued product
// at all, so there is nothing for it to filter or hide).
public sealed class StudioShopPageTests : FlowOSTestContext
{
    private IRenderedComponent<StudioShopPage> RenderPage(bool resolves, params ProductDto[] products)
    {
        Services.AddSingleton<IPublicShopClient>(new FakePublicShopClient(resolves, products));
        Services.AddSingleton(Substitute.For<IStudioPublicHomeClient>());
        Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
        return Render<StudioShopPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    private static ProductDto Product(string name, int stock, long priceKopecks = 50_000) =>
        new(Guid.NewGuid(), name, "Equipment", priceKopecks, stock, IsAvailable: true, ImageRef: null);

    [Fact]
    public void InStock_RendersCard_WithInStockLine()
    {
        var cut = RenderPage(true, Product("Yoga Mat", stock: 20));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shp-card")));
        Assert.Contains("Yoga Mat", cut.Markup);
        Assert.Empty(cut.FindAll(".shp-card--out"));
        Assert.Equal("In stock", cut.Find(".shp-stock").TextContent);
    }

    [Fact]
    public void LowStock_RendersRemainingCount()
    {
        var cut = RenderPage(true, Product("Strap", stock: 2));

        cut.WaitForAssertion(() => Assert.Equal("2 left", cut.Find(".shp-stock").TextContent));
    }

    [Fact]
    public void OutOfStock_RendersBadge()
    {
        var cut = RenderPage(true, Product("Water Bottle", stock: 0));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shp-card--out")));
        Assert.Single(cut.FindAll(".shp-stock"));
        Assert.Empty(cut.FindAll("a.shp-card"));
    }

    [Fact]
    public void AProductInStock_IsALinkToItsOwnOrder()
    {
        var mat = Product("Yoga Mat", stock: 20);
        var cut = RenderPage(true, mat);

        cut.WaitForAssertion(() => Assert.Equal($"/s/demo-studio/shop?product={mat.Id}", cut.Find("a.shp-card").GetAttribute("href")));
    }

    [Fact]
    public void Empty_ShowsMessageAndBackToStudioAction()
    {
        var cut = RenderPage(true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shp-empty")));
        Assert.Contains(cut.FindAll("a.shp-empty-action"), a => a.GetAttribute("href") == "/s/demo-studio");
    }

    [Fact]
    public void NotFound_ShowsNotFoundBranch_NoCards()
    {
        var cut = RenderPage(false);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shp-not-found")));
        Assert.Empty(cut.FindAll(".shp-card"));
    }

    private sealed class FakePublicShopClient(bool resolves, ProductDto[] products) : IPublicShopClient
    {
        public Task<(string? StudioName, IReadOnlyList<ProductDto> Products)> GetPublicProductsAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<ProductDto>)>(
                resolves ? ("Demo Studio", products) : (null, []));
    }
}
