// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10601 (board ShopIssue, D30-S3, K7, #7514) — the sheet of an unpaid «Видати»: the lines, «Оплата · при видачі», «Як платить», and ONE key «Отримати N ₴ і видати». Cash settles then issues in one
// step; a card starts a terminal attempt and hands the order over only when that payment is Completed; a failed charge or issue never loses what was taken.
public sealed class ShopIssueSheetTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private readonly Guid _orderId = Guid.NewGuid();

    private readonly IShopOrderCheckoutClient _payments = Substitute.For<IShopOrderCheckoutClient>();
    private readonly IShopAdminClient _shop = Substitute.For<IShopAdminClient>();
    private int _issued;
    private int _cancelled;

    public ShopIssueSheetTests()
    {
        Services.AddSingleton(_payments);
        Services.AddSingleton(_shop);
    }

    private IRenderedComponent<ShopIssueSheet> RenderSheet() =>
        Render<ShopIssueSheet>(p => p
            .Add(c => c.Tenant, Tenant)
            .Add(c => c.OrderId, _orderId)
            .Add(c => c.Number, 2)
            .Add(c => c.Buyer, "Оксана Ткач")
            .Add(c => c.Lines, [new OrderLineItemDto(Guid.NewGuid(), "Блок для йоги", 1, 35_000, 35_000)])
            .Add(c => c.TotalKopecks, 35_000)
            .Add(c => c.OnClose, () => { })
            .Add(c => c.OnIssued, () => _issued++)
            .Add(c => c.OnCancelled, () => _cancelled++));

    [Fact]
    public void TheSheet_ShowsTheOrder_TheTwoWays_AndOneKeyWithTheSum()
    {
        var cut = RenderSheet();

        Assert.Contains("Блок для йоги", cut.Find("[data-testid=shop-issue-lines]").TextContent);
        Assert.Single(cut.FindAll("[data-testid=shop-issue-way-card]"));
        Assert.Single(cut.FindAll("[data-testid=shop-issue-way-cash]"));
        var key = cut.Find(".shi-key");
        Assert.Contains("350", key.TextContent);
        Assert.Contains("hand over", key.TextContent);
    }

    [Fact]
    public void Cash_SettlesThenIssues_InOneCall()
    {
        _payments.CollectCashAndIssueAsync(Tenant, _orderId, Arg.Any<CancellationToken>()).Returns(new CollectAndIssueResult(35_000, false));
        var cut = RenderSheet();

        cut.Find("[data-testid=shop-issue-way-cash]").Click();
        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _issued));
        _payments.Received(1).CollectCashAndIssueAsync(Tenant, _orderId, Arg.Any<CancellationToken>());
        _shop.DidNotReceiveWithAnyArgs().IssueOrderAsync(default, default, default);
    }

    [Fact]
    public void ARefusedSettlement_ShowsTheReason_AndIssuesNothing()
    {
        _payments.CollectCashAndIssueAsync(Tenant, _orderId, Arg.Any<CancellationToken>())
            .Returns<CollectAndIssueResult>(_ => throw new InvalidOperationException("shop.order_payment_not_provisioned"));
        var cut = RenderSheet();

        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-error]")));
        Assert.Equal(0, _issued);
    }

    [Fact]
    public void ACard_StartsTheTerminalAttempt_ShowsTheLink_AndWaits_WithoutIssuing()
    {
        var paymentId = Guid.NewGuid();
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ShopCardCharge(paymentId, "https://terminal.example/pay"));
        var cut = RenderSheet();

        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-waiting]")));
        Assert.Equal("https://terminal.example/pay", cut.Find("[data-testid=shop-issue-terminal]").GetAttribute("href"));
        Assert.Equal(0, _issued);
        _shop.DidNotReceiveWithAnyArgs().IssueOrderAsync(default, default, default);
        _payments.DidNotReceiveWithAnyArgs().CollectCashAndIssueAsync(default, default, default);
    }

    [Fact]
    public void ACardRefusal_IsShownInWords_AndNoAttemptWaits()
    {
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ShopCardCharge(null, null, "payment.order_already_settled"));
        var cut = RenderSheet();

        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-error]")));
        Assert.Empty(cut.FindAll("[data-testid=shop-issue-waiting]"));
    }

    [Fact]
    public async Task ACompletedCardPayment_HandsTheOrderOver()
    {
        var paymentId = Guid.NewGuid();
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ShopCardCharge(paymentId, "https://terminal.example/pay"));
        _payments.GetChargeStatusAsync(Tenant, paymentId, Arg.Any<CancellationToken>()).Returns("Completed");
        var cut = RenderSheet();
        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-waiting]")));

        var stop = await cut.Instance.CheckAsync(paymentId, CancellationToken.None);

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Equal(1, _issued));
        await _shop.Received(1).IssueOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APendingCardPayment_KeepsWaiting_AndAFailedOneSaysSo()
    {
        var paymentId = Guid.NewGuid();
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ShopCardCharge(paymentId, "https://terminal.example/pay"));
        _payments.GetChargeStatusAsync(Tenant, paymentId, Arg.Any<CancellationToken>()).Returns("Pending", "Failed");
        var cut = RenderSheet();
        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-waiting]")));

        Assert.False(await cut.Instance.CheckAsync(paymentId, CancellationToken.None));
        Assert.True(await cut.Instance.CheckAsync(paymentId, CancellationToken.None));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-error]")));
        Assert.Empty(cut.FindAll("[data-testid=shop-issue-waiting]"));
        Assert.Equal(0, _issued);
    }

    [Fact]
    public async Task APaidButNotIssuedOrder_SaysTheMoneyIsSafe_AndStaysOnTheList()
    {
        var paymentId = Guid.NewGuid();
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ShopCardCharge(paymentId, "https://terminal.example/pay"));
        _payments.GetChargeStatusAsync(Tenant, paymentId, Arg.Any<CancellationToken>()).Returns("Completed");
        _shop.IssueOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>()).Returns<OrderDto>(_ => throw new InvalidOperationException("boom"));
        var cut = RenderSheet();
        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-waiting]")));

        await cut.Instance.CheckAsync(paymentId, CancellationToken.None);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-error]")));
        Assert.Equal(0, _issued);
    }

    [Fact]
    public void ACardAttemptStillInFlight_IsRefusedInWords_NotChargedTwice()
    {
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ShopCardCharge(null, null, "payment.terminal_charge_in_progress"));
        var cut = RenderSheet();

        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-error]")));
        Assert.Empty(cut.FindAll("[data-testid=shop-issue-waiting]"));
    }

    [Fact]
    public void WhileACardChargeWaits_TheOrderCannotBeCancelled()
    {
        _payments.StartCardChargeAsync(Tenant, _orderId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ShopCardCharge(Guid.NewGuid(), "https://terminal.example/pay"));
        var cut = RenderSheet();

        cut.Find("[data-testid=shop-issue-way-card]").Click();
        cut.Find(".shi-key").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=shop-issue-waiting]")));
        Assert.True(cut.Find("[data-testid=shop-issue-cancel-order]").HasAttribute("disabled"));
    }

    [Fact]
    public void CancellingTheOrder_CallsTheClient_AndTheRowLeaves()
    {
        var cut = RenderSheet();

        cut.Find("[data-testid=shop-issue-cancel-order]").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _cancelled));
        _shop.Received(1).CancelOrderAsync(Tenant, _orderId, Arg.Any<CancellationToken>());
    }
}
