using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Leasing;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #2326 → #2479 — «Оплати» is no longer a pending-only to-do list: it is a WINDOW over the tenant's
// payments (every status), because the cell now carries the settled history that /admin/payments used
// to show behind a status filter. The source must NOT filter — a payment's status is what places it on
// the axis (pending above «зараз», settled below) and decides its next move.
public sealed class PaymentsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset From = To.AddDays(-90);

    [Fact]
    public async Task GetAsync_MapsEveryStatus_NotJustPending()
    {
        var pending = View("Vinyasa drop-in", 15000, "Daria Koval", "Pending");
        var accepted = View("Membership", 90000, "Oleh P.", "Accepted");
        var refunded = View("Masterclass", 40000, "Iryna L.", "Refunded");
        var client = new FakePaymentClient([pending, accepted, refunded]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        // The settled ones are the point of the fold: dropping them here would rebuild the very gap the
        // retired /admin/payments screen existed to fill.
        Assert.Equal(3, items.Count);
        Assert.All(items, i => Assert.IsType<PaymentFeedItem>(i));
        Assert.Contains(items, i => ((PaymentFeedItem)i).Payment.Status == "Accepted");
        Assert.Contains(items, i => ((PaymentFeedItem)i).Payment.Status == "Refunded");
    }

    [Fact]
    public async Task GetAsync_MapsAPayment_ToItsFeedItem()
    {
        var payment = View("Vinyasa drop-in", 15000, "Daria Koval", "Pending");
        var client = new FakePaymentClient([payment]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        var item = Assert.Single(items);
        var paymentItem = Assert.IsType<PaymentFeedItem>(item);
        Assert.Equal(payment.PaymentId, item.Id);
        // #6846 — the amount is the essence; the class title is the eyebrow.
        Assert.Equal(AdminMoneyDisplay.Format(15000), item.Title);
        Assert.Equal("Vinyasa drop-in", ((IEventFeedItem)item).StudioName);
        Assert.Equal(15000, paymentItem.Payment.AmountKopecks);
    }

    // #5388 — an online (Monobank/LiqPay) payment settles via MarkCompleted*, never Accept, so the view
    // carries CompletedAt and no AcceptedAt. Before this fix, ToDto hardcoded CompletedAt to null, which
    // left PaymentDetail's settled sheet with no record of what happened for every such payment.
    [Fact]
    public async Task GetAsync_MapsCompletedAt_ForAnOnlineSettledPayment()
    {
        var completedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        var completed = View("Хатха-йога", 35000, "Марта Дорошенко", "Completed", completedAt);
        var client = new FakePaymentClient([completed]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        var item = Assert.Single(items);
        var paymentItem = Assert.IsType<PaymentFeedItem>(item);
        Assert.Equal(completedAt, paymentItem.Payment.CompletedAt);
        Assert.Null(paymentItem.Payment.AcceptedAt);
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_ReturnsEmpty()
    {
        var client = new FakePaymentClient([]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Empty(items);
    }

    [Fact]
    public async Task GetAsync_PassesTheTenantAndTheWindow_ToTheClient()
    {
        var client = new FakePaymentClient([]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(TenantId.Value, client.LastTenantId);
        Assert.Equal(From, client.LastFrom);
        Assert.Equal(To, client.LastTo);
    }

    // #3638 — ONE OBLIGATION IS ONE ROW. A Pending payment settles nothing (an attempt in flight is not a
    // payment), so its order is still outstanding and both queries return it: the host saw «Очікує» and
    // «Не оплачено» for one student's one unpaid class, named through different id spaces so they did not
    // even read as the same person. The payment row stays — it carries the live attempt and its next move.
    [Fact]
    public async Task GetAsync_AnOrderWithASettlementInFlight_ContributesItsPaymentRowOnly()
    {
        var pending = View("Хатха-йога", 25000, "Марта Дорошенко", "Pending");
        var client = new FakePaymentClient([pending], [Debt("Хатха-йога", 25000, inFlight: true)]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        var item = Assert.Single(items);
        Assert.IsType<PaymentFeedItem>(item);
    }

    // The control, and it is not optional: without it the assertion above passes just as well on a source
    // that dropped EVERY debt row, which would re-open #3478 — money the studio has not received falling
    // out of the only view that names it.
    [Fact]
    public async Task GetAsync_AnOrderWithNoAttemptInFlight_StillContributesItsDebtRow()
    {
        var client = new FakePaymentClient([], [Debt("Хатха-йога", 25000, inFlight: false)]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        var item = Assert.Single(items);
        Assert.IsType<DebtFeedItem>(item);
    }

    // The other half of the same rule: an attempt that ENDED (expired, failed) settles nothing and is no
    // longer in flight, so the debt comes back on its own. Nothing has to remember to restore it.
    [Fact]
    public async Task GetAsync_WhenTheAttemptHasEnded_TheDebtRowReturnsAlongsideIt()
    {
        var expired = View("Хатха-йога", 25000, "Марта Дорошенко", "Expired");
        var client = new FakePaymentClient([expired], [Debt("Хатха-йога", 25000, inFlight: false)]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(2, items.Count);
        Assert.Contains(items, i => i is DebtFeedItem);
        Assert.Contains(items, i => i is PaymentFeedItem);
    }

    // #4642 — rent the studio is OWED, merged the same way debts are: one list, not a second place to look.
    [Fact]
    public async Task GetAsync_MergesRentChargeRows_AlongsidePaymentsAndDebts()
    {
        var pending = View("Vinyasa drop-in", 15000, "Daria Koval", "Pending");
        var rentCharge = RentCharge("Марта Дорошенко", 60000, recordedAt: DateTimeOffset.UtcNow.AddDays(-1));
        var client = new FakePaymentClient([pending]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([rentCharge]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(2, items.Count);
        Assert.Contains(items, i => i is PaymentFeedItem);
        Assert.Contains(items, i => i is RentChargeFeedItem);
    }

    // #5698 — RentChargeDto.PayerFaceRef (resolved by RentChargeClient) rides straight through onto the
    // row; PaymentsFeedSource does no face resolution of its own.
    [Fact]
    public async Task GetAsync_ARentChargeWithAPayerFace_CarriesItOnTheRow()
    {
        var rentCharge = RentCharge("Марта Дорошенко", 60000, recordedAt: DateTimeOffset.UtcNow.AddDays(-1)) with { PayerFaceRef = "media/marta.jpg" };
        var source = new PaymentsFeedSource(new FakePaymentClient([]), new FakeRentChargeClient([rentCharge]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        var item = Assert.IsType<RentChargeFeedItem>(Assert.Single(items));
        Assert.Equal("media/marta.jpg", ((IEventFeedItem)item).InstructorPhotoUrl);
    }

    // #5698 — Payment/Debt/Credit are a deliberate exception (the row's subject is the settlement RECORD,
    // not one payer): they must stay face-less even when the underlying client/order carries a name.
    [Fact]
    public async Task GetAsync_PaymentDebtCreditRows_NeverCarryAFace()
    {
        var payment = View("Vinyasa drop-in", 15000, "Daria Koval", "Pending");
        var client = new FakePaymentClient([payment]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.All(items, i => Assert.Null(((IEventFeedItem)i).InstructorPhotoUrl));
    }

    // #4642 review — the window is filtered INSIDE RentChargeClient (it resolves a payer name only for
    // rows inside it), never re-filtered here: this source's job is to pass the window through unchanged,
    // and RentChargeClientTests owns proving the filter itself works.
    [Fact]
    public async Task GetAsync_PassesTheLandlordTenantAndWindow_ToTheRentChargeClient()
    {
        var rentCharges = new FakeRentChargeClient([]);
        var client = new FakePaymentClient([]);
        var source = new PaymentsFeedSource(client, rentCharges);

        await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(TenantId, rentCharges.LastLandlordTenantId);
        Assert.Equal(From, rentCharges.LastFrom);
        Assert.Equal(To, rentCharges.LastTo);
    }

    // #4904 — money collected TWICE for one order, merged the same way debts/rent charges are.
    [Fact]
    public async Task GetAsync_MergesCreditRows_AlongsidePaymentsAndDebts()
    {
        var pending = View("Vinyasa drop-in", 15000, "Daria Koval", "Pending");
        var credit = Credit("Абонемент 8 занять", -30000, "Ірина Левченко");
        var client = new FakePaymentClient([pending], credits: [credit]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(2, items.Count);
        Assert.Contains(items, i => i is PaymentFeedItem);
        Assert.Contains(items, i => i is CreditFeedItem);
    }

    // The credit query has no window of its own (GetOverSettledOrdersQuery's own remark: a credit
    // sitting undetected in the ledger does not become less real for being old) — the source must call
    // it with the tenant alone, never with the cell's from/to.
    [Fact]
    public async Task GetAsync_PassesOnlyTheTenant_ToTheCreditQuery()
    {
        var client = new FakePaymentClient([]);
        var source = new PaymentsFeedSource(client, new FakeRentChargeClient([]));

        await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal(TenantId.Value, client.LastOverSettledTenantId);
    }

    private static HostCreditView Credit(string description, long outstandingKopecks, string clientDisplayName) => new(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.NewGuid(), description,
        AmountDueKopecks: -outstandingKopecks, SettledKopecks: -outstandingKopecks * 2,
        OutstandingKopecks: outstandingKopecks, DateTimeOffset.UtcNow, clientDisplayName);

    private static RentChargeDto RentCharge(string payerName, long amountKopecks, DateTimeOffset recordedAt) => new(
        Guid.NewGuid(), TenantId.Value, LandlordName: string.Empty, PayerKind: "Practitioner",
        PayerId: Guid.NewGuid(), PayerDisplayName: payerName, OccurrenceRef: $"slot-{Guid.NewGuid():N}",
        AmountKopecks: amountKopecks, Status: "Due", RecordedAt: recordedAt,
        SettledAt: null, WaivedAt: null, CancelledAt: null, TerminalReasonCode: null);

    private sealed class FakeRentChargeClient(IReadOnlyList<RentChargeDto> charges) : IRentChargeClient
    {
        public Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken) => Task.FromResult(new RentLedgerDto([], [], 0, 0, 2026, 11));


        public Task<RentUseSummary> GetUseForLeaseAsync(
            TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId leaseId, CancellationToken ct)
            => Task.FromResult(new RentUseSummary(0, 0, 0, 0, 0));

        public TenantId? LastLandlordTenantId { get; private set; }
        public DateTimeOffset? LastFrom { get; private set; }
        public DateTimeOffset? LastTo { get; private set; }

        public Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(
            TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        {
            LastLandlordTenantId = landlordTenantId;
            LastFrom = from;
            LastTo = to;
            return Task.FromResult(charges);
        }

        public Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static HostDebtView Debt(string description, long outstandingKopecks, bool inFlight) => new(
        Guid.NewGuid(), $"booking-{Guid.NewGuid():N}", Guid.NewGuid(), description,
        outstandingKopecks, 0, outstandingKopecks, DateTimeOffset.UtcNow, "Марта Дорошенко", inFlight);

    private static HostPaymentView View(string description, long amountKopecks, string clientDisplayName, string status, DateTimeOffset? completedAt = null) => new(
        Guid.NewGuid(), $"order-{Guid.NewGuid():N}", amountKopecks, description, status,
        clientDisplayName, DateTimeOffset.UtcNow, null, null, null, null, null, "Charge", completedAt);

    private sealed class FakePaymentClient(
        IReadOnlyList<HostPaymentView> payments,
        IReadOnlyList<HostDebtView>? debts = null,
        IReadOnlyList<HostCreditView>? credits = null) : IHostPaymentClient
    {

        // #6424
        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(
            Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        public Guid? LastTenantId { get; private set; }
        public DateTimeOffset? LastFrom { get; private set; }
        public DateTimeOffset? LastTo { get; private set; }
        public Guid? LastOverSettledTenantId { get; private set; }

        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
            Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId;
            LastFrom = from;
            LastTo = to;
            return Task.FromResult(payments);
        }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([.. payments.Where(p => p.Status == "Pending")]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<HostPaymentView?>(null);
        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<PaymentDto?>(null);
        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostDebtView>>(debts ?? []);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            LastOverSettledTenantId = tenantId;
            return Task.FromResult<IReadOnlyList<HostCreditView>>(credits ?? []);
        }



        public Task<Guid> RecordOfflineAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string method, string? clientDisplayName, CancellationToken cancellationToken)
            => Task.FromResult(Guid.NewGuid());

        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
            string providerTransactionReference, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task RecordRefundAsync(
            Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RemindAsync(Guid tenantId, string subjectRef, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId requestedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostSettleRefund> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
            => Task.FromResult(new HostSettleRefund(HostSettleRefundResult.Confirmed, 0));
    }
}
