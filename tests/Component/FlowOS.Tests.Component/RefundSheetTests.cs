using Bunit;
using Xunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #9022 — «Повернути» on a payment that owes a refund opens this sheet; it asks the provider through SettleRefundAsync and shows a refusal in place.
public sealed class RefundSheetTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly DateTimeOffset Moment = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static PaymentDto Owed() => new(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 25000,
        "Мобільність", "RefundOwed", Moment,
        null, null, null, "Ірина Мороз", null, null, null, "booking.cancelled", Moment, "Charge");

    private IRenderedComponent<RefundSheet> RenderSheet(IHostPaymentClient client, PaymentDto payment, Action? onSettled = null)
    {
        Services.AddScoped(_ => client);
        return Render<RefundSheet>(p => p
            .Add(c => c.Payment, payment)
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnSettled, () => onSettled?.Invoke())
            .Add(c => c.OnClose, () => { }));
    }

    // #10944 — the action is the round main key of the sheet's own dock (D52-K20), not a button in the body.
    private Task PressRefundKeyAsync() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys![0].OnClick.InvokeAsync();

    private string RefundKeyLabel() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys![0].Label;

    // #7600 (board RefundSheetUnavailable) — a payment with no way back opens the sheet with the reason and no key.
    [Fact]
    public void APaymentThatCannotBeReturned_StatesTheReason_AndOffersNoKey()
    {
        var payment = Owed() with { Provider = "PrivatBankTerminal" };
        var client = Substitute.For<IHostPaymentClient>();
        client.GetRefundUnavailableReasonAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>()).Returns("payment.refund_provider_unsupported");

        var cut = RenderSheet(client, payment);

        cut.WaitForAssertion(() => Assert.Contains("not available", cut.Find("[data-testid=refund-sheet-unavailable]").TextContent));
        Assert.Contains("Refund unavailable", cut.Markup);
        Assert.Empty(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!);
    }

    [Fact]
    public void APaymentThatCanBeReturned_HasTheKey_AndNoReason()
    {
        var payment = Owed();
        var client = Substitute.For<IHostPaymentClient>();

        var cut = RenderSheet(client, payment);

        Assert.Empty(cut.FindAll("[data-testid=refund-sheet-unavailable]"));
        Assert.Single(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!);
    }

    // #10937 M5 (board RefundSheetTerminal) — a Tap-to-Phone charge goes back through the terminal: the way reads «Tap to Phone», the key starts the terminal refund, never the provider API.
    [Fact]
    public async Task ATerminalCharge_StartsTheTerminalRefund_NotTheProviderRefund_AndOpensTheDeeplink()
    {
        var settled = false;
        var payment = Owed() with { Provider = "MonobankTerminal" };
        var client = Substitute.For<IHostPaymentClient>();
        client.StartTerminalRefundAsync(TenantGuid, payment.Id, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new HostTerminalRefundResult(Guid.NewGuid(), "https://pay.example/deeplink"));
        var cut = RenderSheet(client, payment, () => settled = true);

        Assert.Contains("Tap to Phone", cut.Markup);
        Assert.Single(cut.FindAll("[data-testid=refund-sheet-terminal-note]"));

        await cut.InvokeAsync(PressRefundKeyAsync);

        await client.Received(1).StartTerminalRefundAsync(TenantGuid, payment.Id, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await client.DidNotReceiveWithAnyArgs().SettleRefundAsync(default, default, default, default!, default!, default);
        Assert.True(settled);
        Assert.Equal("https://pay.example/deeplink", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    // #11619 — a row first meant for the terminal and then accepted by hand was never charged there: it is returned the ordinary way, with no terminal note.
    [Fact]
    public async Task ATerminalRowAcceptedByHand_IsRecordedAsReturned_NotSentToTheTerminal()
    {
        var payment = Owed() with { Provider = "MonobankTerminal", AcceptedAt = Moment, AcceptedMethod = "cash" };
        var client = Substitute.For<IHostPaymentClient>();
        client.SettleRefundAsync(TenantGuid, payment.Id, null, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new HostSettleRefund(HostSettleRefundResult.ConfirmedInCash, 25000));
        var cut = RenderSheet(client, payment);

        Assert.DoesNotContain("Tap to Phone", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=refund-sheet-terminal-note]"));

        await cut.InvokeAsync(PressRefundKeyAsync);

        await client.Received(1).SettleRefundAsync(TenantGuid, payment.Id, null, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await client.DidNotReceiveWithAnyArgs().StartTerminalRefundAsync(default, default, default!, default!, default, default);
    }

    // D52-X17 (#11261, boards PaymentLateAfterFailure, DeskPaymentLateAfterFailure) — a payment that arrived after a refusal is kept («Зарахувати», cell 3) or returned («Повернути», cell 1); any other owed payment keeps one key.
    private static PaymentDto LateSettled() => Owed() with { RefundReason = "payment.late_settlement_after_failure" };

    private IReadOnlyList<FlowOS.Web.Components.DockKey> DockKeys() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!;

    [Fact]
    public void ALateSettlement_HasBothKeys_AndTheLineThatSaysWhatEachDoes()
    {
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), LateSettled());

        Assert.Equal(2, DockKeys().Count);
        Assert.Equal("Credit it", DockKeys()[1].Label);
        Assert.Single(cut.FindAll("[data-testid=refund-sheet-late-note]"));
    }

    [Fact]
    public void AnOrdinaryOwedPayment_HasOnlyTheRefundKey_AndNoLateNote()
    {
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), Owed());

        Assert.Single(DockKeys());
        Assert.Empty(cut.FindAll("[data-testid=refund-sheet-late-note]"));
    }

    [Fact]
    public async Task PressingCredit_KeepsThePayment_NotRefundsIt_AndTellsTheOwner()
    {
        var credited = false;
        var payment = LateSettled();
        var client = Substitute.For<IHostPaymentClient>();
        Services.AddScoped(_ => client);
        var cut = Render<RefundSheet>(p => p
            .Add(c => c.Payment, payment).Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnSettled, () => { }).Add(c => c.OnCredited, () => credited = true).Add(c => c.OnClose, () => { }));

        await cut.InvokeAsync(() => DockKeys()[1].OnClick.InvokeAsync());

        await client.Received(1).CreditLateSettlementAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>());
        await client.DidNotReceiveWithAnyArgs().SettleRefundAsync(default, default, default, default!, default!, default);
        Assert.True(credited);
    }

    [Fact]
    public async Task ARefusedCredit_IsShownInTheSheet_AndTheKeyStays()
    {
        var payment = LateSettled();
        var client = Substitute.For<IHostPaymentClient>();
        client.CreditLateSettlementAsync(TenantGuid, payment.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("payment.credit_needs_live_booking")));
        var cut = RenderSheet(client, payment);

        await cut.InvokeAsync(() => DockKeys()[1].OnClick.InvokeAsync());

        Assert.Contains("refund", cut.Find("[data-testid=refund-sheet-notice]").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, DockKeys().Count);
    }

    [Fact]
    public void AnOrdinaryCharge_ShowsNoTerminalNote()
    {
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), Owed() with { Provider = "LiqPay" });

        Assert.Empty(cut.FindAll("[data-testid=refund-sheet-terminal-note]"));
    }

    [Fact]
    public void ShowsTheAmountAndWhoItIsFor()
    {
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), Owed());

        Assert.Contains("Ірина Мороз · Мобільність", cut.Markup);
        Assert.Contains("250", cut.Find(".rs-amount").TextContent);
    }

    // #11682 — a payment partly returned earlier offers what is still owed, not its whole amount: the press returns the remainder, and the sheet must say the same number.
    [Fact]
    public void APaymentPartlyReturnedEarlier_ShowsOnlyWhatIsStillOwed()
    {
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), Owed() with { ReturnedKopecks = 10000 });

        var amount = cut.Find(".rs-amount").TextContent;
        Assert.Contains("150", amount);
        Assert.DoesNotContain("250", amount);
    }

    [Fact]
    public async Task Confirm_AsksTheProviderForTheFullAmount_ThenRaisesOnSettled()
    {
        var settled = false;
        var payment = Owed();
        var client = Substitute.For<IHostPaymentClient>();
        client.SettleRefundAsync(TenantGuid, payment.Id, null, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new HostSettleRefund(HostSettleRefundResult.Confirmed, 25000));
        var cut = RenderSheet(client, payment, () => settled = true);

        await cut.InvokeAsync(PressRefundKeyAsync);

        await client.Received(1).SettleRefundAsync(TenantGuid, payment.Id, null, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.True(settled);
    }

    [Fact]
    public async Task InsufficientFunds_NamesTheCause_AndTheButtonRemainsAsRetry()
    {
        var client = Substitute.For<IHostPaymentClient>();
        client.SettleRefundAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new HostSettleRefund(HostSettleRefundResult.RejectedInsufficientFunds, 25000));
        var cut = RenderSheet(client, Owed(), () => { });

        await cut.InvokeAsync(PressRefundKeyAsync);

        Assert.Equal(AdminText.Get("Payments.RefundRejectedInsufficientFunds"), cut.Find("[data-testid=refund-sheet-notice]").TextContent.Trim());
        Assert.Equal(AdminText.Get("Payments.RefundSheet.Retry"), RefundKeyLabel());
    }

    [Fact]
    public async Task Refusal_IsShownInTheSheet_TheButtonRemainsAsRetry_AndOnSettledIsNotRaised()
    {
        var settled = false;
        var client = Substitute.For<IHostPaymentClient>();
        client.SettleRefundAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new HostSettleRefund(HostSettleRefundResult.Rejected, 25000));
        var cut = RenderSheet(client, Owed(), () => settled = true);

        await cut.InvokeAsync(PressRefundKeyAsync);

        Assert.Equal(AdminText.Get("Payments.RefundRejected"), cut.Find("[data-testid=refund-sheet-notice]").TextContent.Trim());
        Assert.Equal(AdminText.Get("Payments.RefundSheet.Retry"), RefundKeyLabel());
        Assert.False(settled);
    }

    [Fact]
    public async Task DomainRefusal_IsLocalisedInTheSheet()
    {
        var client = Substitute.For<IHostPaymentClient>();
        client.SettleRefundAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<HostSettleRefund>(_ => throw new InvalidOperationException("payment.refund_requires_refund_owed"));
        var cut = RenderSheet(client, Owed());

        await cut.InvokeAsync(PressRefundKeyAsync);

        Assert.NotEmpty(cut.Find("[data-testid=refund-sheet-notice]").TextContent.Trim());
        Assert.DoesNotContain("payment.refund_requires_refund_owed", cut.Markup);
    }

    // #11670 — the amount the toast names is what went back on this press (100 ₴ here), not the payment's own 250 ₴: a part was returned earlier.
    [Theory]
    [InlineData(HostSettleRefundResult.ConfirmedInCash, "Payments.RefundDoneCash")]
    [InlineData(HostSettleRefundResult.ConfirmedSameWayCashOff, "Payments.RefundDoneSameWayCashOff")]
    [InlineData(HostSettleRefundResult.ConfirmedSameWayPartial, "Payments.RefundDoneSameWayPart")]
    public async Task ConfirmedByTheChosenWayOrItsFallback_ToastsWhichWayTheMoneyWent_ThenRaisesOnSettled(HostSettleRefundResult result, string toastKey)
    {
        var settled = false;
        var client = Substitute.For<IHostPaymentClient>();
        client.SettleRefundAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new HostSettleRefund(result, 10000));
        var cut = RenderSheet(client, Owed(), () => settled = true);
        var notices = Services.GetRequiredService<FlowOS.Web.Components.ShellNotices>();

        await cut.InvokeAsync(PressRefundKeyAsync);

        Assert.True(settled);
        Assert.Equal(string.Format(AdminText.Get(toastKey), FlowOS.Web.Payments.AdminMoneyDisplay.Format(10000)), notices.Toast!.Text);
    }
}
