using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6956 (epic #6941) — the «Магазин» settings-body. The shop CATALOGUE moved out of the retired «Товари»
// feed cell (#2512) into the `shop` settings category (page-canon §6 rule C: a catalogue of what a role
// OFFERS lives in settings). Guards the spec's states: Pro-locked is visible-but-locked (the capability
// stays discoverable off-plan, upsell CTA to the plans page), empty / loaded / error, the attention-first
// ordering carried from the retired feed row, and the no-tenant guard. Assertions key on the invariant
// (English) resx values, matching the peer settings-body tests' culture.
public sealed class ShopSettingsBodyTests : FlowOSTestContext
{
    private readonly IShopAdminClient _client = Substitute.For<IShopAdminClient>();

    public ShopSettingsBodyTests()
    {
        Services.AddSingleton(_client);
    }

    private static ProductDto Product(string name, long priceKopecks, int stock, bool available) =>
        new(Guid.NewGuid(), name, "category", priceKopecks, stock, available, ImageRef: null);

    private IRenderedComponent<ShopSettingsBody> RenderBody(TenantId? tenant) =>
        Render<ShopSettingsBody>(parameters => parameters.Add(c => c.Tenant, tenant));

    private static IEnumerable<AngleSharp.Dom.IElement> EditRows(IRenderedComponent<ShopSettingsBody> cut) =>
        cut.FindAll("a.asr").Where(a => a.GetAttribute("href")!.Contains("/admin/shop/products/")
                                        && a.GetAttribute("href")!.EndsWith("/edit"));

    [Fact]
    public void NonPro_RendersLockedState_Visible_ButNotTheCatalogue()
    {
        var tenant = new TenantId(Guid.NewGuid());
        _client.IsProAsync(tenant, Arg.Any<CancellationToken>()).Returns(false);

        var cut = RenderBody(tenant);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            // Locked-but-visible: the category renders with the upsell, not hidden entirely.
            Assert.Contains("The shop is a Pro feature", visible);
            Assert.Contains(cut.FindAll("a.asr"), a => a.GetAttribute("href") == "/admin/settings/billing/plans");
            // No catalogue for a non-Pro studio: no «New product» action, no product rows.
            Assert.DoesNotContain("New product", visible);
            Assert.Empty(EditRows(cut));
        });
        // A non-Pro studio must never trigger the catalogue read — the Pro gate is before it.
        _client.DidNotReceive().GetAllProductsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Pro_Empty_RendersNewProductRow_AndEmptyLine()
    {
        var tenant = new TenantId(Guid.NewGuid());
        _client.IsProAsync(tenant, Arg.Any<CancellationToken>()).Returns(true);
        _client.GetAllProductsAsync(tenant, Arg.Any<CancellationToken>()).Returns([]);

        var cut = RenderBody(tenant);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("New product", visible);
            Assert.Contains(cut.FindAll("a.asr"), a => a.GetAttribute("href") == "/admin/shop/products/new");
            Assert.Contains("No products yet", visible);
            Assert.Empty(EditRows(cut));
        });
    }

    [Fact]
    public void Pro_Loaded_OrdersAttentionFirst_AndRowRoutesToTheEditForm()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var healthy = Product("Alpha towel", 10_000, stock: 5, available: true);
        var outOfStock = Product("Zeta mat", 20_000, stock: 0, available: true);
        _client.IsProAsync(tenant, Arg.Any<CancellationToken>()).Returns(true);
        // Returned healthy-first so the test proves the body re-orders rather than echoing input order.
        _client.GetAllProductsAsync(tenant, Arg.Any<CancellationToken>()).Returns([healthy, outOfStock]);

        var cut = RenderBody(tenant);

        cut.WaitForAssertion(() =>
        {
            var rows = EditRows(cut).ToList();
            Assert.Equal(2, rows.Count);
            // Attention first: the out-of-stock product sits above the healthy one (which is ALSO its
            // reverse-alphabetical position, so this cannot pass on an accidental name sort).
            Assert.EndsWith($"/admin/shop/products/{outOfStock.Id}/edit", rows[0].GetAttribute("href"));
            Assert.EndsWith($"/admin/shop/products/{healthy.Id}/edit", rows[1].GetAttribute("href"));
            // Detail reads «price · availability», differently for out-of-stock vs in-stock.
            Assert.Contains("Out of stock", rows[0].QuerySelector(".asr-detail")!.TextContent);
            Assert.Contains("in stock", rows[1].QuerySelector(".asr-detail")!.TextContent);
        });
    }

    [Fact]
    public void NullTenant_RendersNoSpace_NotTheCatalogue()
    {
        var cut = RenderBody(tenant: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("The shop is available in a space only", string.Concat(cut.Nodes.Select(n => n.TextContent)));
            Assert.Empty(EditRows(cut));
        });
        _client.DidNotReceive().IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClientFailure_RendersError_NotARawStatus()
    {
        var tenant = new TenantId(Guid.NewGuid());
        _client.IsProAsync(tenant, Arg.Any<CancellationToken>())
            .Returns<bool>(_ => throw new InvalidOperationException("boom"));

        var cut = RenderBody(tenant);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Could not load products", visible);
            Assert.DoesNotContain("boom", visible);
        });
    }
}
