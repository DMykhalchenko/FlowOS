using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #10828 layer 4 — the record of a closed order, drawn by the boards ShopOrderIssued and ShopOrderCancelled: «buyer · handed over / cancelled <when>», the line items,
// «Оплата» (how and when, or «не було»), the closing row in its colour, and for a cancelled order the line that sends a paid one's refund to «Оплати».
public sealed class OrderDetailTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Placed = new(2025, 3, 4, 9, 0, 0, TimeSpan.Zero);
    private readonly IShopOrderCheckoutClient _payments = Substitute.For<IShopOrderCheckoutClient>();

    public OrderDetailTests() => Services.AddSingleton(_payments);

    private IRenderedComponent<OrderDetail> RenderRecord(TenantOrderView order) =>
        Render<OrderDetail>(p => p
            .Add(c => c.Order, order)
            .Add(c => c.ClientName, "Daria Koval")
            .Add(c => c.Tenant, new TenantId(Guid.NewGuid())));

    private static TenantOrderView Order(string status, DateTimeOffset? issued = null, DateTimeOffset? cancelled = null, params OrderLineItemDto[] items) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", status, 90000, Placed, items, null, issued, cancelled);

    private void PaidInCash() =>
        _payments.GetSettlementAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new ShopOrderSettlement("cash", null, Placed.AddMinutes(4)));

    [Fact]
    public void AnIssuedOrder_SaysWhoAndWhen_HowItWasPaid_AndTheHandOverInTheTakeColour()
    {
        PaidInCash();

        var cut = RenderRecord(Order("Issued", issued: Placed.AddMinutes(5),
            items: new OrderLineItemDto(Guid.NewGuid(), "Yoga block", 1, 35000, 35000)));

        Assert.StartsWith("Daria Koval · " + AdminText.Get("Order.Record.IssuedOn").Replace("{0}", "", StringComparison.Ordinal).Trim(),
            cut.Find("[data-testid=order-record-sub]").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Contains("Yoga block · 1", cut.Find(".ord-row-tx").TextContent);
        var cash = AdminText.Get("Payments.MethodCash");
        Assert.StartsWith(char.ToLowerInvariant(cash[0]) + cash[1..] + " · ", cut.Find("[data-testid=order-record-payment]").TextContent.Trim(), StringComparison.Ordinal);
        var closed = cut.Find("[data-testid=order-record-closed]");
        Assert.Contains("ord-row-rt--take", closed.ClassList);
        Assert.Equal(AdminText.Get("Order.Record.Issued"), closed.PreviousElementSibling!.TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=order-record-refund-note]"));
    }

    [Fact]
    public void ACancelledOrderThatTookNoMoney_SaysNoPayment_TheCancelInRose_AndWhereARefundWouldBe()
    {
        var cut = RenderRecord(Order("Cancelled", cancelled: Placed.AddHours(1)));

        Assert.Equal(AdminText.Get("Order.Record.NoPayment"), cut.Find("[data-testid=order-record-payment]").TextContent.Trim());
        var closed = cut.Find("[data-testid=order-record-closed]");
        Assert.Contains("ord-row-rt--fire", closed.ClassList);
        Assert.Equal(AdminText.Get("Order.Record.Cancelled"), closed.PreviousElementSibling!.TextContent.Trim());
        Assert.Equal(AdminText.Get("Order.Record.RefundNote"), cut.Find("[data-testid=order-record-refund-note]").TextContent.Trim());
    }

    // Unknown is not «не було»: a read that failed leaves the line empty instead of saying no money was taken.
    [Fact]
    public void ASettlementThatCannotBeRead_IsNotReportedAsNoPayment()
    {
        _payments.GetSettlementAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("payments down"));

        var cut = RenderRecord(Order("Issued", issued: Placed.AddMinutes(5)));

        Assert.Equal(string.Empty, cut.Find("[data-testid=order-record-payment]").TextContent.Trim());
    }

    // A late answer for the order chosen before is not this order's payment.
    [Fact]
    public void ALateAnswerForThePreviousOrder_DoesNotLandOnTheNextOne()
    {
        var late = new TaskCompletionSource<ShopOrderSettlement?>();
        var first = Order("Issued", issued: Placed);
        var second = Order("Cancelled", cancelled: Placed);
        _payments.GetSettlementAsync(Arg.Any<TenantId>(), first.OrderId, Arg.Any<CancellationToken>()).Returns(late.Task);
        _payments.GetSettlementAsync(Arg.Any<TenantId>(), second.OrderId, Arg.Any<CancellationToken>()).Returns((ShopOrderSettlement?)null);
        var tenant = new TenantId(Guid.NewGuid());
        var cut = Render<OrderDetail>(p => p.Add(c => c.Order, first).Add(c => c.ClientName, "Daria Koval").Add(c => c.Tenant, tenant));

        cut.Render(p => p.Add(c => c.Order, second).Add(c => c.ClientName, "Daria Koval").Add(c => c.Tenant, tenant));
        cut.InvokeAsync(() => late.SetResult(new ShopOrderSettlement("cash", null, Placed)));

        cut.WaitForAssertion(() => Assert.Equal(AdminText.Get("Order.Record.NoPayment"), cut.Find("[data-testid=order-record-payment]").TextContent.Trim()));
    }

    // An order still to hand over is not this sheet (ShopOrderFlow opens it); this one is a record, so its dock carries only the way out.
    [Theory]
    [InlineData("Issued")]
    [InlineData("Cancelled")]
    public void AClosedOrder_OffersOnlyTheExitKey_NoCancelNoDanger(string status)
    {
        RenderRecord(Order(status, issued: status == "Issued" ? Placed : null, cancelled: status == "Cancelled" ? Placed : null));

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Single(keys);
        Assert.DoesNotContain(keys, k => k.Role == DockRoles.ConfirmOpener || k.Kind == DockKeyKind.Danger);
    }
}
