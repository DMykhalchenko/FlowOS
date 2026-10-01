using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5883 — CreditDetail gains one next-move: «Записати повернення», which records the WHOLE credit as
// already returned to the payer. The dock offers «Закрити» plus that key; a refusal re-enables the key
// and shows the localized error; success raises OnRefunded and nothing else.
public sealed class CreditDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly Guid OrderGuid = Guid.NewGuid();

    private readonly IHostPaymentClient _client = Substitute.For<IHostPaymentClient>();

    private IRenderedComponent<CreditDetail> RenderDetail(Action? onRefunded = null)
    {
        Services.AddScoped(_ => _client);

        return Render<CreditDetail>(p => p
            .Add(c => c.Credit, new CreditFeedItem(new HostCreditView(
                OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, DateTimeOffset.UtcNow, "Daria Koval")))
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnRefunded, () => onRefunded?.Invoke()));
    }

    // #6748 — whose credit this is, only where the list spans studios.
    [Fact]
    public void OwningStudio_IsAFirstRow_AndRidesOnTheRowLocation_WhenSet()
    {
        var item = new CreditFeedItem(new HostCreditView(
            OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, DateTimeOffset.UtcNow, "Daria Koval", "Сакура"));
        Services.AddScoped(_ => _client);
        var cut = Render<CreditDetail>(p => p.Add(c => c.Credit, item).Add(c => c.TenantId, TenantGuid));

        var first = cut.Find(".cd-rows .cd-row");
        Assert.Equal(AdminText.Get("Payments.StudioLabel"), first.QuerySelector(".cd-row-tx")!.TextContent.Trim());
        Assert.Equal("Сакура", first.QuerySelector(".cd-row-rt")!.TextContent.Trim());
        Assert.EndsWith("· Сакура", ((IEventFeedItem)item).Location);
    }

    [Fact]
    public void NoOwningStudio_DrawsNoStudioRow()
    {
        var cut = RenderDetail();

        Assert.DoesNotContain(cut.FindAll(".cd-row-tx"), e => e.TextContent.Trim() == AdminText.Get("Payments.StudioLabel"));
    }

    private DockKey RefundKey() => Assert.Single(
        Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");

    [Fact]
    public void TheDock_OffersCloseAndTheRefundKey_EnabledOnOpen()
    {
        RenderDetail();

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Equal(2, keys.Count);
        Assert.True(RefundKey().Enabled);
    }

    [Fact]
    public async Task TheRefundKey_RecordsTheWholeCredit_ThenRaisesOnRefunded()
    {
        var refunded = false;
        var cut = RenderDetail(() => refunded = true);

        await cut.InvokeAsync(() => RefundKey().OnClick.InvokeAsync());

        await _client.Received(1).RecordRefundAsync(
            TenantGuid, OrderGuid, 20000, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.True(refunded);
    }

    [Fact]
    public async Task WhenTheDomainRefuses_TheErrorIsLocalized_TheKeyIsReEnabled_AndOnRefundedIsNotRaised()
    {
        var refunded = false;
        _client.RecordRefundAsync(
                Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("payment.order_not_over_settled")));
        var cut = RenderDetail(() => refunded = true);

        await cut.InvokeAsync(() => RefundKey().OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("payment.order_not_over_settled", cut.Markup);
        Assert.False(refunded);
        Assert.True(RefundKey().Enabled);
    }

    // #6726 — the sheet grammar: two labelled facts (accrued, received) and the state as ONE outlined badge.
    [Fact]
    public void ShowsAccruedAndReceivedAsLabelledFacts_AndTheOverpaymentBadge()
    {
        var cut = RenderDetail();

        Assert.Equal(2, cut.FindAll(".cd-row").Count);
        Assert.Equal(AdminText.Get("Payments.CreditAccrued"), cut.FindAll(".cd-row-tx")[0].TextContent.Trim());
        Assert.Equal(AdminText.Get("Payments.CreditReceived"), cut.FindAll(".cd-row-tx")[1].TextContent.Trim());
        Assert.Equal(AdminText.Get("State.Credit.Overpayment"), Assert.Single(cut.FindAll(".cd-badge")).TextContent.Trim());
    }
}
