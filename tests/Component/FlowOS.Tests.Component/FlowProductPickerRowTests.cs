// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #13480 — a product is a list-row like the other pickers' results (#6184), not a table row.
public sealed class FlowProductPickerRowTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly ProductDto Mat = new(Guid.NewGuid(), "Килимок", "Інвентар", 45_000, 5, true, null);

    public FlowProductPickerRowTests()
    {
        var shop = Substitute.For<IShopAdminClient>();
        shop.GetProductsAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ProductDto>([Mat], 1, 1, 50));
        Services.AddSingleton(shop);
    }

    [Fact]
    public void AProduct_IsOneRow_AndPressingItAddsIt()
    {
        ProductDto? added = null;
        var cut = Render<FlowProductPicker>(p => p
            .Add(x => x.TenantId, Tenant)
            .Add(x => x.OnAdd, product => added = product));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fep-result-btn")));
        Assert.Empty(cut.FindAll(".flow-data-grid"));
        Assert.Equal("Килимок", cut.Find(".fep-result-name").TextContent);
        Assert.Equal($"Інвентар · {Money.FromKopecks(45_000).ToDisplay()}", cut.Find(".fep-result-contact").TextContent);

        cut.Find(".fep-result-btn").Click();

        Assert.Equal(Mat, added);
    }
}
