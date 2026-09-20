using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2434 — PaymentDetail replaces the bespoke Accept dialog: «Прийняти» lives on the contextual nav-dock
// (ShellDockState) and is enabled only once a payment method is chosen in the sheet body.
public sealed class PaymentDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    private IRenderedComponent<PaymentDetail> RenderDetail(
        FakePaymentClient paymentClient, Action? onAccepted = null, Action? onClose = null,
        PaymentFeedItem? item = null, Action? onSettled = null)
    {
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);

        return Render<PaymentDetail>(p => p
            .Add(c => c.Payment, item ?? Item())
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnAccepted, () => onAccepted?.Invoke())
            .Add(c => c.OnSettled, () => onSettled?.Invoke())
            .Add(c => c.OnClose, () => onClose?.Invoke()));
    }

    [Fact]
    public void RendersClientContext_AmountFocus_AndDescription()
    {
        var cut = RenderDetail(new FakePaymentClient());

        Assert.Equal("Daria Koval", cut.Find(".pd-hero-ctx").TextContent.Trim());
        Assert.Contains("150", cut.Find(".pd-hero-title").TextContent);
        Assert.Equal("Vinyasa drop-in", cut.Find(".pd-hero-sub").TextContent.Trim());
        Assert.Equal(3, cut.FindAll(".pd-opt").Count);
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
    [Fact]
    public void SettledOnlinePayment_ShowsCompletedOnRow()
    {
        var cut = RenderDetail(new FakePaymentClient(), item: CompletedOnlineItem());

        Assert.NotEmpty(cut.FindAll(".pd-row"));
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
            DateTimeOffset.UtcNow, null, null, "Марта Дорошенко", null, null, null, null, null, "Charge"));

    // #3444 — the one settled state with a next move: the obligation still needs a human to settle it.
    private static PaymentFeedItem RefundOwedItem() => new(
        new PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, 15000,
            "Vinyasa drop-in", "RefundOwed", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, "booking.cancelled", DateTimeOffset.UtcNow, "Charge"));

    private sealed class FakePaymentClient(
        Exception? acceptException = null, Exception? refundException = null,
        HostSettleRefundResult settleResult = HostSettleRefundResult.Confirmed)
        : IHostPaymentClient
    {
        public Task<int> CountUnsettledAsync(Guid tenantId, CancellationToken ct) => Task.FromResult(0);

        public bool AcceptCalled { get; private set; }
        public Guid LastTenantId { get; private set; }
        public string? LastMethod { get; private set; }
        public bool SettleRefundCalled { get; private set; }
        public string? LastRefundReason { get; private set; }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<HostPaymentView?>(null);

        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
            Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);


        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
        {
            AcceptCalled = true;
            LastTenantId = tenantId;
            LastMethod = method;
            if (acceptException is not null) throw acceptException;
            return Task.CompletedTask;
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

        public Task<HostSettleRefundResult> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
        {
            SettleRefundCalled = true;
            LastTenantId = tenantId;
            LastRefundReason = reason;
            if (refundException is not null) throw refundException;
            return Task.FromResult(settleResult);
        }
    }
}
