using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6405, DEC-150 follow-up — DebtDetail's own «Записати» key on a PARTIALLY settled order. The domain
// (RecordOfflinePaymentHandler) took a desk settlement past the first under its own :desk:<n> reference
// on the same order since #6396; this is the sheet offering the key that follow-up named, rather than
// the "offers nothing" answer the family law forced before the domain could take it (component-canon
// §6b, docs/ui/components/DebtDetail/spec.md).
public sealed class DebtDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    private IRenderedComponent<DebtDetail> RenderDetail(
        FakeHostPaymentClient paymentClient, DebtFeedItem? item = null,
        Action? onRecorded = null, Action? onClose = null,
        Action? onHidden = null, Action? onCancelled = null, Action? onRemind = null)
    {
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);

        return Render<DebtDetail>(p => p
            .Add(c => c.Debt, item ?? WholeDebtItem())
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnRecorded, () => onRecorded?.Invoke())
            .Add(c => c.OnHidden, () => onHidden?.Invoke())
            .Add(c => c.OnCancelled, () => onCancelled?.Invoke())
            .Add(c => c.OnRemind, () => onRemind?.Invoke())
            .Add(c => c.OnClose, () => onClose?.Invoke()));
    }

    [Fact]
    public void WhollyUnsettled_ShowsNoAlreadySettledRow_AndRecordKeyDisabledUntilMethodChosen()
    {
        var cut = RenderDetail(new FakeHostPaymentClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.DoesNotContain(cut.FindAll(".dd-fact-tx"), f => f.TextContent.Trim() == AdminText.Get("Payments.AlreadySettled"));
        Assert.Equal(3, cut.FindAll(".dd-opt").Count);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary && !k.Enabled);
    }

    // #9386 (board DebtDetail) — the four keys of a debt: «Прибрати» · «Нагадати» · «Скасувати борг» (rose) · the primary payment key.
    [Fact]
    public void TheDock_CarriesTheFourKeysOfTheBoard_WithTheDestructiveOneRose()
    {
        RenderDetail(new FakeHostPaymentClient());
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Contains(keys, k => k.IconName == "visibility_off" && k.Kind == DockKeyKind.Default && k.Enabled);
        Assert.Contains(keys, k => k.IconName == "send" && k.Kind == DockKeyKind.Default && k.Enabled);
        Assert.Contains(keys, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Destructive && k.Enabled);
        Assert.Contains(keys, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary);
    }

    // #9386 — «Нагадати» is offered only where the domain would accept it; the key stays (four keys, as the board draws) but it is not pressable.
    [Fact]
    public void TheRemindKey_IsDisabled_ForADebtThatCannotBeRemindedAbout()
    {
        var item = WholeDebtItem();
        RenderDetail(new FakeHostPaymentClient(), item: item with { Debt = item.Debt with { Remindable = false } });

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Contains(keys, k => k.IconName == "send" && !k.Enabled);
        Assert.Contains(keys, k => k.IconName == "visibility_off" && k.Enabled);
    }

    [Fact]
    public async Task Hide_HidesTheOrder_AndRaisesOnHidden_WithoutCancellingTheDebt()
    {
        var hidden = false;
        var paymentClient = new FakeHostPaymentClient();
        var item = WholeDebtItem();
        var cut = RenderDetail(paymentClient, item: item, onHidden: () => hidden = true);

        var key = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "visibility_off");
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.Equal(item.Debt.OrderId, paymentClient.HiddenOrder);
        Assert.Null(paymentClient.DismissedOrder);
        Assert.True(hidden);
    }

    [Fact]
    public async Task Remind_AsksTheFeed_ItDoesNotRunAReminderOfItsOwn()
    {
        var reminded = false;
        var cut = RenderDetail(new FakeHostPaymentClient(), onRemind: () => reminded = true);

        var key = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "send");
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(reminded);
    }

    // The destructive key only OPENS the confirmation (board DebtCancel); nothing is cancelled until its own key is pressed.
    [Fact]
    public async Task CancelDebt_OpensTheConfirmation_AndCancelsOnlyAfterItsKey()
    {
        var cancelled = false;
        var paymentClient = new FakeHostPaymentClient();
        var item = WholeDebtItem();
        var cut = RenderDetail(paymentClient, item: item, onCancelled: () => cancelled = true);

        var open = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "cancel");
        await cut.InvokeAsync(() => open.OnClick.InvokeAsync());

        Assert.NotEmpty(cut.FindAll(".fcs"));
        Assert.Null(paymentClient.DismissedOrder);
        Assert.False(cancelled);

        var confirm = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "cancel");
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.Equal(item.Debt.OrderId, paymentClient.DismissedOrder);
        Assert.True(cancelled);
    }

    // #9392 — board DebtCancelShopOrder: the sheet of a waiting shop order says the order goes too; any other debt keeps the plain text.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelDebt_SaysTheOrderGoesToo_OnlyForAWaitingShopOrder(bool waiting)
    {
        var item = new DebtFeedItem(WholeDebtItem().Debt with { ShopOrderWaiting = waiting });
        var cut = RenderDetail(new FakeHostPaymentClient(), item: item);

        var open = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "cancel");
        await cut.InvokeAsync(() => open.OnClick.InvokeAsync());

        Assert.Equal(waiting, cut.Markup.Contains("Payments.DebtCancelBodyShopOrder", StringComparison.Ordinal) || cut.Markup.Contains("Замовлення теж скасується", StringComparison.Ordinal) || cut.Markup.Contains("order is cancelled too", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancelDebt_WhenMoneyWasCollected_TheSheetSaysWhy_AndTheDebtStays()
    {
        var cancelled = false;
        var paymentClient = new FakeHostPaymentClient(dismissException: new InvalidOperationException("payment.order_has_settlements"));
        var cut = RenderDetail(paymentClient, onCancelled: () => cancelled = true);

        var open = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "cancel");
        await cut.InvokeAsync(() => open.OnClick.InvokeAsync());
        var confirm = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "cancel");
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.False(cancelled);
        Assert.NotEmpty(cut.FindAll(".fcs .flow-inline-message-error"));
        Assert.DoesNotContain("payment.order_has_settlements", cut.Markup, StringComparison.Ordinal);
    }

    // #12087 (DEC-430, board DebtDetailPartly) — once money is taken «Скасувати борг» gives its place to a NEUTRAL «Списати»; an unpaid order keeps the rose cancel and has no write-off.
    [Fact]
    public void PartiallySettled_OffersANeutralWriteOff_InPlaceOfTheCancel()
    {
        RenderDetail(new FakeHostPaymentClient(), item: PartialDebtItem());
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Contains(keys, k => k.IconName == "hryvnia-off" && k.Kind == DockKeyKind.Default && k.Enabled && k.Label == AdminText.Get("Payments.DebtWriteOff"));
        Assert.DoesNotContain(keys, k => k.IconName == "cancel");
        Assert.Equal(["visibility_off", "send", "hryvnia-off", "check"], keys.Where(k => k.Role != DockRoles.Exit).Select(k => k.IconName));
    }

    [Fact]
    public void WhollyUnsettled_HasNoWriteOff()
    {
        RenderDetail(new FakeHostPaymentClient());

        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "hryvnia-off");
    }

    // Board DebtWriteOff: «Списати» only OPENS the step — what is still owed, of what total, and what stays; nothing is written off until the step's own key «Списати 500 ₴».
    [Fact]
    public async Task WriteOff_OpensItsStep_AndWritesOffOnlyAfterItsKey_ThenTheFeedDropsTheRow()
    {
        var recorded = false;
        var paymentClient = new FakeHostPaymentClient();
        var item = PartialDebtItem();
        var cut = RenderDetail(paymentClient, item: item, onRecorded: () => recorded = true);

        var open = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "hryvnia-off");
        await cut.InvokeAsync(() => open.OnClick.InvokeAsync());

        Assert.Contains(AdminText.Get("Payments.DebtWriteOffTitle"), cut.Find(".fcs-question").TextContent, StringComparison.Ordinal);
        Assert.Contains("500 ₴ more of 900 ₴", cut.Find(".fcs-facts").TextContent, StringComparison.Ordinal);
        Assert.Contains("400 ₴", cut.Find(".fcs-consequences").TextContent, StringComparison.Ordinal);
        Assert.Null(paymentClient.WrittenOffOrder);
        Assert.False(recorded);

        var confirm = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "hryvnia-off");
        Assert.Equal(DockKeyKind.Danger, confirm.Kind);
        Assert.Contains("500 ₴", confirm.Label, StringComparison.Ordinal);
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.Equal(item.Debt.OrderId, paymentClient.WrittenOffOrder);
        Assert.Null(paymentClient.DismissedOrder);
        Assert.False(paymentClient.RecordOfflineCalled);
        Assert.True(recorded);
    }

    // A payment still in flight (DEC-150): the step says why in words and stays; the row stays on the feed.
    [Fact]
    public async Task WriteOff_WhenACheckoutIsStillOpen_TheStepSaysWhy_AndTheRowStays()
    {
        var recorded = false;
        var paymentClient = new FakeHostPaymentClient(writeOffException: new InvalidOperationException("payment.checkout_still_open"));
        var cut = RenderDetail(paymentClient, item: PartialDebtItem(), onRecorded: () => recorded = true);

        var open = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "hryvnia-off");
        await cut.InvokeAsync(() => open.OnClick.InvokeAsync());
        var confirm = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "hryvnia-off");
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.False(recorded);
        Assert.NotEmpty(cut.FindAll(".fcs .flow-inline-message-error"));
        Assert.DoesNotContain("payment.checkout_still_open", cut.Markup, StringComparison.Ordinal);
    }

    // The DoD line: "the partial case offers «Записати» for what is still owed".
    [Fact]
    public void PartiallySettled_ShowsAlreadySettledRow_AndMethodRadiogroup_AndRecordKeyDisabledUntilChosen()
    {
        var cut = RenderDetail(new FakeHostPaymentClient(), item: PartialDebtItem());
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Contains("500", cut.Find(".dd-amount-n").TextContent); // the REMAINDER, not the 900 total
        Assert.Single(cut.FindAll(".dd-fact-tx"), f => f.TextContent.Trim() == AdminText.Get("Payments.AlreadySettled"));
        Assert.Equal(3, cut.FindAll(".dd-opt").Count);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary && !k.Enabled);
    }

    [Fact]
    public void PartiallySettled_MethodChosen_EnablesRecordKey()
    {
        var cut = RenderDetail(new FakeHostPaymentClient(), item: PartialDebtItem());
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.FindAll(".dd-opt")[0].Click(); // cash

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task PartiallySettled_RecordKey_CallsRecordOfflineAsync_WithTheRemainder_ThenRaisesOnRecorded()
    {
        var recorded = false;
        var paymentClient = new FakeHostPaymentClient();
        var item = PartialDebtItem();
        var cut = RenderDetail(paymentClient, item: item, onRecorded: () => recorded = true);

        cut.FindAll(".dd-opt")[1].Click(); // pos
        var dock = Services.GetRequiredService<ShellDockState>();
        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        Assert.True(paymentClient.RecordOfflineCalled);
        Assert.Equal(TenantGuid, paymentClient.LastTenantId);
        Assert.Equal(item.Debt.SubjectRef, paymentClient.LastOrderId);
        // The remainder (500,00), never the order's original total (900,00).
        Assert.Equal(item.Debt.OutstandingKopecks, paymentClient.LastAmountKopecks);
        Assert.Equal("pos", paymentClient.LastMethod);
        Assert.True(recorded);
    }

    // "refused in words (not a code) while a checkout is in flight" — the DoD line, and the exact race
    // a debt row surviving to this sheet at all would mean (#3638 already drops one with an attempt
    // already in flight at load time; this is one starting between load and the click).
    [Fact]
    public async Task PartiallySettled_WhenCheckoutStillOpen_ShowsLocalizedError_NotARawCode_AndKeyStaysRetryable()
    {
        var recorded = false;
        var paymentClient = new FakeHostPaymentClient(recordException: new InvalidOperationException("payment.checkout_still_open"));
        var cut = RenderDetail(paymentClient, item: PartialDebtItem(), onRecorded: () => recorded = true);

        cut.Find(".dd-opt").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("payment.checkout_still_open", cut.Markup);
        Assert.False(recorded);
        // Retryable, not stuck disabled — a transient race must not dead-end the sheet.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    [Fact]
    public async Task PartiallySettled_WhenAmountExceedsOutstanding_ShowsLocalizedError_NotARawCode()
    {
        var paymentClient = new FakeHostPaymentClient(recordException: new InvalidOperationException("payment.amount_exceeds_outstanding"));
        var cut = RenderDetail(paymentClient, item: PartialDebtItem());

        cut.Find(".dd-opt").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("payment.amount_exceeds_outstanding", cut.Markup);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    // The third race the spec names alongside checkout-still-open: someone else (a second desk session,
    // an online attempt that completed) fully settled the order between this sheet's load and the click.
    [Fact]
    public async Task PartiallySettled_WhenOrderAlreadyRecorded_ShowsLocalizedError_NotARawCode()
    {
        var paymentClient = new FakeHostPaymentClient(recordException: new InvalidOperationException("payment.order_already_recorded"));
        var cut = RenderDetail(paymentClient, item: PartialDebtItem());

        cut.Find(".dd-opt").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("payment.order_already_recorded", cut.Markup);
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    [Fact]
    public void Dispose_ExitsTheDock()
    {
        var cut = RenderDetail(new FakeHostPaymentClient(), item: PartialDebtItem());
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);

        cut.Instance.Dispose();

        Assert.False(dock.ContextActive);
    }

    // #6748 — a list that spans studios (the teacher's «Оплати») says whose debt a row is: a first «Студія» row in the
    // sheet (even on a whole debt, whose only other row would be absent) and the studio after the amount on the row.
    [Fact]
    public void OwningStudio_IsAFirstRow_AndRidesOnTheRowLocation()
    {
        var item = WholeDebtItem() with { Debt = WholeDebtItem().Debt with { StudioName = "Сакура" } };
        var cut = RenderDetail(new FakeHostPaymentClient(), item);

        var first = cut.Find(".dd-facts .dd-fact");
        Assert.Equal(AdminText.Get("Payments.StudioLabel"), first.QuerySelector(".dd-fact-tx")!.TextContent.Trim());
        Assert.Equal("Сакура", first.QuerySelector(".dd-fact-rt")!.TextContent.Trim());
        Assert.Equal("Сакура", ((FlowOS.Web.Components.Shared.IEventFeedItem)item).Location);
    }

    [Fact]
    public void NoOwningStudio_DrawsNoStudioRow_AndTheLocationIsUnchanged()
    {
        var item = WholeDebtItem();
        var cut = RenderDetail(new FakeHostPaymentClient(), item);

        Assert.DoesNotContain(cut.FindAll(".dd-fact-tx"), f => f.TextContent.Trim() == AdminText.Get("Payments.StudioLabel"));
        Assert.Null(((FlowOS.Web.Components.Shared.IEventFeedItem)item).Location);
    }

    private static DebtFeedItem WholeDebtItem() => new(new HostDebtView(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.NewGuid(), "Хатха-йога, чт 19:00",
        25000, 0, 25000, DateTimeOffset.UtcNow, "Марта Дорошенко", HasSettlementInFlight: false));

    private static DebtFeedItem PartialDebtItem() => new(new HostDebtView(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.NewGuid(), "Абонемент 8 занять",
        90000, 40000, 50000, DateTimeOffset.UtcNow, "Ірина Левченко", HasSettlementInFlight: false));

    private sealed class FakeHostPaymentClient(Exception? recordException = null, Exception? dismissException = null, Exception? writeOffException = null) : IHostPaymentClient
    {
        // #12087 — «Списати» remembers the order it was asked to write off.
        public Guid? WrittenOffOrder { get; private set; }

        public Task WriteOffRemainderAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
        {
            WrittenOffOrder = orderId;
            if (writeOffException is not null) throw writeOffException;
            return Task.CompletedTask;
        }

        // #9386 — «Прибрати» hides, «Скасувати борг» voids; each remembers which order it was asked about.
        public Guid? HiddenOrder { get; private set; }
        public Guid? DismissedOrder { get; private set; }

        public Task HideDebtAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
        {
            HiddenOrder = orderId;
            return Task.CompletedTask;
        }

        public Task DismissDebtAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
        {
            DismissedOrder = orderId;
            if (dismissException is not null) throw dismissException;
            return Task.CompletedTask;
        }

        public bool RecordOfflineCalled { get; private set; }
        public Guid LastTenantId { get; private set; }
        public string? LastOrderId { get; private set; }
        public long LastAmountKopecks { get; private set; }
        public string? LastMethod { get; private set; }

        public Task<Guid> RecordOfflineAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string method, string? clientDisplayName, CancellationToken cancellationToken)
        {
            RecordOfflineCalled = true;
            LastTenantId = tenantId;
            LastOrderId = orderId;
            LastAmountKopecks = amountKopecks;
            LastMethod = method;
            if (recordException is not null) throw recordException;
            return Task.FromResult(Guid.NewGuid());
        }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId viewer, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostDebtView>>([]);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostCreditView>>([]);

        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(
            Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
            string providerTransactionReference, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RecordRefundAsync(
            Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RemindAsync(Guid tenantId, string subjectRef, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId requestedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostSettleRefund> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // Boards DebtDetail / DeskDebtDetail (D52-D1, layer 4 of #10828): the head is the avatar, the name and the state under it — not a badge, not hero text.
    [Fact]
    public void WhollyUnsettled_TheHeadSaysUnpaid_UnderTheName_WithTheInitialsInTheAvatar()
    {
        var item = WholeDebtItem();
        var cut = RenderDetail(new FakeHostPaymentClient(), item);

        Assert.Equal(AdminText.Get("Payments.DebtHeadUnpaid"), cut.Find(".dd-head-state").TextContent.Trim());
        Assert.Equal(item.Debt.ClientDisplayName, cut.Find(".dd-name").TextContent.Trim());
        Assert.NotEmpty(cut.Find(".dd-av").TextContent.Trim());
        Assert.Empty(cut.FindAll(".dd-badge"));
        Assert.Equal(AdminText.Get("Payments.DebtWord"), cut.Find(".dd-amount-w").TextContent.Trim());
    }

    [Fact]
    public void PartiallySettled_TheHeadSaysPartlyPaid()
    {
        var cut = RenderDetail(new FakeHostPaymentClient(), item: PartialDebtItem());

        Assert.Equal(AdminText.Get("Payments.DebtHeadPartial"), cut.Find(".dd-head-state").TextContent.Trim());
    }

    [Fact]
    public void TheFacts_AreTheClass_TheCreatedDay_AndTheReminderRule_AsTheBoardDrawsThem()
    {
        var item = WholeDebtItem();
        var cut = RenderDetail(new FakeHostPaymentClient(), item);

        var labels = cut.FindAll(".dd-fact-tx").Select(f => f.TextContent.Trim()).ToArray();
        Assert.Contains(AdminText.Get("Payments.CreatedOn"), labels);
        Assert.Contains(AdminText.Get("Payments.DebtRemindRow"), labels);
        Assert.Equal(AdminText.Get("Payments.DebtRemindRule"),
            cut.FindAll(".dd-fact").Single(f => f.QuerySelector(".dd-fact-tx")!.TextContent.Trim() == AdminText.Get("Payments.DebtRemindRow")).QuerySelector(".dd-fact-rt")!.TextContent.Trim());
    }

    // The negative half: a lapsed debt stays on the list WITHOUT «Нагадати», so the sheet does not promise the reminder rule either.
    [Fact]
    public void ALapsedDebt_DrawsNoReminderRule()
    {
        var item = WholeDebtItem() with { Debt = WholeDebtItem().Debt with { Remindable = false } };
        var cut = RenderDetail(new FakeHostPaymentClient(), item);

        Assert.DoesNotContain(cut.FindAll(".dd-fact-tx"), f => f.TextContent.Trim() == AdminText.Get("Payments.DebtRemindRow"));
    }

    // The owner's edit 18.11: the method stays, as «Як отримано» — three radios in the body, the mark before the label, no sub-line — and is the input of «Прийняти».
    [Fact]
    public void TheMethod_IsAskedAsHowItWasReceived_ThreeRadiosWithTheMarkFirst_AndNoSubLine()
    {
        var cut = RenderDetail(new FakeHostPaymentClient());

        Assert.Equal(AdminText.Get("Payments.ReceivedHow"), cut.Find(".dd-methods-cap").TextContent.Trim());
        Assert.Equal([AdminText.Get("Payments.MethodCash"), AdminText.Get("Payments.MethodPos"), AdminText.Get("Payments.MethodOnline")],
            cut.FindAll(".dd-opt .dd-opt-label").Select(l => l.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".dd-opt-sub"));
        Assert.All(cut.FindAll(".dd-opt"), o => Assert.Contains("flow-radio-mark", o.FirstElementChild!.ClassList));
    }
}
