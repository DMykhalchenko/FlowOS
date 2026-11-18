using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6726 — OrderDetail follows the detail-sheet grammar (docs/ui/components/DetailSheet/spec.md → The sheet grammar):
// the order's state is ONE outlined badge, never hero text, and the placed-at time is a labelled fact.
public sealed class OrderDetailTests : FlowOSTestContext
{
    private IRenderedComponent<OrderDetail> RenderDetail(string status, string statusLabel, params OrderLineItemDto[] items)
    {
        return Render<OrderDetail>(p => p
            .Add(c => c.Order, new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", status, 90000, DateTimeOffset.UtcNow, items))
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.StatusLabel, statusLabel));
    }

    [Theory]
    [InlineData("Pending", "wait")]
    [InlineData("Confirmed", "ok")]
    [InlineData("Issued", "ok")]
    [InlineData("Cancelled", "term")]
    public void ShowsOneBadge_ToneFollowingTheStatus_AndNoStatusInTheHero(string status, string tone)
    {
        var cut = RenderDetail(status, "Label");

        var badge = Assert.Single(cut.FindAll(".ord-badge"));
        Assert.Contains($"ord-badge--{tone}", badge.ClassList);
        Assert.Equal("Label", badge.TextContent.Trim());
        Assert.Empty(cut.FindAll(".ord-hero-sub"));
    }

    [Fact]
    public void PlacedAt_IsALabelledFact()
    {
        var cut = RenderDetail("Pending", "Label");

        Assert.Equal(AdminText.Get("Order.Fact.Placed"), Assert.Single(cut.FindAll(".ord-row-tx--label")).TextContent.Trim());
        Assert.Empty(cut.FindAll(".ord-row-ic"));
    }

    [Fact]
    public void LineItems_AreNameAndAmountRows_WithoutALabelOrAnIcon()
    {
        var cut = RenderDetail("Pending", "Label",
            new OrderLineItemDto(Guid.NewGuid(), "Yoga mat", 2, 30000, 60000));

        Assert.Equal(2, cut.FindAll(".ord-row").Count);
        var item = cut.FindAll(".ord-row")[1];
        Assert.Contains("Yoga mat", item.QuerySelector(".ord-row-tx")!.TextContent);
        Assert.Contains("×2", item.QuerySelector(".ord-row-tx")!.TextContent);
        Assert.DoesNotContain("ord-row-tx--label", item.QuerySelector(".ord-row-tx")!.ClassList);
    }

    // An order that is still to hand over is not this sheet (ShopOrderFlow opens it); this one is read-only, so its dock carries only the way out.
    [Theory]
    [InlineData("Issued")]
    [InlineData("Cancelled")]
    public void AClosedOrder_OffersOnlyTheExitKey_NoCancelNoDanger(string status)
    {
        Render<OrderDetail>(p => p
            .Add(c => c.Order, new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", status, 90000, DateTimeOffset.UtcNow, []))
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.StatusLabel, status));

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Single(keys);
        Assert.DoesNotContain(keys, k => k.Role == DockRoles.ConfirmOpener || k.Kind == DockKeyKind.Danger);
    }
}
