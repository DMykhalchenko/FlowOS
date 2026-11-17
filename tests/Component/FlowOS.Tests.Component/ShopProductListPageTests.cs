using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Pages.Admin.Shop;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #10600 — the «Магазин» page of the boards Shop / ShopIssue: new orders above the goods; a PAID order is handed over by its key and leaves the list,
// an unpaid one opens the sheet where the money is taken first (#10601); the low-stock mark comes from the read, not from the page.
public sealed class ShopProductListPageTests : FlowOSTestContext
{
    private readonly IShopAdminClient _shop = Substitute.For<IShopAdminClient>();
    private readonly IShopOrderCheckoutClient _payments = Substitute.For<IShopOrderCheckoutClient>();
    private readonly TenantId _tenantId = new(Guid.NewGuid());
    private readonly Guid _paidOrder = Guid.NewGuid();
    private readonly Guid _unpaidOrder = Guid.NewGuid();

    public ShopProductListPageTests()
    {
        Services.AddSingleton(_shop);
        Services.AddSingleton(_payments);
        _shop.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        _shop.GetOrdersInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([
                Order(_paidOrder, "Ірина Мороз", "Килимок 4 мм", 120_000, "Confirmed", 0),
                Order(_unpaidOrder, "Оксана Ткач", "Блок для йоги", 35_000, "Confirmed", 1),
                Order(Guid.NewGuid(), "Хтось", "Ремінь", 28_000, "Cancelled", 2),
                Order(Guid.NewGuid(), "Видано", "Ремінь", 28_000, "Issued", 3),
            ]);
        // Only the paid one is POSITIVELY known paid; the other two are unpaid / unknown and must get no key (absence is not payment, #10600 review).
        _payments.GetPaidOrderIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<Guid> { _paidOrder });
        _shop.GetAllProductsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns([
                new ProductDto(Guid.NewGuid(), "Ремінь", "Інвентар", 28_000, 8, true, null),
                new ProductDto(Guid.NewGuid(), "Килимок 4 мм", "Інвентар", 120_000, 2, true, null, LowStockThreshold: 3, IsLowStock: true),
            ]);
    }

    private static TenantOrderView Order(Guid id, string buyer, string product, long total, string status, int minutes) =>
        new(id, Guid.NewGuid(), buyer, status, total, new DateTimeOffset(2026, 11, 17, 9, minutes, 0, TimeSpan.Zero),
            [new OrderLineItemDto(Guid.NewGuid(), product, 1, total, total)]);

    [Fact]
    public void ListsOnlyOrdersStillToHandOver_AndMarksLowStock()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("[data-testid=shop-order]").Count);
            Assert.Equal(2, cut.FindAll("[data-testid=shop-product]").Count);
        });
        Assert.Contains("Килимок 4 мм", cut.Find("[data-testid=shop-product]").TextContent);
        Assert.Single(cut.FindAll(".shp-low"));
    }

    [Fact]
    public void BothOrdersHaveTheKey_ThePaidOneIssuesAtOnce_TheUnpaidOneOpensTheSheet()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order]").Count));
        var rows = cut.FindAll("[data-testid=shop-order]");
        Assert.Single(rows[0].QuerySelectorAll("[data-testid=shop-issue]"));
        Assert.Contains("Ірина Мороз", rows[0].TextContent);
        Assert.Single(rows[1].QuerySelectorAll("[data-testid=shop-issue-unpaid]"));
        Assert.Contains("Оксана Ткач", rows[1].TextContent);
        Assert.Empty(cut.FindAll(".shi-sheet"));
    }

    [Fact]
    public void TheKeyOfAnUnpaidOrder_OpensTheSheetWithItsLines_AndIssuesNothingYet()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-unpaid]")));

        cut.Find("[data-testid=shop-issue-unpaid]").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-lines]")));
        Assert.Contains("Блок для йоги", cut.Find("[data-testid=shop-issue-lines]").TextContent);
        _shop.DidNotReceiveWithAnyArgs().IssueOrderAsync(default, default, default);
        _payments.DidNotReceiveWithAnyArgs().CollectCashAndIssueAsync(default, default, default);
    }

    [Fact]
    public void CashFromTheSheet_SettlesThenIssues_AndTheRowLeaves()
    {
        _payments.CollectCashAndIssueAsync(Arg.Any<TenantId>(), _unpaidOrder, Arg.Any<CancellationToken>()).Returns(new CollectAndIssueResult(35_000, false));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-unpaid]")));
        cut.Find("[data-testid=shop-issue-unpaid]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shi-sheet")));

        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order]")));
        _payments.Received(1).CollectCashAndIssueAsync(_tenantId, _unpaidOrder, Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll(".shi-sheet"));
    }

    [Fact]
    public void IssuingAPaidOrder_CallsTheClientOnceAndTheRowLeaves()
    {
        _shop.IssueOrderAsync(Arg.Any<TenantId>(), _paidOrder, Arg.Any<CancellationToken>())
            .Returns(new OrderDto(_paidOrder, Guid.NewGuid(), "Issued", 120_000, new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero), []));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue]")));

        cut.Find("[data-testid=shop-issue]").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order]")));
        _shop.Received(1).IssueOrderAsync(_tenantId, _paidOrder, Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll("[data-testid=shop-issue]"));
    }

    [Fact]
    public void ARefusedHandOver_KeepsTheRowAndShowsTheError()
    {
        _shop.IssueOrderAsync(Arg.Any<TenantId>(), _paidOrder, Arg.Any<CancellationToken>())
            .Returns<OrderDto>(_ => throw new InvalidOperationException("boom"));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue]")));

        cut.Find("[data-testid=shop-issue]").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shp-error")));
        Assert.Equal(2, cut.FindAll("[data-testid=shop-order]").Count);
    }

    [Fact]
    public void WithoutPro_ShowsTheLockedLine_AndReadsNothingElse()
    {
        _shop.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(false);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shp-locked")));
        Assert.Empty(cut.FindAll("[data-testid=shop-order]"));
        _shop.DidNotReceiveWithAnyArgs().GetOrdersInWindowAsync(default, default, default, default);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", _tenantId.Value.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProductListPage>());
    }
}
