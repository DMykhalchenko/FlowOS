using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6726 — OrderDetail follows the detail-sheet grammar (docs/ui/components/DetailSheet/spec.md → The sheet grammar):
// the order's state is ONE outlined badge, never hero text, and the placed-at time is a labelled fact.
public sealed class OrderDetailTests : FlowOSTestContext
{
    private IRenderedComponent<OrderDetail> RenderDetail(string status, string statusLabel)
    {
        Services.AddScoped(_ => Substitute.For<IShopAdminClient>());

        return Render<OrderDetail>(p => p
            .Add(c => c.Order, new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", status, 90000, DateTimeOffset.UtcNow, []))
            .Add(c => c.TenantId, Guid.NewGuid())
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.StatusLabel, statusLabel));
    }

    [Theory]
    [InlineData("Pending", "wait")]
    [InlineData("Confirmed", "ok")]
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

        Assert.Single(cut.FindAll(".ord-row-tx--label"));
        Assert.Contains("ord-row-rt--fact", cut.Find(".ord-row-rt--fact").ClassList);
    }
}
