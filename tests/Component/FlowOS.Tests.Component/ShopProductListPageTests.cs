using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Web.Components;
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
        // The panel is a sheet: its focus and swipe modules answer (the context's own stub of «attach» never returns, which only a test that waits on a re-render of an open sheet notices).
        var sheetFocus = JSInterop.SetupModule($"./js/sheet-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetFocus.SetupVoid("attach", _ => true).SetVoidResult();
        sheetFocus.SetupVoid("detach", _ => true).SetVoidResult();
        var sheetSwipe = JSInterop.SetupModule($"./js/sheet-swipe.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetSwipe.SetupVoid("attach", _ => true).SetVoidResult();
        sheetSwipe.SetupVoid("detach", _ => true).SetVoidResult();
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

    private readonly Guid _buyerActor = Guid.NewGuid();

    private TenantOrderView Order(Guid id, string buyer, string product, long total, string status, int minutes) =>
        new(id, Guid.NewGuid(), buyer, status, total, new DateTimeOffset(2026, 11, 17, 9, minutes, 0, TimeSpan.Zero),
            [new OrderLineItemDto(Guid.NewGuid(), product, 1, total, total)], id == _paidOrder ? _buyerActor : null);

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
        Assert.Single(cut.FindAll(".shp-product--link .shp-low"));
    }

    // #13549 (boards SwipeShop, DeskShop): the phone row says whether the good is on the shelf, the desktop row how many are.
    [Theory]
    [InlineData(8, true, false, "in stock", "8 in stock")]
    [InlineData(8, false, false, "out of stock", "out of stock")]
    [InlineData(0, true, false, "out of stock", "out of stock")]
    [InlineData(2, false, true, "out of stock", "out of stock")]
    [InlineData(2, true, true, "2 left", "2 left")]
    public void ARow_SaysWhatIsOnTheShelf(int stock, bool available, bool low, string phone, string desktop)
    {
        _shop.GetAllProductsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns([new ProductDto(Guid.NewGuid(), "Блок", "Інвентар", 35_000, stock, available, null, IsLowStock: low)]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-product]")));
        Assert.Equal(phone, cut.Find(".shp-product--link .shp-product-body span:last-child").TextContent.Trim());
        Assert.Equal(desktop, cut.Find(".shp-product--open .shp-product-body span:last-child").TextContent.Trim());
    }

    [Fact]
    public void BelowTheLimit_TheCounterStandsBesideAdd_AndThereIsNoCard()
    {
        _shop.GetProductQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new ShopProductQuotaReading(3, 2));
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("2 of 3 · without Pro", cut.Find("[data-testid=shop-quota]").TextContent.Trim()));
        Assert.NotEmpty(cut.FindAll(".shp-add"));
        Assert.Empty(cut.FindAll("[data-testid=shop-quota-card]"));
    }

    [Fact]
    public void AtTheLimit_TheCounterReplacesAdd_AndTheCardLeadsToTheTariff()
    {
        _shop.GetProductQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new ShopProductQuotaReading(3, 3));
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("3 of 3 · without Pro", cut.Find("[data-testid=shop-quota]").TextContent.Trim()));
        Assert.Empty(cut.FindAll(".shp-add"));
        var card = cut.Find("[data-testid=shop-quota-card]");
        Assert.Contains("Without Pro — up to 3 products", card.TextContent);
        Assert.All(card.QuerySelectorAll("a"), a => Assert.Equal("/admin/settings/billing/plans", a.GetAttribute("href")));
    }

    [Fact]
    public void WithTheLimitsOff_NothingIsCounted_AndAddStays()
    {
        _shop.GetProductQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns((ShopProductQuotaReading?)null);
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shp-add")));
        Assert.Empty(cut.FindAll("[data-testid=shop-quota]"));
        Assert.Empty(cut.FindAll("[data-testid=shop-quota-card]"));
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

    [Fact]
    public void TheBodyOfAnOrderRow_OpensThePanelWithTheBuyerTheLinesAndThePayment()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order-open]").Count));

        cut.FindAll("[data-testid=shop-order-open]")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.Contains("Оксана Ткач", cut.Find("[data-testid=shop-order-panel]").TextContent);
        Assert.Contains("Блок для йоги", cut.Find("[data-testid=shop-order-panel-lines]").TextContent);
        Assert.Contains("350", cut.Find("[data-testid=shop-order-panel-pay]").TextContent);
        _shop.DidNotReceiveWithAnyArgs().IssueOrderAsync(default, default, default);
    }

    [Fact]
    public void TheBodyOfAProductRow_OpensThePanelWithItsPriceAvailabilityAndCategory_AndTheKeyEdits()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-product-open]").Count));

        cut.FindAll("[data-testid=shop-product-open]")[0].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-product-panel]")));
        Assert.Contains("Килимок 4 мм", cut.Find("[data-testid=shop-product-panel]").TextContent);
        Assert.Contains("1", cut.Find("[data-testid=shop-product-panel-price]").TextContent);
        Assert.Contains("2", cut.Find("[data-testid=shop-product-panel-stock]").TextContent);
        Assert.Equal("Інвентар", cut.Find("[data-testid=shop-product-panel-category]").TextContent);

        cut.Find(".spp-foot button").Click();

        Assert.EndsWith("/edit", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void ThePanelOfAPaidOrder_IssuesIt_AndClosesWhenTheRowLeaves()
    {
        _shop.IssueOrderAsync(Arg.Any<TenantId>(), _paidOrder, Arg.Any<CancellationToken>())
            .Returns(new OrderDto(_paidOrder, Guid.NewGuid(), "Issued", 120_000, new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero), []));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order-open]").Count));
        cut.FindAll("[data-testid=shop-order-open]")[0].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));

        cut.FindAll("[data-testid=shop-order-panel] .flow-key, .sop-foot button").Last().Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=shop-order-panel]")));
        _shop.Received(1).IssueOrderAsync(_tenantId, _paidOrder, Arg.Any<CancellationToken>());
        Assert.Single(cut.FindAll("[data-testid=shop-order]"));
    }

    [Fact]
    public void ThePanelOfAnUnpaidOrder_HandsOverToTheSheetWhereTheMoneyIsTaken()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order-open]").Count));
        cut.FindAll("[data-testid=shop-order-open]")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));

        cut.FindAll(".sop-foot button").Last().Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shi-sheet")));
        Assert.Empty(cut.FindAll("[data-testid=shop-order-panel]"));
        _shop.DidNotReceiveWithAnyArgs().IssueOrderAsync(default, default, default);
    }

    private IReadOnlyList<DockKey> DockKeys => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    private async Task OpenPanelAndAskToCancel(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int row)
    {
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order-open]").Count));
        cut.FindAll("[data-testid=shop-order-open]")[row].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        cut.FindAll(".sop-foot button")[^2].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel-confirm]")));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task CancellingFromThePanel_IsAConfirmationStep_AndOnlyTheDestructiveKeyCancels()
    {
        var cut = RenderPage();
        await OpenPanelAndAskToCancel(cut, 1);
        Assert.Empty(cut.FindAll("[data-testid=shop-order-panel]"));
        await _shop.DidNotReceiveWithAnyArgs().CancelOrderAsync(default, default, default);

        await cut.InvokeAsync(DockKeys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order]")));
        await _shop.Received(1).CancelOrderAsync(_tenantId, _unpaidOrder, Arg.Any<CancellationToken>());
    }

    // Board DeskShop (D52-K1): at 1440 the panel is a side panel over the page, and the foot of the list's detail pane lies under it at 0×0 — the cancel step's keys are the foot of the panel itself,
    // or the order cannot be cancelled on a desktop (found by the live click, #10828 layer 4g).
    [Fact]
    public async Task TheConfirmStep_DrawsItsKeysInTheFootOfThePanelItself()
    {
        var cut = RenderPage();
        await OpenPanelAndAskToCancel(cut, 1);

        cut.WaitForAssertion(() =>
        {
            var foot = Assert.Single(cut.FindAll("[data-testid=shop-order-panel-confirm] > .fpa"));
            Assert.Single(foot.QuerySelectorAll("button.ar-key--danger"));
        });
    }

    [Fact]
    public async Task TheConfirmStep_CanBeLeftWithoutCancelling()
    {
        var cut = RenderPage();
        await OpenPanelAndAskToCancel(cut, 1);

        await cut.InvokeAsync(DockKeys.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.Empty(cut.FindAll("[data-testid=shop-order-panel-confirm]"));
        // The step left the dock empty on its way out: the panel's own keys are back, or the panel can only be closed by the scrim.
        cut.WaitForAssertion(() => Assert.Contains(DockKeys, k => k.Role == DockRoles.ConfirmOpener));
        await _shop.DidNotReceiveWithAnyArgs().CancelOrderAsync(default, default, default);
        Assert.Equal(2, cut.FindAll("[data-testid=shop-order]").Count);
    }

    [Fact]
    public async Task APaidOrder_IsCancelledFromThePanelThroughTheSameStep()
    {
        var cut = RenderPage();
        await OpenPanelAndAskToCancel(cut, 0);

        await cut.InvokeAsync(DockKeys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order]")));
        await _shop.Received(1).CancelOrderAsync(_tenantId, _paidOrder, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void TheCloseKeyOfThePanel_DoesNotReadAsTheCancelKey()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order-open]").Count));

        cut.FindAll("[data-testid=shop-order-open]")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        var cancel = DockKeys.Single(k => k.Role == DockRoles.ConfirmOpener);
        Assert.Equal(DockKeyKind.Default, cancel.Kind);
        Assert.NotEqual(cancel.Label, Services.GetRequiredService<ShellDockState>().Current!.CloseLabel);
    }

    [Fact]
    public void WriteIsOnlyForABuyerWithAnAccount_AndOpensTheirConversation()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=shop-order-open]").Count));

        cut.FindAll("[data-testid=shop-order-open]")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.Equal(2, cut.FindAll(".sop-foot button").Count);

        cut.FindAll("[data-testid=shop-order-open]")[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".sop-foot button").Count));
        cut.FindAll(".sop-foot button")[0].Click();

        Assert.EndsWith($"/me/messages/c/new?with={_buyerActor}&as={_tenantId.Value}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    // Board SwipeShop (D39-S6, #7602): one key per product row, «Немає в наявності» for a product on sale and «Є в наявності» for one off the shelf; a click switches only the availability.
    [Fact]
    public void EachProductRow_HasOneSwipeKey_AndItSwitchesOnlyTheAvailability()
    {
        var onSale = new ProductDto(Guid.NewGuid(), "Блок", "Інвентар", 35_000, 5, true, null);
        var off = new ProductDto(Guid.NewGuid(), "Ремінь", "Інвентар", 28_000, 8, false, null);
        _shop.GetAllProductsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([onSale, off]);
        _shop.SetProductAvailabilityAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(onSale with { IsAvailable = call.ArgAt<bool>(2) }));
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-fsr]").Count(r => r.QuerySelector("[data-testid=shop-product]") is not null)));
        var rows = cut.FindAll("[data-fsr]").Where(r => r.QuerySelector("[data-testid=shop-product]") is not null).ToList();
        var keys = rows.Select(r => Assert.Single(r.QuerySelectorAll(".fsr-key")).TextContent.Trim()).ToList();
        Assert.Equal(["Out of stock", "In stock"], keys.OrderByDescending(k => k.StartsWith("Out", StringComparison.Ordinal)));

        rows.Single(r => r.TextContent.Contains("Блок")).QuerySelector(".fsr-key")!.Click();

        cut.WaitForAssertion(() => _shop.Received(1).SetProductAvailabilityAsync(_tenantId, onSale.Id, false, Arg.Any<CancellationToken>()));
        _shop.DidNotReceiveWithAnyArgs().UpdateProductAsync(default, default, default!, default!, default, default, default, default);
    }

    [Fact]
    public void ARefusedSwitch_SaysWhy_AndKeepsTheList()
    {
        var product = new ProductDto(Guid.NewGuid(), "Блок", "Інвентар", 35_000, 5, false, null);
        _shop.GetAllProductsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([product]);
        _shop.SetProductAvailabilityAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns<Task<ProductDto>>(_ => throw new InvalidOperationException("shop.product_not_found"));
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsr-key")));
        cut.Find(".fsr-key").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shp-error[role=alert]")));
        Assert.Single(cut.FindAll("[data-testid=shop-product]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", _tenantId.Value.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProductListPage>());
    }

    [Fact]
    public void TheChipOfTheSpace_ShowsItsLogo()
    {
        var settings = Substitute.For<FlowOS.Web.Admin.IStudioSettingsClient>();
        settings.GetAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Web.Admin.StudioSettingsDto("Простір Дихання", null, null, null, null, "Europe/Kyiv", false, false, LogoRef: "logo.abc"));
        Services.AddSingleton(settings);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.StartsWith("/media/logo.abc", cut.Find(".shp-chip-mark img").GetAttribute("src"), StringComparison.Ordinal));
    }
}
