// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #10828 layer 4b — one open order of the shop, the panel and the sheet of boards DeskShop / ShopIssue, opened by «Магазин» (which knows whether the order is paid) and by the feed cell «Замовлення»
// (which does not, so the flow asks Payments). «Магазин» keeps its own tests of the same keys through the page; this pins what only the flow decides.
public sealed class ShopOrderFlowTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly IShopAdminClient _shop = Substitute.For<IShopAdminClient>();
    private readonly IShopOrderCheckoutClient _payments = Substitute.For<IShopOrderCheckoutClient>();
    private int _done;

    public ShopOrderFlowTests()
    {
        Services.AddSingleton(_shop);
        Services.AddSingleton(_payments);
        var sheetFocus = JSInterop.SetupModule($"./js/sheet-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetFocus.SetupVoid("attach", _ => true).SetVoidResult();
        sheetFocus.SetupVoid("detach", _ => true).SetVoidResult();
        var sheetSwipe = JSInterop.SetupModule($"./js/sheet-swipe.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetSwipe.SetupVoid("attach", _ => true).SetVoidResult();
        sheetSwipe.SetupVoid("detach", _ => true).SetVoidResult();
    }

    private IRenderedComponent<ShopOrderFlow> RenderFlow(bool? paid, bool startWithIssue = false, int number = 0) =>
        Render<ShopOrderFlow>(p => p
            .Add(c => c.Tenant, Tenant)
            .Add(c => c.OrderId, _orderId)
            .Add(c => c.Number, number)
            .Add(c => c.Buyer, "Оксана Ткач")
            .Add(c => c.Lines, [new OrderLineItemDto(Guid.NewGuid(), "Блок для йоги", 1, 35_000, 35_000)])
            .Add(c => c.TotalKopecks, 35_000)
            .Add(c => c.Paid, paid)
            .Add(c => c.StartWithIssue, startWithIssue)
            .Add(c => c.OnClose, () => { })
            .Add(c => c.OnDone, () => _done++));

    private void PaymentsKnow(bool paid) =>
        _payments.GetPaidOrderIdsAsync(Tenant, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(paid ? new HashSet<Guid> { _orderId } : new HashSet<Guid>());

    [Fact]
    public void WithoutANumber_TheTitleIsJustTheWord_NotNumberZero()
    {
        var cut = RenderFlow(paid: false);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.DoesNotContain("№", cut.Find(".sop-title").TextContent);
        Assert.Equal(AdminText.Get("Shop.Issue.TitleBare"), cut.Find(".sop-sub").TextContent.Trim());
    }

    [Fact]
    public void WithANumber_TheTitleCarriesIt()
    {
        var cut = RenderFlow(paid: false, number: 2);

        cut.WaitForAssertion(() => Assert.Contains("2", cut.Find(".sop-sub").TextContent));
    }

    [Fact]
    public void WhenTheHostDoesNotKnowIfItIsPaid_TheFlowAsksPayments_AndShowsThePanelOnlyAfterTheAnswer()
    {
        PaymentsKnow(paid: true);

        var cut = RenderFlow(paid: null);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.Contains("sop-paid", cut.Find("[data-testid=shop-order-panel-pay]").ClassList);
    }

    [Fact]
    public void AnAnswerThatCannotBeRead_IsNeitherPaidNorUnpaid_NoKeyIsOffered_AndARetryAsksAgain()
    {
        _payments.GetPaidOrderIdsAsync(Tenant, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("payments down"));

        var cut = RenderFlow(paid: null);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fer")));
        Assert.Empty(cut.FindAll("[data-testid=shop-order-panel]"));
        Assert.Empty(cut.FindAll(".shi-sheet"));
        _shop.DidNotReceiveWithAnyArgs().IssueOrderAsync(default, default, default);

        PaymentsKnow(paid: true);
        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.Contains("sop-paid", cut.Find("[data-testid=shop-order-panel-pay]").ClassList);
    }

    [Fact]
    public void AnUnpaidOrder_CanOpenStraightOnTheSheet_FromTheListsOwnKey()
    {
        var cut = RenderFlow(paid: false, startWithIssue: true, number: 2);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shi-sheet")));
        Assert.Empty(cut.FindAll("[data-testid=shop-order-panel]"));
    }

    [Fact]
    public void APaidOrder_IsNeverOpenedOnTheSheet_EvenWhenAsked()
    {
        var cut = RenderFlow(paid: true, startWithIssue: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));
        Assert.Empty(cut.FindAll(".shi-sheet"));
    }

    [Fact]
    public void IssuingAPaidOrder_HandsItOverOnce_AndTellsTheHost()
    {
        _shop.IssueOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>())
            .Returns(new OrderDto(_orderId, Guid.NewGuid(), "Issued", 35_000, new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero), []));
        var cut = RenderFlow(paid: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));

        cut.FindAll(".sop-foot button").Last().Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        _shop.Received(1).IssueOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("shop.order_already_issued")]
    [InlineData("shop.order_not_issuable")]
    public void AnOrderIssuedOrCancelledElsewhere_IsStale_NotAnError_SoTheHostDropsIt(string code)
    {
        _shop.IssueOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException(code));
        var cut = RenderFlow(paid: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));

        cut.FindAll(".sop-foot button").Last().Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        Assert.Empty(cut.FindAll("[data-testid=shop-order-panel-error]"));
    }

    [Fact]
    public void AFailedHandOver_ShowsTheErrorOnThePanel_AndTheHostIsNotTold()
    {
        _shop.IssueOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());
        var cut = RenderFlow(paid: true);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel]")));

        cut.FindAll(".sop-foot button").Last().Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-order-panel-error]")));
        Assert.Equal(0, _done);
    }
}
