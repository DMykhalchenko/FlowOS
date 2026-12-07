// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

public sealed class RefundByChosenWayTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public IPaymentRepository Payments { get; } = Substitute.For<IPaymentRepository>();
        public IRefundProvider Provider { get; } = Substitute.For<IRefundProvider>();
        public Order Order { get; }
        public Payment Original { get; }
        public IReadOnlyList<Payment> Ledger { get; }
        public long HeldKopecks => Order.AmountDueKopecks - Order.OutstandingKopecks(Ledger.Select(SettlementLine.From));
        public RefundByChosenWayHandler Handler { get; }

        // takenBy: how the host took the money by hand («cash», «pos», «online»); null — the provider settled it. handRow — the host recorded it with no provider named.
        public Fixture(RefundDestination? chosen, bool cashAccepted, string? takenBy = null, bool handRow = false, long returnedEarlier = 0, ConnectionOwner? payee = null, long? owedPart = null)
        {
            Order = Order.Create(Tenant, payee ?? ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
            Original = handRow
                ? Payment.Create(Tenant, Order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога", kind: SettlementKind.Cash)
                : Payment.Create(Tenant, Order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
            if (takenBy is null)
                Original.MarkCompleted("callback", Now);
            else
                Original.Accept(takenBy, Now);

            // A part can only be recorded as returned while the payment still stands, so it comes before the payment is owed back.
            List<Payment> ledger = [Original];
            if (returnedEarlier > 0)
                ledger.Add(Payment.CreateRecordedRefund(Tenant, Order.Id, Original, returnedEarlier, $"{Original.ProviderOrderRef}:refund:earlier", "host_recorded", "host-1", Now));
            if (owedPart is null)
                Original.MarkRefundOwed("booking.cancelled", Now);
            else
                Original.MarkRefundOwed(RefundOwedReason.TransferDifference, Now, owedPart);
            Ledger = ledger;
            Payments.When(p => p.AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>())).Do(call => ledger.Add(call.Arg<Payment>()));

            Payments.FindAsync(Original.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Original);
            Payments.FindOrderIdAsync(Original.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Order.Id);
            Payments.GetByOrderAsync(Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<Payment>>(ledger));
            Payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
            Payments.TrySaveConcurrentlyAsync(Arg.Any<IReadOnlyCollection<Payment>>(), Arg.Any<CancellationToken>()).Returns(true);

            var orders = Substitute.For<IOrderRepository>();
            orders.FindAsync(Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Order);

            var policies = Substitute.For<ITenantPaymentPolicyRepository>();
            if (chosen is { } way)
            {
                var policy = TenantPaymentPolicy.Create(Tenant, PaymentTimingPolicy.Off, Now);
                policy.SetRefundDestination(way, Now);
                policy.SetCashAccepted(cashAccepted, Now);
                policies.FindByTenantAsync(Tenant, Arg.Any<CancellationToken>()).Returns(policy);
            }

            Provider.Provider.Returns(PaymentProvider.LiqPay);
            Provider.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));
            var settle = new SettleRefundHandler(Payments, orders, new RefundProviderRegistry([Provider]));
            Handler = new RefundByChosenWayHandler(Payments, orders, policies, settle, TimeProvider.System);
            _actingParty = Order.Payee;
        }

        private readonly ConnectionOwner _actingParty;

        public Task<RefundByChosenWayResult> RefundAsync(long? amount = null) => Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, _actingParty, Original.Id, amount, "host_settled", "host-1"),
            CancellationToken.None);
    }

    // #11704 — the studio's «Куди повертаємо» and cash switch speak for the studio's money only: a practitioner's refund goes the same way as the charge.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APractitionersRefund_IgnoresTheStudiosSetting_AndGoesTheSameWay(bool cashAccepted)
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted, payee: ConnectionOwner.Practitioner(PlatformActorId.New()));

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Null(result.FallbackReason);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 10000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NoSetting_GoesTheSameWay_ThroughTheProvider()
    {
        var f = new Fixture(chosen: null, cashAccepted: true);

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Null(result.FallbackReason);
        Assert.Equal(SettlementKind.Refund, result.Refund.Kind);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 10000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashChosenAndAccepted_IsRecordedWithoutAProviderCall()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.Cash, result.Way);
        Assert.Null(result.FallbackReason);
        Assert.Equal(PaymentStatus.Refunded, f.Original.Status);
        Assert.Equal(RefundSource.ManualReconciliation, f.Original.RefundSourceKind);
        Assert.Equal("host-1", f.Original.RefundActorId);
        await f.Provider.DidNotReceive().RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashChosenButCashSwitchedOff_FallsBackToTheSameWayWithATypedReason()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: false);

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Equal(RefundWay.CashNotAccepted, result.FallbackReason);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 10000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashChosenForAPartOfThePayment_FallsBackToTheSameWayWithATypedReason()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);

        var result = await f.RefundAsync(amount: 4000);

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Equal(RefundWay.CashCoversWholePaymentOnly, result.FallbackReason);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 4000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashRefund_StillRequiresARefundOwedPayment()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);
        var completed = Payment.Create(Tenant, f.Order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        completed.MarkCompleted("callback", Now);
        f.Payments.FindAsync(completed.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(completed);
        f.Payments.FindOrderIdAsync(completed.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(f.Order.Id);
        f.Payments.GetByOrderAsync(f.Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([completed]));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, ConnectionOwner.Studio(Tenant), completed.Id, null, "host_settled", "host-1"),
            CancellationToken.None));

        Assert.Equal("payment.refund_requires_refund_owed", error.Message);
    }

    // #10905 (audit B, H2) — a provider refund whose outcome is Unknown stays Pending; recording the same money as handed back in cash would let the
    // reconciler later confirm the provider attempt too: the customer is paid back twice. SettleRefundHandler refuses on a Pending attempt; the cash path must too.
    [Fact]
    public async Task CashRefund_IsRefusedWhileAProviderRefundAttemptIsStillPending()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);
        var pending = Payment.CreateRefundAttempt(Tenant, f.Order.Id, f.Original, 10000, $"{f.Original.ProviderOrderRef}:refund:x", "host_settled", Now);
        f.Payments.GetByOrderAsync(f.Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([f.Original, pending]));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.RefundAsync());

        Assert.Equal("payment.refund_already_pending", error.Message);
        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
    }

    // #10905 (audit B) — a provider that rejects a refund with an EMPTY failure code used to make the handler throw (`ThrowIfNullOrWhiteSpace` in
    // MarkRefundRejected), after the provider call had already answered: `??` lets "" through. A blank code falls back to the generic one.
    [Fact]
    public async Task ARefundRejectedWithABlankFailureCode_IsRecordedAsRejected_NotAThrow()
    {
        var f = new Fixture(chosen: null, cashAccepted: true);
        f.Provider.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedRejected, "")));

        var result = await f.RefundAsync();

        Assert.Equal(PaymentStatus.RefundFailed, result.Refund.Status);
        Assert.Equal(0, result.ReturnedKopecks);
        Assert.Equal("provider_rejected", result.Refund.FailureCode);
    }

    [Fact]
    public async Task CashRefund_IsRefusedForAnotherPayee()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);
        var stranger = ConnectionOwner.Practitioner(PlatformActorId.New());

        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, stranger, f.Original.Id, null, "host_settled", "host-1"), CancellationToken.None));

        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
    }

    // #11619 — money the host took by hand never went through a provider: under either setting it is returned by hand and recorded.
    [Theory]
    [InlineData(null, true, "cash", true)]
    [InlineData(RefundDestination.SameWay, false, "cash", true)]
    [InlineData(RefundDestination.SameWay, true, "pos", true)]
    [InlineData(RefundDestination.SameWay, true, "cash", false)]
    [InlineData(RefundDestination.Cash, false, "cash", true)]
    [InlineData(RefundDestination.Cash, true, "pos", true)]
    [InlineData(RefundDestination.Cash, false, "online", true)]
    public async Task APaymentTakenByHand_IsRecordedAsReturned_WithoutAProviderCall(RefundDestination? chosen, bool cashAccepted, string takenBy, bool handRow)
    {
        var f = new Fixture(chosen, cashAccepted, takenBy, handRow);

        var result = await f.RefundAsync();

        var reference = chosen is RefundDestination.Cash && cashAccepted ? "cash" : takenBy;
        Assert.Equal(reference == "cash" ? RefundDestination.Cash : RefundDestination.SameWay, result.Way);
        Assert.Same(f.Original, result.Refund);
        Assert.Equal(PaymentStatus.Refunded, f.Original.Status);
        Assert.Equal(RefundSource.ManualReconciliation, f.Original.RefundSourceKind);
        Assert.Equal("host-1", f.Original.RefundActorId);
        Assert.Equal(reference, f.Original.RefundProviderTransactionReference);
        await f.Provider.DidNotReceive().RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
        await f.Payments.Received(1).TrySaveConcurrentlyAsync(f.Original, Arg.Any<CancellationToken>());
    }

    // #11670 — the host is told what went back on THIS press: the row keeps the payment's full amount, a part recorded earlier does not come back twice.
    [Theory]
    [InlineData("cash", RefundDestination.Cash)]
    [InlineData("pos", RefundDestination.SameWay)]
    public async Task TheRestOfAPartlyReturnedPayment_ReportsOnlyWhatWentBackNow(string takenBy, RefundDestination way)
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy, handRow: true, returnedEarlier: 4000);

        var result = await f.RefundAsync();

        Assert.Equal(way, result.Way);
        Assert.Equal(6000, result.ReturnedKopecks);
    }

    [Theory]
    [InlineData(RefundDestination.Cash, null, 10000)]
    [InlineData(RefundDestination.SameWay, null, 10000)]
    [InlineData(RefundDestination.SameWay, 4000L, 4000)]
    public async Task ARefund_ReportsTheAmountItReturned(RefundDestination chosen, long? asked, long returned)
    {
        var f = new Fixture(chosen, cashAccepted: true);

        var result = await f.RefundAsync(asked);

        Assert.Equal(returned, result.ReturnedKopecks);
    }

    [Fact]
    public async Task APartOfAPaymentTakenByHand_IsRefused_AndNothingIsWritten()
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: "cash", handRow: true);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.RefundAsync(amount: 4000));

        Assert.Equal("payment.refund_amount_invalid", error.Message);
        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
        await f.Payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // #11684 — a row owed back with nothing left of it (the cancellation handlers used to make one) is closed by the press, returning nothing, so its «Потребує дії» item can end.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARowOwedBackWithNothingLeft_IsClosed_ReturningNothing(bool handRow)
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: handRow ? "cash" : null, handRow: handRow, returnedEarlier: 10000);

        var result = await f.RefundAsync();

        Assert.Equal(0, result.ReturnedKopecks);
        Assert.Equal(PaymentStatus.Refunded, f.Original.Status);
        await f.Provider.DidNotReceive().RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    // The refusal stays for an amount above what is left, and for a return of 0 asked for by name.
    [Theory]
    [InlineData(100L)]
    [InlineData(0L)]
    public async Task AnAmountAboveWhatIsLeft_IsRefused_AndNothingIsWritten(long asked)
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: "cash", handRow: true, returnedEarlier: 10000);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.RefundAsync(asked));

        Assert.Equal("payment.refund_amount_invalid", error.Message);
        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
        await f.Payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APaymentTakenByHand_IsStillRefusedForAnotherPayee()
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: "cash", handRow: true);
        var stranger = ConnectionOwner.Practitioner(PlatformActorId.New());

        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, stranger, f.Original.Id, null, "host_settled", "host-1"), CancellationToken.None));

        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
    }

    [Fact]
    public async Task APaymentTakenByHand_ReturnedOnce_RefusesTheSecondPress()
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: "cash", handRow: true);
        await f.RefundAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.RefundAsync());

        Assert.Equal("payment.refund_requires_refund_owed", error.Message);
    }

    [Theory]
    [InlineData(RefundDestination.SameWay, true, true, RefundDestination.SameWay, null)]
    [InlineData(RefundDestination.SameWay, false, false, RefundDestination.SameWay, null)]
    [InlineData(RefundDestination.Cash, true, true, RefundDestination.Cash, null)]
    [InlineData(RefundDestination.Cash, false, true, RefundDestination.SameWay, RefundWay.CashNotAccepted)]
    [InlineData(RefundDestination.Cash, true, false, RefundDestination.SameWay, RefundWay.CashCoversWholePaymentOnly)]
    [InlineData(RefundDestination.Cash, false, false, RefundDestination.SameWay, RefundWay.CashNotAccepted)]
    public void Resolve_HonoursTheChosenWayOrFallsBackWithAReason(
        RefundDestination chosen, bool cashAccepted, bool whole, RefundDestination expected, string? reason)
    {
        var way = RefundWay.Resolve(chosen, cashAccepted, whole);

        Assert.Equal(expected, way.Way);
        Assert.Equal(reason, way.FallbackReason);
        Assert.Equal(reason is not null, way.IsFallback);
    }

    // #12298 — a class moved to a cheaper one owes only the difference back: once it has gone, the rest of the charge is still paid for the new class, whichever way it went.
    [Theory]
    [InlineData(null, false)]
    [InlineData("cash", true)]
    [InlineData("pos", true)]
    public async Task TheDifferenceReturned_KeepsTheRestOfTheChargePaid(string? takenBy, bool handRow)
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy, handRow, owedPart: 4000);

        var result = await f.RefundAsync();

        Assert.Equal(4000, result.ReturnedKopecks);
        Assert.Equal(takenBy is null ? PaymentStatus.Completed : PaymentStatus.Accepted, f.Original.Status);
        Assert.Null(f.Original.RefundOwedKopecks);
        Assert.Equal(6000, f.HeldKopecks);
        Assert.Equal(4000, RefundLedger.AlreadyRefunded(f.Original, f.Ledger));
    }

    // #12298 — the host's own attestation («повернув у кабінеті») of a difference writes the part that went back, not the whole charge.
    // #12298 — the owed figure counts what had gone back before it, so the attested row is only the rest: 1000 returned earlier, 4000 owed in all, 3000 now.
    [Fact]
    public async Task AnAttestedDifference_AfterAnEarlierReturn_RecordsOnlyTheRest()
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: "cash", handRow: true, returnedEarlier: 1000, owedPart: 4000);

        await f.RefundAsync();

        Assert.Equal(PaymentStatus.Accepted, f.Original.Status);
        Assert.Equal(4000, RefundLedger.AlreadyRefunded(f.Original, f.Ledger));
        Assert.Equal(6000, f.HeldKopecks);
    }

    [Fact]
    public async Task AnAttestedDifference_WritesTheReturnedPart_AndKeepsTheRestPaid()
    {
        var f = new Fixture(RefundDestination.SameWay, cashAccepted: true, takenBy: "cash", handRow: true, owedPart: 4000);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(f.Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(f.Order);

        await new RefundPaymentHandler(f.Payments, orders).HandleAsync(
            new RefundPaymentCommand(Tenant, f.Order.Payee, f.Original.Id, "host_settled", "host-1", "dashboard-1"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, f.Original.Status);
        Assert.Equal(6000, f.HeldKopecks);
    }
}
