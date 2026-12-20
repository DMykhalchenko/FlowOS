using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2434 — PaymentDetail replaces the bespoke Accept dialog: «Прийняти» lives on the contextual nav-dock
// (ShellDockState) and is enabled only once a payment method is chosen in the sheet body.
public sealed class PaymentDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    // One fixed instant for the dates this class builds (time-and-clocks.md); the older tests below still read the clock.
    private static readonly DateTimeOffset Anchor = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private IRenderedComponent<PaymentDetail> RenderDetail(
        FakePaymentClient paymentClient, Action? onAccepted = null, Action? onClose = null,
        PaymentFeedItem? item = null, Action? onSettled = null, Action<PaymentDto>? onLiveStatusChanged = null)
    {
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);

        return Render<PaymentDetail>(p => p
            .Add(c => c.Payment, item ?? Item())
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnAccepted, () => onAccepted?.Invoke())
            .Add(c => c.OnSettled, () => onSettled?.Invoke())
            .Add(c => c.OnLiveStatusChanged, (PaymentDto fresh) => onLiveStatusChanged?.Invoke(fresh))
            .Add(c => c.OnClose, () => onClose?.Invoke()));
    }

    // #6142 — the contact-reach fetch reads the viewer off a cascaded AuthenticationState
    // (ResolveViewerAsync); RenderDetail above renders with none, which is itself the covered "no
    // viewer → no fetch" path (every test above never touches FakePaymentClient.GetAsync at all).
    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, PlatformActorId Viewer) RenderDetailWithViewer(
        FakePaymentClient paymentClient, PaymentFeedItem? item = null)
    {
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);
        var viewerId = PlatformActorId.New();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, viewerId.Value.ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PaymentDetail>(p => p
                .Add(c => c.Payment, item ?? Item())
                .Add(c => c.TenantId, TenantGuid)));

        return (cut, viewerId);
    }

    [Fact]
    public void RendersClientContext_AmountFocus_AndDescription()
    {
        var cut = RenderDetail(new FakePaymentClient());

        // Boards PaymentDetail / DeskPaymentDetail (D52-D1, layer 4f of #10828): the payer's initials and name, ONE state under the name, the amount with ONE outlined state on its line, «За що» as a row.
        Assert.Equal("DK", cut.Find(".pd-av").TextContent.Trim());
        Assert.Equal("Daria Koval", cut.Find("h2.pd-name").TextContent.Trim());
        Assert.Equal(AdminText.Get("Payments.Head.Pending"), cut.Find(".pd-head-sub").TextContent.Trim());
        Assert.Contains("150", cut.Find(".pd-amount-n").TextContent);
        Assert.Equal("Vinyasa drop-in", RowValue(cut, "Payments.SubjectLabel"));
        Assert.Equal(3, cut.FindAll(".pd-opt").Count);
        Assert.Empty(cut.FindAll(".pd-hero"));
    }

    // #12434 — the boards write the large figure without «,00» («350 ₴»); the kopecks stay when there are some.
    [Theory]
    [InlineData(35000, "350 ₴")]
    [InlineData(35050, "350,50 ₴")]
    public void TheLargeFigure_DropsOnlyAnEmptyKopeckPart(long kopecks, string expected)
    {
        var item = Item();

        var cut = RenderDetail(new FakePaymentClient(), item: item with { Payment = item.Payment with { AmountKopecks = kopecks } });

        Assert.Equal(expected, cut.Find(".pd-amount-n").TextContent.Replace('\u00a0', ' '));
    }

    // #12434 — at 1440 the side panel's line is 252 px: the figure wrapped before «₴» beside «не підтверджено». A component test cannot lay it out; the measured half is a live probe at 1440 / 1024 / 390.
    [Fact]
    public void TheLargeFigure_NeverBreaks_TheStateWrapsUnderItInstead()
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "PaymentDetail.razor.css"));

        Assert.Matches(@"\.pd-amount-n\s*\{[^}]*white-space:\s*nowrap", css);
        Assert.Matches(@"\.pd-amount\s*\{[^}]*flex-wrap:\s*wrap", css);
    }

    // #12461 — the boards caption the owed row «Потрібно повернути», without «з» (owner 09.12): with it the last letter wrapped alone in the 1440 side panel.
    [Fact]
    public void TheOwedRowsCaption_IsTheBoardsOwn()
    {
        var resx = System.Xml.Linq.XDocument.Load(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "AdminResource.uk.resx"));

        Assert.Equal("Потрібно повернути", resx.Root!.Elements("data").Single(d => (string?)d.Attribute("name") == "Payments.RefundOwedOn").Element("value")!.Value);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln"))) dir = dir.Parent;
        return dir!.FullName;
    }

    [Fact]
    public void TheStateIsOnTheAmountLine_NotAnotherBadgeRowBelowTheFacts()
    {
        var cut = RenderDetail(new FakePaymentClient());

        var badge = Assert.Single(cut.FindAll(".pd-badge"));
        Assert.Contains("pd-amount", badge.ParentElement!.ClassList);
        Assert.Empty(cut.FindAll(".pd-badges"));
    }

    // «Як отримано» is the accept's input, and on the board it is a caption over three plain rows: the dot, the way, nothing under it.
    [Fact]
    public void PendingMethodRows_AreADotAndTheWay_UnderTheCaption()
    {
        var cut = RenderDetail(new FakePaymentClient());

        Assert.Equal(AdminText.Get("Payments.ReceivedHow"), cut.Find(".pd-methods-cap").TextContent.Trim());
        Assert.Equal(
            [AdminText.Get("Payments.MethodCash"), AdminText.Get("Payments.MethodPos"), AdminText.Get("Payments.MethodOnline")],
            cut.FindAll(".pd-opt .pd-opt-label").Select(l => l.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".pd-opt-sub"));
    }

    [Fact]
    public void PendingOnline_NamesTheRailUnderTheName_AndPutsTheWayAfterCreated()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: PendingOnlineItem("Monobank"));

        Assert.Equal(string.Format(AdminText.Get("Payments.Head.PendingOnline"), "monobank"), cut.Find(".pd-head-sub").TextContent.Trim());
        Assert.Equal(
            [AdminText.Get("Payments.SubjectLabel"), AdminText.Get("Payments.CreatedOn"), AdminText.Get("Payments.MethodLabel")],
            RowLabels(cut));
    }

    [Fact]
    public void ContactResolved_DrawsTheCaptionBeforeTheGlyphs()
    {
        var view = new HostPaymentView(
            Guid.NewGuid(), "order-1", 15000, "Vinyasa drop-in", "Pending", "Daria Koval",
            Anchor, null, null, null, null, null, "Charge", null,
            ClientId: Guid.NewGuid(), ClientPhone: "+380501112233", ClientEmail: null);
        var (cut, _) = RenderDetailWithViewer(new FakePaymentClient(contactView: view));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-reach-btn")));
        Assert.Equal(AdminText.Get("Payments.Reach"), cut.Find(".pd-reach .pd-reach-lbl").TextContent.Trim());
    }

    // Board PaymentLateAfterFailure: a payment that arrived after a refusal. Both keys, one line saying what each does, and the record is the failure and the late payment on the same invoice — no «Створено», no owed-back row.
    [Fact]
    public void LateAfterFailure_IsDrawnAsItsBoard()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: LateAfterFailureItem());

        Assert.Equal(AdminText.Get("Payments.Head.LateAfterFailure"), cut.Find(".pd-head-sub").TextContent.Trim());
        var badge = Assert.Single(cut.FindAll(".pd-badge"));
        Assert.Contains("pd-badge--owe", badge.ClassList);
        Assert.Equal(AdminText.Get("Payments.Badge.LateAfterFailure"), badge.TextContent.Trim());
        Assert.Equal(
            [AdminText.Get("Payments.SubjectLabel"), AdminText.Get("Payments.MethodLabel"), AdminText.Get("Payments.FailedOn"), AdminText.Get("Payments.CompletedOn")],
            RowLabels(cut));
        var sub = Assert.Single(cut.FindAll(".pd-row-sub"));
        Assert.Equal(AdminText.Get("Payments.SameInvoice"), sub.TextContent.Trim());
        Assert.NotEmpty(cut.FindAll("p.pd-note"));
        var dock = Services.GetRequiredService<ShellDockState>();
        var keys = dock.Current!.Keys!.Where(k => k.IconName == "check").ToList();
        Assert.Equal(2, keys.Count);
        // The board: «Повернути» is the rose key, «Зарахувати» the lit one.
        Assert.Equal(AdminText.Get("Payments.Settle"), Assert.Single(keys, k => k.Kind == DockKeyKind.Destructive).Label);
        Assert.Equal(AdminText.Get("Payments.CreditLate.Key"), Assert.Single(keys, k => k.Kind == DockKeyKind.Primary).Label);
    }

    [Fact]
    public void AnOrdinaryRefundOwed_KeepsTheLitRefundKey()
    {
        RenderDetail(new FakePaymentClient(), item: RefundOwedItem());
        var dock = Services.GetRequiredService<ShellDockState>();

        var key = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.Equal(DockKeyKind.Primary, key.Kind);
    }

    [Fact]
    public void AnOrdinaryRefundOwed_HasNoLateNote_AndKeepsItsOwedRow()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: RefundOwedItem());

        Assert.Empty(cut.FindAll("p.pd-note"));
        Assert.Equal(AdminText.Get("Payments.Head.RefundOwed"), cut.Find(".pd-head-sub").TextContent.Trim());
        Assert.Contains(AdminText.Get("Payments.RefundOwedOn"), RowLabels(cut));
    }

    [Fact]
    public void AcceptKey_IsDisabled_UntilAMethodIsChosen()
    {
        // IconName is asserted rather than Label — the label text is localized, the icon name is not.
        var cut = RenderDetail(new FakePaymentClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary && !k.Enabled);

        cut.Find(".pd-opt").Click();

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task AcceptKey_OnSuccess_CallsAcceptAsync_WithTheChosenMethod_ThenRaisesOnAccepted()
    {
        var accepted = false;
        var paymentClient = new FakePaymentClient();
        var cut = RenderDetail(paymentClient, onAccepted: () => accepted = true);

        cut.FindAll(".pd-opt")[1].Click(); // pos
        var dock = Services.GetRequiredService<ShellDockState>();
        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());

        Assert.True(paymentClient.AcceptCalled);
        Assert.Equal(TenantGuid, paymentClient.LastTenantId);
        Assert.Equal("pos", paymentClient.LastMethod);
        Assert.True(accepted);
    }

    [Fact]
    public async Task AcceptKey_WhenClientThrows_ShowsLocalizedError_AndDoesNotRaiseOnAccepted()
    {
        var accepted = false;
        var paymentClient = new FakePaymentClient(
            acceptException: new InvalidOperationException("payments.already_accepted"));
        var cut = RenderDetail(paymentClient, onAccepted: () => accepted = true);

        cut.Find(".pd-opt").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.False(accepted);
        // The key is back (not stuck disabled) so a transient failure can be retried.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    // #3444 — the settle action reaches RefundPaymentHandler from a real screen for the first time; before
    // this, RefundPaymentHandler had zero production callers.
    [Fact]
    public void RefundOwedRow_ShowsSettleKey_EnabledImmediately()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: RefundOwedItem());
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary && k.Enabled);
        Assert.NotEmpty(cut.FindAll(".pd-row")); // the refund-owed-on record row
    }

    [Fact]
    public async Task SettleKey_OnConfirmedSuccess_CallsSettleRefundAsync_ThenRaisesOnSettled()
    {
        var settled = false;
        var paymentClient = new FakePaymentClient();
        var cut = RenderDetail(paymentClient, item: RefundOwedItem(), onSettled: () => settled = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        Assert.True(paymentClient.SettleRefundCalled);
        Assert.Equal(TenantGuid, paymentClient.LastTenantId);
        Assert.True(settled);
    }

    // #11670 (board PaymentsRefundCash) — the toast names what went back on this press, not the payment's own 150 ₴: 100 ₴ of it was returned earlier.
    [Fact]
    public async Task SettleKey_ReturningTheRestInCash_ToastsTheAmountReturnedNow()
    {
        var paymentClient = new FakePaymentClient(settleResult: HostSettleRefundResult.ConfirmedInCash, returnedKopecks: 5000);
        var cut = RenderDetail(paymentClient, item: RefundOwedItem());
        var notices = Services.GetRequiredService<ShellNotices>();

        var settleKey = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        Assert.Equal(string.Format(AdminText.Get("Payments.RefundDoneCash"), AdminMoneyDisplay.Format(5000)), notices.Toast!.Text);
    }

    // #10937 M5 (board PaymentDetailTerminal) — «Повернути» of a Tap-to-Phone charge starts the refund through the terminal, never the provider API.
    [Fact]
    public async Task SettleKey_OnATerminalCharge_StartsTheTerminalRefund_NotTheProviderRefund()
    {
        var settled = false;
        var paymentClient = new FakePaymentClient();
        var cut = RenderDetail(paymentClient, item: With(RefundOwedItem(), p => p with { Provider = "MonobankTerminal" }), onSettled: () => settled = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        Assert.True(paymentClient.TerminalRefundStarted);
        Assert.False(paymentClient.SettleRefundCalled);
        Assert.True(settled);
    }

    // #11619 — a row meant for the terminal but accepted by hand was never charged there.
    [Fact]
    public async Task SettleKey_OnATerminalRowAcceptedByHand_RecordsTheReturn_NotTheTerminalRefund()
    {
        var paymentClient = new FakePaymentClient();
        var cut = RenderDetail(paymentClient, item: With(RefundOwedItem(), p => p with { Provider = "MonobankTerminal", AcceptedAt = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero), AcceptedMethod = "cash" }));

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        Assert.True(paymentClient.SettleRefundCalled);
        Assert.False(paymentClient.TerminalRefundStarted);
    }

    [Fact]
    public async Task SettleKey_WhenClientThrows_ShowsLocalizedError_AndDoesNotRaiseOnSettled()
    {
        var settled = false;
        var paymentClient = new FakePaymentClient(
            refundException: new InvalidOperationException("payment.refund_requires_completed"));
        var cut = RenderDetail(paymentClient, item: RefundOwedItem(), onSettled: () => settled = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.False(settled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    // #3419, DEC-069-A ruling #6 — a timeout/ambiguous provider response must never render as success or
    // failure: the key stays enabled (a host may retry) and OnSettled is NOT raised, since the row is
    // still RefundOwed, not Refunded.
    [Fact]
    public async Task SettleKey_OnAwaitingVerification_ShowsNeutralNotice_AndDoesNotRaiseOnSettled()
    {
        var settled = false;
        var paymentClient = new FakePaymentClient(settleResult: HostSettleRefundResult.AwaitingVerification);
        var cut = RenderDetail(paymentClient, item: RefundOwedItem(), onSettled: () => settled = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.DoesNotContain("flow-inline-message-error", cut.Markup));
        Assert.False(settled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    [Fact]
    public async Task SettleKey_OnRejected_ShowsLocalizedNotice_AndDoesNotRaiseOnSettled()
    {
        var settled = false;
        var paymentClient = new FakePaymentClient(settleResult: HostSettleRefundResult.Rejected);
        var cut = RenderDetail(paymentClient, item: RefundOwedItem(), onSettled: () => settled = true);

        var dock = Services.GetRequiredService<ShellDockState>();
        var settleKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => settleKey.OnClick.InvokeAsync());

        Assert.False(settled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    // #5388 — an online (Monobank/LiqPay) payment settles via MarkCompleted*, never Accept, so its record
    // row must key off CompletedAt, not AcceptedAt — before this fix the settled sheet rendered nothing.
    // #6317 — and the record names how it was paid (the rail, since no host recorded a method) and when
    // the payment was created, not only when it settled.
    [Fact]
    public void SettledOnlinePayment_ShowsMethodCreatedAndCompletedRows()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: CompletedOnlineItem());

        Assert.Equal(
            [AdminText.Get("Payments.SubjectLabel"), AdminText.Get("Payments.MethodLabel"), AdminText.Get("Payments.CreatedOn"), AdminText.Get("Payments.CompletedOn")],
            RowLabels(cut));
        Assert.Equal(AdminText.Get("Payments.MethodMonobank"), RowValue(cut, "Payments.MethodLabel"));
    }

    [Fact]
    public void AcceptedPayment_ShowsTheHostRecordedMethod_NotTheRail()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: With(CompletedOnlineItem(), p => p with
        {
            Status = "Accepted",
            CompletedAt = null,
            AcceptedAt = DateTimeOffset.UtcNow,
            AcceptedMethod = "cash",
        }));

        Assert.Equal(AdminText.Get("Payments.MethodCash"), RowValue(cut, "Payments.MethodLabel"));
        Assert.Contains(AdminText.Get("Payments.AcceptedOn"), RowLabels(cut));
    }

    [Fact]
    public void UnrecognisedMethod_AndNoRail_OmitsTheMethodRow()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: With(CompletedOnlineItem(), p => p with
        {
            Status = "Accepted",
            AcceptedAt = DateTimeOffset.UtcNow,
            AcceptedMethod = "reschedule-credit",
            Provider = null,
        }));

        Assert.DoesNotContain(AdminText.Get("Payments.MethodLabel"), RowLabels(cut));
        Assert.DoesNotContain("reschedule-credit", cut.Markup);
    }

    // Before #6317 a failed checkout opened onto the hero and an empty pane.
    [Fact]
    public void FailedPayment_ShowsFailedRow()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: With(CompletedOnlineItem(), p => p with
        {
            Status = "Failed",
            CompletedAt = null,
            FailedAt = DateTimeOffset.UtcNow,
        }));

        Assert.Contains(AdminText.Get("Payments.FailedOn"), RowLabels(cut));
    }

    [Fact]
    public void RefundedPayment_ShowsItsReason_UnderTheRefundedRow()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: With(CompletedOnlineItem(), p => p with
        {
            Status = "Refunded",
            RefundOwedAt = DateTimeOffset.UtcNow.AddHours(-1),
            RefundedAt = DateTimeOffset.UtcNow,
            RefundReason = "host_settled",
        }));

        var sub = Assert.Single(cut.FindAll(".pd-row-sub"));
        Assert.Equal(AdminText.Get("Payments.RefundReason.HostSettled"), sub.TextContent.Trim());
        Assert.StartsWith(AdminText.Get("Payments.RefundedOn"), sub.ParentElement!.TextContent.Trim());
    }

    [Fact]
    public void RefundOwedPayment_ShowsItsReason_UnderTheOwedRow()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: RefundOwedItem());

        var sub = Assert.Single(cut.FindAll(".pd-row-sub"));
        Assert.Equal(AdminText.Get("Payments.RefundReason.BookingCancelled"), sub.TextContent.Trim());
    }

    [Fact]
    public void UnrecognisedRefundReason_IsOmitted_NeverPrintedRaw()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: With(RefundOwedItem(), p => p with
        {
            RefundReason = "support ticket 4411: client asked",
        }));

        Assert.Empty(cut.FindAll(".pd-row-sub"));
        Assert.DoesNotContain("support ticket", cut.Markup);
    }

    // A new RefundOwedReason without a label would silently drop off this sheet — the omission rule above
    // is for free text, not for a code the domain itself writes.
    [Fact]
    public void EveryDomainRefundReason_HasALabel()
    {
        Assert.All(
            [.. RefundOwedReason.All, RefundOwedReason.ReversedByProvider],
            code => Assert.NotNull(PaymentRecordFormatter.RefundReason(code)));
    }

    [Fact]
    public void Dispose_ExitsTheDock()
    {
        var cut = RenderDetail(new FakePaymentClient());
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);

        cut.Instance.Dispose();

        Assert.False(dock.ContextActive);
    }

    // #6436 — a checkout in flight (pending on an online rail) settles by the provider's callback: the sheet
    // waits, draws monobank's invoice again as a QR, and offers no manual accept.
    [Fact]
    public void PendingMonobankPayment_ShowsWaitingAndQr_AndNoManualAccept()
    {
        var item = PendingOnlineItem("Monobank");
        var view = new HostPaymentView(
            item.Payment.Id, "order-1", 40000, "Checkout", "Pending", "Daria Koval",
            DateTimeOffset.UtcNow, null, null, null, null, null, "Charge", null,
            Provider: "Monobank", MonobankPageUrl: "https://pay.monobank.ua/p/abc123");
        var (cut, _) = RenderDetailWithViewer(new FakePaymentClient(contactView: view), item);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".flow-qr-code")));
        Assert.Contains(AdminText.Get("Payments.AwaitingOnline"), cut.Find(".pd-wait").TextContent);
        Assert.Empty(cut.FindAll(".pd-opt"));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "back-arrow");
    }

    // LiqPay's handoff is a signed form POST, not an address — the same waiting state, no QR.
    [Fact]
    public void PendingLiqPayPayment_ShowsWaiting_WithoutQr_AndNoManualAccept()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: PendingOnlineItem("LiqPay"));

        Assert.NotNull(cut.Find(".pd-wait"));
        Assert.Empty(cut.FindAll(".flow-qr-code"));
        Assert.Empty(cut.FindAll(".pd-opt"));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
    }

    // The control: the terminal rail is not online, so a pending terminal charge keeps the manual accept.
    [Fact]
    public void PendingTerminalPayment_KeepsTheManualAccept()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: PendingOnlineItem("PrivatBankTerminal"));

        Assert.Empty(cut.FindAll(".pd-wait"));
        Assert.Equal(3, cut.FindAll(".pd-opt").Count);
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
    }

    // #6442, owner ruling 2026-09-28 — the secondary manual-accept escape: collapsed by default, so it
    // never competes with the waiting line as a second primary path.
    [Fact]
    public void PendingOnlinePayment_ShowsCollapsedManualAcceptDisclosure_AndNoAcceptKey()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: PendingOnlineItem("LiqPay"));

        var disclosure = cut.Find(".pd-disclose");
        Assert.Equal("false", disclosure.GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll(".pd-manual"));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
    }

    [Fact]
    public void PendingOnlinePayment_OpeningDisclosure_ShowsWarningAndTwoMethods_ExcludingOnline()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: PendingOnlineItem("LiqPay"));

        cut.Find(".pd-disclose").Click();

        Assert.Equal("true", cut.Find(".pd-disclose").GetAttribute("aria-expanded"));
        Assert.NotNull(cut.Find(".pd-manual-warning"));
        Assert.Equal(2, cut.FindAll(".pd-opt").Count);
        Assert.DoesNotContain(AdminText.Get("Payments.MethodOnline"), cut.Find(".pd-manual").TextContent);
        // Opened, but no method chosen yet: same "disabled key present, not absent" shape as the
        // ordinary pending row's own Confirm key before a method is picked.
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check" && !k.Enabled);
    }

    [Fact]
    public async Task PendingOnlinePayment_ManualAccept_MethodChosen_EnablesAcceptKey_AndCallsAcceptAsync()
    {
        var accepted = false;
        var paymentClient = new FakePaymentClient();
        var cut = RenderDetail(paymentClient, onAccepted: () => accepted = true, item: PendingOnlineItem("LiqPay"));

        cut.Find(".pd-disclose").Click();
        cut.FindAll(".pd-opt")[1].Click(); // pos — the second of the two escape methods

        var dock = Services.GetRequiredService<ShellDockState>();
        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.True(acceptKey.Enabled);
        await cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());

        Assert.True(paymentClient.AcceptCalled);
        Assert.Equal("pos", paymentClient.LastMethod);
        Assert.True(accepted);
    }

    [Fact]
    public void PendingOnlinePayment_ClosingDisclosure_ClearsChosenMethod_AndRemovesAcceptKey()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: PendingOnlineItem("LiqPay"));

        cut.Find(".pd-disclose").Click();
        cut.FindAll(".pd-opt")[0].Click(); // cash
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");

        cut.Find(".pd-disclose").Click(); // collapse again

        Assert.Empty(cut.FindAll(".pd-manual"));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
    }

    // #6441 — the sheet's own bounded poll. CheckLiveStatusAsync is the internal, directly-invokable tick
    // (InternalsVisibleTo) — these tests drive it themselves rather than waiting on the real PeriodicTimer.
    [Fact]
    public async Task LivePoll_TickWhileStillPending_KeepsPolling_AndDoesNotRaiseTheCallback()
    {
        var item = PendingOnlineItem("LiqPay");
        var paymentClient = new FakePaymentClient();
        paymentClient.StatusSequence.Enqueue(item.Payment); // unchanged — still Pending
        PaymentDto? raised = null;
        var cut = RenderDetail(paymentClient, item: item, onLiveStatusChanged: dto => raised = dto);

        var stop = await cut.InvokeAsync(() => cut.Instance.CheckLiveStatusAsync(item.Payment.Id, CancellationToken.None));

        Assert.False(stop);
        Assert.Null(raised);
        Assert.NotNull(cut.Find(".pd-wait"));
    }

    [Fact]
    public async Task LivePoll_DetectsSettlement_StopsPolling_ResetsTheDock_AndRaisesTheCallback()
    {
        var item = PendingOnlineItem("LiqPay");
        var paymentClient = new FakePaymentClient();
        var settledAt = DateTimeOffset.UtcNow;
        var settled = item.Payment with { Status = "Completed", CompletedAt = settledAt };
        paymentClient.StatusSequence.Enqueue(settled);
        PaymentDto? raised = null;
        var cut = RenderDetail(paymentClient, item: item, onLiveStatusChanged: dto => raised = dto);

        // Open the manual-accept escape first — a settlement arriving while it is open is exactly the
        // double-charge race #6442 documents; the poll must clear it rather than leave a stale accept key.
        cut.Find(".pd-disclose").Click();
        cut.FindAll(".pd-opt")[0].Click(); // cash
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");

        var stop = await cut.InvokeAsync(() => cut.Instance.CheckLiveStatusAsync(item.Payment.Id, CancellationToken.None));

        Assert.True(stop);
        Assert.Equal(settled, raised);
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task LivePoll_TickWhileAcceptInFlight_SkipsRatherThanRacing()
    {
        var item = PendingOnlineItem("LiqPay");
        var paymentClient = new FakePaymentClient { AcceptGate = new TaskCompletionSource<bool>() };
        PaymentDto? raised = null;
        var cut = RenderDetail(paymentClient, item: item, onLiveStatusChanged: dto => raised = dto);

        cut.Find(".pd-disclose").Click();
        cut.FindAll(".pd-opt")[0].Click();
        var acceptKey = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
        var acceptTask = cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.True(paymentClient.AcceptCalled)); // _busy is now true, held open by the gate

        var stop = await cut.InvokeAsync(() => cut.Instance.CheckLiveStatusAsync(item.Payment.Id, CancellationToken.None));

        Assert.False(stop); // _busy was set — the tick skipped rather than acting mid-accept
        Assert.Null(raised);
        Assert.Equal(0, paymentClient.GetStatusCallCount); // never even called GetStatusAsync while busy

        paymentClient.AcceptGate.SetResult(true);
        await acceptTask;
    }

    // #6142 — contact reach, resolved by PaymentDetail's own fetch (never the feed row's, #5698).
    [Fact]
    public void ContactResolved_ShowsCallMailAndCrmLink()
    {
        var clientId = Guid.NewGuid();
        var view = new HostPaymentView(
            Guid.NewGuid(), "order-1", 15000, "Vinyasa drop-in", "Pending", "Daria Koval",
            DateTimeOffset.UtcNow, null, null, null, null, null, "Charge", null,
            ClientId: clientId, ClientPhone: "+380501112233", ClientEmail: "daria@example.com");
        var (cut, viewer) = RenderDetailWithViewer(new FakePaymentClient(contactView: view));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-reach-btn")));
        var links = cut.FindAll(".pd-reach-btn");
        Assert.Equal(3, links.Count);
        Assert.Equal("tel:+380501112233", links[0].GetAttribute("href"));
        Assert.Equal("mailto:daria@example.com", links[1].GetAttribute("href"));
        Assert.Equal($"/admin/crm/{clientId}", links[2].GetAttribute("href"));
    }

    [Fact]
    public void ContactResolved_WithNoEmail_OmitsMailGlyphOnly()
    {
        var clientId = Guid.NewGuid();
        var view = new HostPaymentView(
            Guid.NewGuid(), "order-1", 15000, "Vinyasa drop-in", "Pending", "Daria Koval",
            DateTimeOffset.UtcNow, null, null, null, null, null, "Charge", null,
            ClientId: clientId, ClientPhone: "+380501112233", ClientEmail: null);
        var (cut, _) = RenderDetailWithViewer(new FakePaymentClient(contactView: view));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-reach-btn")));
        var hrefs = cut.FindAll(".pd-reach-btn").Select(a => a.GetAttribute("href"));
        Assert.DoesNotContain(hrefs, h => h!.StartsWith("mailto:", StringComparison.Ordinal));
        Assert.Contains(hrefs, h => h!.StartsWith("tel:", StringComparison.Ordinal));
        Assert.Contains(hrefs, h => h!.StartsWith("/admin/crm/", StringComparison.Ordinal));
    }

    // Acceptance criteria (#6142) — a payer the sheet's fetch cannot resolve to a CRM record (erased,
    // missing, or a PlatformActor-kind payer) degrades the same way an absent phone/email does: omit,
    // never a broken link.
    [Fact]
    public void ContactUnresolvable_RendersNoReachRowAtAll()
    {
        var paymentClient = new FakePaymentClient(contactView: null);
        var (cut, viewer) = RenderDetailWithViewer(paymentClient);

        cut.WaitForState(() => paymentClient.LastContactViewer is not null); // let the fetch settle
        Assert.Empty(cut.FindAll(".pd-reach"));
        Assert.Equal(viewer, paymentClient.LastContactViewer); // the fetch did run, with the real viewer
    }

    // #6322 — «За що»: the sheet's own fetch names what the payment settled, and the row goes there.
    [Theory]
    [InlineData(PaymentSubjectKind.Class, "/me/event/5d0c3a52-8f1e-4b7a-9d8e-2f3c4b5a6d7e", "Payments.SubjectClass")]
    [InlineData(PaymentSubjectKind.ShopOrder, "/me/feed?group=orders&item=5d0c3a52-8f1e-4b7a-9d8e-2f3c4b5a6d7e", "Payments.SubjectShopOrder")]
    [InlineData(PaymentSubjectKind.Membership, "/me/feed?group=memberships&item=5d0c3a52-8f1e-4b7a-9d8e-2f3c4b5a6d7e", "Payments.SubjectMembership")]
    public void SubjectResolved_RendersForWhatRow_LinkingToItsSurface(PaymentSubjectKind kind, string href, string labelKey)
    {
        var view = new HostPaymentView(
            Guid.NewGuid(), "order-1", 15000, "Vinyasa drop-in", "Pending", "Daria Koval",
            DateTimeOffset.UtcNow, null, null, null, null, null, "Charge", null,
            Subject: new PaymentSubjectLink(kind, href));
        var (cut, _) = RenderDetailWithViewer(new FakePaymentClient(contactView: view));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("a.pd-row--link")));
        var row = cut.Find("a.pd-row--link");
        Assert.Equal(href, row.GetAttribute("href"));
        Assert.Equal(AdminText.Get("Payments.SubjectLabel"), row.QuerySelector(".pd-row-tx")!.TextContent.Trim());
        // The board writes what was paid for («Хатха-йога · …»), not the kind of thing: the payment's own description is the value, the kind is the fallback and the link's name.
        Assert.Equal("Vinyasa drop-in", row.QuerySelector(".pd-row-rt")!.TextContent.Trim());
        Assert.Equal(string.Format(AdminText.Get("Payments.OpenSubject"), AdminText.Get(labelKey)), row.GetAttribute("aria-label"));
        // The first record row: what it was for, before how and when.
        Assert.True(cut.Find(".pd-rows").FirstElementChild!.ClassList.Contains("pd-row--link"));
        // No reach row came back, and that stays independent of the subject.
        Assert.Empty(cut.FindAll(".pd-reach"));
    }

    // Omit, never a dead link: the fetch resolved the payment but not what it paid for.
    [Fact]
    public void SubjectUnresolvable_RendersNoForWhatRow()
    {
        var view = new HostPaymentView(
            Guid.NewGuid(), "order-1", 15000, "Vinyasa drop-in", "Pending", "Daria Koval",
            DateTimeOffset.UtcNow, null, null, null, null, null, "Charge", null);
        var paymentClient = new FakePaymentClient(contactView: view);
        var (cut, _) = RenderDetailWithViewer(paymentClient);

        cut.WaitForState(() => paymentClient.LastContactViewer is not null);
        Assert.Empty(cut.FindAll("a.pd-row--link"));
        Assert.Empty(cut.FindAll("a[href^='/me/']"));
    }

    private static IReadOnlyList<string> RowLabels(IRenderedComponent<PaymentDetail> cut) =>
        cut.FindAll(".pd-row").Select(r => r.QuerySelector(".pd-row-tx")!.ChildNodes[0].TextContent.Trim()).ToList();

    private static string RowValue(IRenderedComponent<PaymentDetail> cut, string labelKey) =>
        cut.FindAll(".pd-row")
            .Single(r => r.QuerySelector(".pd-row-tx")!.ChildNodes[0].TextContent.Trim() == AdminText.Get(labelKey))
            .QuerySelector(".pd-row-rt")!.TextContent.Trim();

    private static PaymentFeedItem With(PaymentFeedItem item, Func<PaymentDto, PaymentDto> change) =>
        new(change(item.Payment));

    // A monobank payment whose first attempt failed and which then arrived on the same invoice (RefundOwed for exactly this reason): FailedAt and CompletedAt both stand, CompletedAt is also the owed-since moment.
    private static PaymentFeedItem LateAfterFailureItem() => With(RefundOwedItem(), p => p with
    {
        Provider = "Monobank",
        RefundReason = RefundOwedReason.LateSettlementAfterFailure,
        FailedAt = Anchor.AddMinutes(-4),
        CompletedAt = Anchor,
        RefundOwedAt = Anchor,
    });

    // #12414 (boards DeskRefundUnconfirmed*, RefundUnconfirmed*): a refund the provider could not confirm is not «Повернути» again — the payment's own sheet says so and offers the host's two answers.
    private static PaymentDto UnconfirmedAttempt(string provider = "LiqPay") => new(
        Guid.NewGuid(), "order-1:refund", Guid.Empty, 12000, "Vinyasa drop-in", "Pending", Anchor,
        null, null, null, "Daria Koval", null, null, null, null, null, "Refund", provider);

    [Fact]
    public void UnconfirmedRefund_ShowsItsState_AndOffersTheTwoAnswers_NotRefundAgain()
    {
        var cut = RenderDetail(new FakePaymentClient(unconfirmedAttempt: UnconfirmedAttempt()), item: RefundOwedItem());

        Assert.Equal(AdminText.Get("Payments.Head.RefundUnconfirmed"), cut.Find(".pd-head-sub").TextContent.Trim());
        Assert.Equal(AdminText.Get("Payments.Badge.RefundUnconfirmed"), Assert.Single(cut.FindAll(".pd-badge")).TextContent.Trim());
        Assert.Contains("120", cut.Find(".pd-amount-n").TextContent);
        Assert.Contains(AdminText.Get("Payments.UnconfirmedRefund.Attempt"), RowLabels(cut));
        Assert.DoesNotContain(AdminText.Get("Payments.CreatedOn"), RowLabels(cut));
        Assert.Contains("liqpay.ua", cut.Find(".pd-unconfirmed-wide a.urn-link").GetAttribute("href"));
        // The phone body is the sheet board's: title, who, amount, attempt.
        Assert.Equal(AdminText.Get("Payments.UnconfirmedRefund.Title"), cut.Find(".pd-unconfirmed-phone h2").TextContent.Trim());

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
        Assert.Equal(
            [AdminText.Get("Payments.UnconfirmedRefund.KeyNotMade"), AdminText.Get("Payments.UnconfirmedRefund.KeyMade")],
            keys.Select(k => k.Label));
    }

    // The two boards word Tap to Phone differently: the panel's row says it is a terminal, the phone body names the app alone.
    [Fact]
    public void UnconfirmedTapToPhoneRefund_SaysTerminalInThePanel_AndTheAppAloneOnThePhone()
    {
        var cut = RenderDetail(new FakePaymentClient(unconfirmedAttempt: UnconfirmedAttempt("MonobankTerminal")), item: With(RefundOwedItem(), p => p with { Provider = "MonobankTerminal" }));

        Assert.Equal(AdminText.Get("Payments.UnconfirmedRefund.TerminalMethod"), RowValue(cut, "Payments.MethodLabel"));
        Assert.Contains(cut.FindAll(".urb-fact dd"), dd => dd.TextContent.Trim() == AdminText.Get("Payments.RefundSheet.TerminalWay"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnconfirmedRefund_EachKeyResolvesTheAttempt_AndTellsTheOwner(bool refundMade)
    {
        var attempt = UnconfirmedAttempt();
        var client = new FakePaymentClient(unconfirmedAttempt: attempt);
        var settled = 0;
        var closed = 0;
        var cut = RenderDetail(client, item: RefundOwedItem(), onSettled: () => settled++, onClose: () => closed++);
        var label = AdminText.Get(refundMade ? "Payments.UnconfirmedRefund.KeyMade" : "Payments.UnconfirmedRefund.KeyNotMade");

        var key = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Label == label);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.Equal((attempt.Id, refundMade), client.Resolved);
        Assert.False(client.SettleRefundCalled);
        Assert.Equal(refundMade ? 1 : 0, settled);
        Assert.Equal(refundMade ? 0 : 1, closed);
    }

    // Until the attempt is read nobody knows whether money may be moved or the payment kept: neither key can be pressed.
    [Fact]
    public void WhileTheAttemptIsBeingRead_NeitherRefundNorCreditCanBePressed()
    {
        var read = new TaskCompletionSource<PaymentDto?>();
        var cut = RenderDetail(new FakePaymentClient(attemptRead: read.Task), item: LateAfterFailureItem());
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.All(dock.Current!.Keys!.Where(k => k.IconName == "check"), k => Assert.False(k.Enabled));

        read.SetResult(null);

        cut.WaitForAssertion(() => Assert.All(dock.Current!.Keys!.Where(k => k.IconName == "check"), k => Assert.True(k.Enabled)));
        Assert.Equal(2, dock.Current!.Keys!.Count(k => k.IconName == "check"));
    }

    // #12415 (board DeskRefundUnconfirmedTerminalNoAmount) — no sum in UAH from the bank: no «Повернення пройшло».
    [Fact]
    public void UnconfirmedRefundWithNoSumFromTheBank_DoesNotOfferToRecordIt()
    {
        RenderDetail(
            new FakePaymentClient(unconfirmedAttempt: UnconfirmedAttempt("MonobankTerminal") with { RefundAmountUnknown = true }),
            item: With(RefundOwedItem(), p => p with { Provider = "MonobankTerminal" }));

        var key = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!);
        Assert.Equal(AdminText.Get("Payments.UnconfirmedRefund.KeyNotMade"), key.Label);
        Assert.True(key.KeepsFirstCell);
    }

    // #12415 (board DeskRefundUnconfirmedTerminalAmount) — the panel's own rows name both sums.
    [Fact]
    public void UnconfirmedRefundOfAnotherSum_ShowsWhatWasAsked_AndWhatTheBankReturned()
    {
        var cut = RenderDetail(
            new FakePaymentClient(unconfirmedAttempt: UnconfirmedAttempt("MonobankTerminal") with { ReportedRefundKopecks = 100, LeftAfterReportedKopecks = 50 }),
            item: With(RefundOwedItem(), p => p with { Provider = "MonobankTerminal" }));

        Assert.Contains(AdminText.Get("Payments.UnconfirmedRefund.Asked"), RowLabels(cut));
        Assert.Equal(FlowOS.Web.Payments.AdminMoneyDisplay.FormatCompact(100), RowValue(cut, "Payments.UnconfirmedRefund.Reported"));
    }

    [Fact]
    public void ARefundOwedWithNoUnconfirmedAttempt_DrawsNeitherBodyOfIt()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: RefundOwedItem());

        Assert.Empty(cut.FindAll(".pd-unconfirmed-phone"));
        Assert.Empty(cut.FindAll(".urn-link"));
        Assert.True(Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check").Enabled);
    }

    // #6726 — the sheet grammar: the payment's state is ONE outlined badge, at the end of the amount line.
    [Fact]
    public void Pending_ShowsOneWaitBadge_AndTheDescriptionIsTheForWhatRow()
    {
        var cut = RenderDetail(new FakePaymentClient());

        var badge = Assert.Single(cut.FindAll(".pd-badge"));
        Assert.Contains("pd-badge--wait", badge.ClassList);
        Assert.Equal(AdminText.Get("Payments.Badge.Pending"), badge.TextContent.Trim());
        Assert.Equal("Vinyasa drop-in", RowValue(cut, "Payments.SubjectLabel"));
    }

    // Boards: «очікує» wait (dashed), «оплачено» ok, «повернути» owe (rose), the rest term; the head names the same state in its own words.
    [Theory]
    [InlineData("Pending", "wait", "Pending", "Pending")]
    [InlineData("Accepted", "ok", "Completed", "Completed")]
    [InlineData("Completed", "ok", "Completed", "Completed")]
    [InlineData("RefundOwed", "owe", "RefundOwed", "RefundOwed")]
    [InlineData("Failed", "term", "Failed", "Failed")]
    [InlineData("Refunded", "term", "Refunded", "Refunded")]
    [InlineData("Expired", "term", "Expired", "Expired")]
    public void EveryState_ShowsOneBadge_ToneFollowingTheState(string status, string tone, string badgeKey, string headKey)
    {
        var item = new PaymentFeedItem(new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 15000,
            "Vinyasa drop-in", status, Anchor,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge"));
        var cut = RenderDetail(new FakePaymentClient(), item: item);

        var badge = Assert.Single(cut.FindAll(".pd-badge"));
        Assert.Contains($"pd-badge--{tone}", badge.ClassList);
        Assert.Equal(AdminText.Get($"Payments.Badge.{badgeKey}"), badge.TextContent.Trim());
        Assert.Equal(AdminText.Get($"Payments.Head.{headKey}"), cut.Find(".pd-head-sub").TextContent.Trim());
    }

    [Fact]
    public void AnUnknownStatus_DrawsNoBadge_NotTheEnumName()
    {
        var item = new PaymentFeedItem(new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 15000,
            "Vinyasa drop-in", "Disputed", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge"));
        var cut = RenderDetail(new FakePaymentClient(), item: item);

        Assert.Empty(cut.FindAll(".pd-badge"));
        Assert.Empty(cut.FindAll(".pd-head-sub"));
        Assert.DoesNotContain("Disputed", cut.Markup);
    }

    // #6743 — a list that spans studios (the teacher's «Оплати») says whose payment each row is: a «Студія» row in the
    // detail and the studio after the amount on the feed row. A single-studio list carries none — a constant row
    // says nothing.
    [Fact]
    public void OwningStudio_IsAFirstRow_WhenTheListSpansStudios()
    {
        var item = Item() with { OwningStudioName = "Сакура" };
        var cut = RenderDetail(new FakePaymentClient(), item: item);

        var first = cut.Find(".pd-rows .pd-row");
        Assert.Equal(AdminText.Get("Payments.StudioLabel"), first.QuerySelector(".pd-row-tx")!.TextContent.Trim());
        Assert.Equal("Сакура", first.QuerySelector(".pd-row-rt")!.TextContent.Trim());
        Assert.Equal("Сакура", ((FlowOS.Web.Components.Shared.IEventFeedItem)item).Location);
    }

    [Fact]
    public void NoOwningStudio_DrawsNoStudioRow_AndTheRowLocationIsJustTheAmount()
    {
        var item = Item();
        var cut = RenderDetail(new FakePaymentClient(), item: item);

        Assert.DoesNotContain(cut.FindAll(".pd-row-tx"), e => e.TextContent.Trim() == AdminText.Get("Payments.StudioLabel"));
        Assert.Null(((FlowOS.Web.Components.Shared.IEventFeedItem)item).Location);
    }

    [Fact]
    public void Completed_ShowsOneOkBadge()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: CompletedOnlineItem());

        var badge = Assert.Single(cut.FindAll(".pd-badge"));
        Assert.Contains("pd-badge--ok", badge.ClassList);
        Assert.Equal(AdminText.Get("Payments.Badge.Completed"), badge.TextContent.Trim());
    }

    // #11064 — the receipt row (boards PaymentDetailSettledReceipt / …RefundReceipt): a card payment settled through monobank acquiring with the release flag on, and nothing else.
    [Theory]
    [InlineData("Monobank", "Completed", false, true, true)]
    [InlineData("Monobank", "RefundOwed", false, true, true)]
    [InlineData("Monobank", "Refunded", false, true, true)]
    [InlineData("Monobank", "Completed", false, false, false)]
    [InlineData("LiqPay", "Completed", false, true, false)]
    [InlineData("MonobankTerminal", "Completed", false, true, false)]
    [InlineData("Monobank", "Completed", true, true, false)]
    [InlineData("Monobank", "Failed", false, true, false)]
    public void TheReceiptRow_IsForAMonobankCardPayment(string provider, string status, bool acceptedByHand, bool flagOn, bool shown)
    {
        if (flagOn)
            Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.PaymentsProviderReceipt));
        var studio = Guid.NewGuid();
        var item = With(CompletedOnlineItem(), p => p with
        {
            Provider = provider,
            Status = status,
            TenantId = studio,
            CompletedAt = Anchor,
            AcceptedAt = acceptedByHand ? Anchor : null,
        });

        var cut = RenderDetail(new FakePaymentClient(), item: item);

        var links = cut.FindAll("a[data-action='receipt']");
        if (!shown)
        {
            Assert.Empty(links);
            return;
        }

        // The studio is the payment's own, not the one on screen: a teacher's «Оплати» spans studios.
        Assert.Equal($"/payments/receipt/{studio}/{item.Payment.Id}", Assert.Single(links).GetAttribute("href"));
    }

    private static PaymentFeedItem Item() => new(
        new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 15000,
            "Vinyasa drop-in", "Pending", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge"));

    // #5388 — an online charge: Status "Completed", CompletedAt set, AcceptedAt null (Accept is the
    // manual host cash/POS path only).
    private static PaymentFeedItem CompletedOnlineItem() => new(
        new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 35000,
            "Хатха-йога", "Completed", DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow, null, null, "Марта Дорошенко", null, null, null, null, null, "Charge", "Monobank"));

    private static PaymentFeedItem PendingOnlineItem(string provider) => new(
        new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 40000,
            "Checkout", "Pending", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge", provider));

    // #3444 — the one settled state with a next move: the obligation still needs a human to settle it.
    private static PaymentFeedItem RefundOwedItem() => new(
        new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 15000,
            "Vinyasa drop-in", "RefundOwed", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, "booking.cancelled", DateTimeOffset.UtcNow, "Charge"));

    private sealed class FakePaymentClient(
        Exception? acceptException = null, Exception? refundException = null,
        HostSettleRefundResult settleResult = HostSettleRefundResult.Confirmed,
        HostPaymentView? contactView = null, long returnedKopecks = 15000, PaymentDto? unconfirmedAttempt = null, Task<PaymentDto?>? attemptRead = null)
        : IHostPaymentClient
    {
        public (Guid AttemptId, bool RefundMade)? Resolved { get; private set; }

        public Task<PaymentDto?> GetUnconfirmedRefundAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => attemptRead ?? Task.FromResult(unconfirmedAttempt);

        public Task ResolveUnconfirmedRefundAsync(Guid tenantId, Guid attemptId, bool refundMade, string actorId, CancellationToken cancellationToken)
        {
            Resolved = (attemptId, refundMade);
            return Task.CompletedTask;
        }

        // #6424
        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public bool TerminalRefundStarted { get; private set; }

        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(
            Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
        {
            TerminalRefundStarted = true;
            return Task.FromResult(new HostTerminalRefundResult(Guid.NewGuid(), "https://pay.example/deeplink"));
        }

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        public bool AcceptCalled { get; private set; }
        public Guid LastTenantId { get; private set; }
        public string? LastMethod { get; private set; }
        public bool SettleRefundCalled { get; private set; }
        public string? LastRefundReason { get; private set; }
        public PlatformActorId? LastContactViewer { get; private set; }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        // #6142 — PaymentDetail's own by-id fetch, resolved independently of the feed row. `contactView`
        // lets a test simulate what HostPaymentClient's own CRM lookup would have returned.
        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, PlatformActorId viewer, CancellationToken cancellationToken)
        {
            LastContactViewer = viewer;
            return Task.FromResult(contactView);
        }

        // #6441 — the live-poll test's scripted result: each call dequeues the next PaymentDto (or null
        // once exhausted), so a test can simulate "still Pending" then "now Completed" across ticks
        // without waiting on the real PeriodicTimer.
        public Queue<PaymentDto?> StatusSequence { get; } = new();
        public int GetStatusCallCount { get; private set; }

        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
        {
            GetStatusCallCount++;
            return Task.FromResult(StatusSequence.Count > 0 ? StatusSequence.Dequeue() : null);
        }

        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
            Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);


        // #6441 — lets the live-poll-vs-in-flight-accept race test hold AcceptAsync open until it chooses
        // to release it, so the poll tick can land deterministically while _busy is still true.
        public TaskCompletionSource<bool>? AcceptGate { get; set; }

        public async Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
        {
            AcceptCalled = true;
            LastTenantId = tenantId;
            LastMethod = method;
            if (AcceptGate is not null) await AcceptGate.Task;
            if (acceptException is not null) throw acceptException;
            return;
        }
        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostDebtView>>([]);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostCreditView>>([]);



        public Task<Guid> RecordOfflineAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string method, string? clientDisplayName, CancellationToken cancellationToken)
            => Task.FromResult(Guid.NewGuid());

        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
            string providerTransactionReference, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public (Guid OrderId, long AmountKopecks, string Reason, string ActorId)? RecordedRefund { get; private set; }
        public Exception? RecordRefundException { get; set; }

        public Task RecordRefundAsync(
            Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
        {
            if (RecordRefundException is not null)
                throw RecordRefundException;
            RecordedRefund = (orderId, amountKopecks, reason, actorId);
            return Task.CompletedTask;
        }

        public Task RemindAsync(Guid tenantId, string subjectRef, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId requestedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostSettleRefund> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
        {
            SettleRefundCalled = true;
            LastTenantId = tenantId;
            LastRefundReason = reason;
            if (refundException is not null) throw refundException;
            return Task.FromResult(new HostSettleRefund(settleResult, returnedKopecks));
        }
    }
}
