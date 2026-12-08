using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10937 layer 7 (boards RefundUnconfirmed, DeskRefundUnconfirmed) — the sheet of a refund the provider could not confirm: two round keys in the sheet's own dock, the host chooses.
public sealed class UnconfirmedRefundSheetTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly DateTimeOffset Moment = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static PaymentDto Owed(string provider = "LiqPay") => new(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 25000,
        "Мобільність", "RefundOwed", Moment,
        null, null, null, "Ірина Мороз", null, null, null, "booking.cancelled", Moment, "Charge", Provider: provider);

    private static PaymentDto AttemptOf(PaymentDto owed, string provider = "LiqPay") => new(
        Guid.NewGuid(), $"{owed.OrderId}:refund:1", Guid.Empty, 25000,
        "Мобільність", "Pending", Moment.AddDays(-1),
        null, null, null, "Ірина Мороз", null, null, null, null, null, "Refund", Provider: provider);

    private IRenderedComponent<UnconfirmedRefundSheet> RenderSheet(IHostPaymentClient client, PaymentDto owed, PaymentDto attempt, Action? onResolved = null, Action? onReopened = null)
    {
        Services.AddScoped(_ => client);
        return Render<UnconfirmedRefundSheet>(p => p
            .Add(c => c.Payment, owed)
            .Add(c => c.Attempt, attempt)
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnResolved, () => onResolved?.Invoke())
            .Add(c => c.OnReopened, () => onReopened?.Invoke())
            .Add(c => c.OnClose, () => { }));
    }

    private IReadOnlyList<FlowOS.Web.Components.DockKey> Keys() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!;

    [Fact]
    public void TheSheetShowsTheClient_TheAmount_TheAttempt_AndTheLinkToTheCabinet()
    {
        var owed = Owed();
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), owed, AttemptOf(owed));

        Assert.Contains("Ірина Мороз · Мобільність", cut.Markup);
        Assert.Contains("250", cut.Find(".urb-amount").TextContent);
        Assert.NotEmpty(cut.Find("[data-testid=unconfirmed-refund-attempt]").TextContent.Trim());
        var note = cut.Find("[data-testid=unconfirmed-refund-note]");
        Assert.Contains(AdminText.Get("Payments.UnconfirmedRefund.NoteLink"), note.TextContent);
        Assert.Equal("https://www.liqpay.ua/", note.QuerySelector("a")!.GetAttribute("href"));
    }

    [Fact]
    public void ForAMonobankPayment_TheNoteNamesMonobank_NotLiqPay_AndTheLinkIsMonobanks()
    {
        var owed = Owed("Monobank");
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), owed, AttemptOf(owed, "Monobank"));

        var note = cut.Find("[data-testid=unconfirmed-refund-note]");
        Assert.Contains(AdminText.Get("Payments.UnconfirmedRefund.NoteLinkMonobank"), note.TextContent);
        Assert.DoesNotContain("LiqPay", note.TextContent);
        Assert.Equal("https://www.monobank.ua/", note.QuerySelector("a")!.GetAttribute("href"));
    }

    // #12401 (boards RefundUnconfirmedTerminal, DeskRefundUnconfirmedTerminal) — a Tap to Phone refund is monobank's, and its «Спосіб» is the one the refund sheet names.
    [Fact]
    public void ForATapToPhonePayment_TheMethodIsTapToPhone_AndTheNoteAndLinkAreMonobanks()
    {
        var owed = Owed("MonobankTerminal");
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), owed, AttemptOf(owed, "MonobankTerminal"));

        Assert.Contains(cut.FindAll(".urb-fact dd"), dd => dd.TextContent.Trim() == AdminText.Get("Payments.RefundSheet.TerminalWay"));
        var note = cut.Find("[data-testid=unconfirmed-refund-note]");
        Assert.Contains(AdminText.Get("Payments.UnconfirmedRefund.NoteLinkMonobank"), note.TextContent);
        Assert.DoesNotContain("LiqPay", note.TextContent);
        Assert.Equal("https://www.monobank.ua/", note.QuerySelector("a")!.GetAttribute("href"));
    }

    // #12415 (board RefundUnconfirmedTerminalAmount) — both sums are named, and the note says what the key records.
    [Theory]
    [InlineData(5000L, "Payments.UnconfirmedRefund.NoteAmount")]
    [InlineData(0L, "Payments.UnconfirmedRefund.NoteAmountAll")]
    public void WhereTheBankReturnedAnotherSum_BothAreNamed_AndTheNoteSaysWhatIsLeft(long left, string noteKey)
    {
        var owed = Owed("MonobankTerminal");
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), owed, AttemptOf(owed, "MonobankTerminal") with { ReportedRefundKopecks = 20000, LeftAfterReportedKopecks = left });

        Assert.Contains(AdminText.Get("Payments.UnconfirmedRefund.Asked"), cut.Markup);
        Assert.DoesNotContain(cut.FindAll(".urb-fact dt"), dt => dt.TextContent.Trim() == AdminText.Get("Payments.RefundSheet.Amount"));
        Assert.Equal(AdminMoneyDisplay.Format(20000), cut.Find("[data-testid=unconfirmed-refund-reported]").TextContent.Trim());
        var expected = string.Format(
            System.Globalization.CultureInfo.CurrentCulture, AdminText.Get(noteKey),
            AdminText.Get("Payments.UnconfirmedRefund.NoteLinkMonobank"), Unbroken(20000), Unbroken(25000), Unbroken(left));
        Assert.Equal(expected, cut.Find("[data-testid=unconfirmed-refund-note]").TextContent.Trim());
    }

    private static string Unbroken(long kopecks) => AdminMoneyDisplay.Format(kopecks).Replace(' ', '\u00a0');

    // The two keys are the host's choice, in the sheet's dock (D52-K19: cells 1 and 3); there is no button in the body.
    [Fact]
    public void TheDockHasTwoKeys_NotMadeFirst_MadeAsTheMainOne_AndTheBodyHasNoButton()
    {
        var owed = Owed();
        var cut = RenderSheet(Substitute.For<IHostPaymentClient>(), owed, AttemptOf(owed));

        var keys = Keys();
        Assert.Equal(2, keys.Count);
        Assert.Equal(AdminText.Get("Payments.UnconfirmedRefund.KeyNotMade"), keys[0].Label);
        Assert.Equal(AdminText.Get("Payments.UnconfirmedRefund.KeyMade"), keys[1].Label);
        Assert.Equal(FlowOS.Web.Components.DockKeyKind.Primary, keys[1].Kind);
        Assert.Empty(cut.FindAll(".urs-body button"));
    }

    // #12415 (board RefundUnconfirmedTerminalNoAmount): no sum in UAH from the bank, so nothing to record as made.
    [Fact]
    public void WhereTheBankNamedNoSum_OnlyNotMadeIsOffered()
    {
        var owed = Owed();
        RenderSheet(Substitute.For<IHostPaymentClient>(), owed, AttemptOf(owed, "MonobankTerminal") with { RefundAmountUnknown = true });

        var key = Assert.Single(Keys());
        Assert.Equal(AdminText.Get("Payments.UnconfirmedRefund.KeyNotMade"), key.Label);
        Assert.True(key.KeepsFirstCell);
    }

    // «Повернення пройшло» closes the item (the page takes the row off); «Не пройшло» leaves it open as the usual «Повернути» (the page reads its list again) — never the other way round.
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task EachKey_ResolvesTheAttemptWithTheHostsChoice_ThenRaisesTheMatchingCallback(int key, bool refundMade)
    {
        var resolved = false;
        var reopened = false;
        var owed = Owed();
        var attempt = AttemptOf(owed);
        var client = Substitute.For<IHostPaymentClient>();
        var cut = RenderSheet(client, owed, attempt, () => resolved = true, () => reopened = true);

        await cut.InvokeAsync(() => Keys()[key].OnClick.InvokeAsync());

        await client.Received(1).ResolveUnconfirmedRefundAsync(TenantGuid, attempt.Id, refundMade, Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Equal(refundMade, resolved);
        Assert.Equal(!refundMade, reopened);
    }

    [Fact]
    public async Task ADomainRefusal_IsShownInTheSheet_AndOnResolvedIsNotRaised()
    {
        var resolved = false;
        var owed = Owed();
        var client = Substitute.For<IHostPaymentClient>();
        client.ResolveUnconfirmedRefundAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("payment.concurrent_modification"));
        var cut = RenderSheet(client, owed, AttemptOf(owed), () => resolved = true);

        await cut.InvokeAsync(() => Keys()[1].OnClick.InvokeAsync());

        Assert.NotEmpty(cut.Find("[data-testid=unconfirmed-refund-notice]").TextContent.Trim());
        Assert.False(resolved);
    }
}
