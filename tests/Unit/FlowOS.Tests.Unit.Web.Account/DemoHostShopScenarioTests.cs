// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Web.Seeding;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #12421 — the demo shop asked for a fourth product on a plan that sells three, and the scenario failed there.
public sealed class DemoHostShopScenarioTests
{
    [Theory]
    [InlineData(true, 3, 3, false)]
    [InlineData(true, null, 3, true)]
    [InlineData(true, 3, 2, true)]
    [InlineData(false, 3, 3, true)]
    public async Task TheFourthProduct_IsSeededOnlyWhereThereIsAPlaceForIt(bool limitsOn, int? limit, int onSale, bool expected)
    {
        var tenant = TenantId.New();
        var products = Substitute.For<IProductRepository>();
        products.CountAvailableByTenantAsync(tenant, Arg.Any<CancellationToken>()).Returns(onSale);
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.PlatformProLimits).Returns(limitsOn);
        var plan = Substitute.For<IPlanQuotaQuery>();
        plan.LimitAsync(tenant, QuotaKind.ShopProducts, Arg.Any<CancellationToken>()).Returns(limit);

        Assert.Equal(expected, await DemoHostShopScenario.HasRoomAsync(new ShopProductQuota(products, flags, plan), tenant, CancellationToken.None));
    }
}
