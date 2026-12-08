// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #9068 (AUD-PAYM-023/025), layer 2 — the transition guards the mutation run of the second audit found uncovered: the nine
// `payment.invalid_transition` / `payment.pos_charge_not_initiated` throws, the idempotent return of the two Erase methods
// and the edges of the expiry range a stored card may carry (INV-PAY-001, INV-PAY-027). Fixed instants, exact keys.
public sealed class PaymentTransitionGuardTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly PosOperationToken Token = new("jwt-operation-token");

    private static Payment Pending() =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 50000, "Test payment", provider: PaymentProvider.LiqPay);

    private static Payment Completed()
    {
        var payment = Pending();
        payment.MarkCompleted("callback", Now);
        return payment;
    }

    private static Payment RefundAttempt()
    {
        var charge = Completed();
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);
        return Payment.CreateRefundAttempt(Tenant, OrderId.New(), charge, 50000, $"{charge.ProviderOrderRef}:refund:a", "host_settled", Now);
    }

    private static Payment SettledRefund()
    {
        var refund = RefundAttempt();
        refund.MarkRefundConfirmed(Now);
        return refund;
    }

    private static void AssertInvalidTransition(Action transition) =>
        Assert.Equal("payment.invalid_transition", Assert.Throws<InvalidOperationException>(transition).Message);

    [Fact]
    public void Accept_OnAPaymentThatIsNoLongerPending_IsRefused() =>
        AssertInvalidTransition(() => Completed().Accept("cash", Now));

    [Fact]
    public void MarkFailed_OnAPaymentThatIsNoLongerPending_IsRefused() =>
        AssertInvalidTransition(() => Completed().MarkFailed("declined", "callback", Now));

    [Fact]
    public void MarkCompletedByMonobank_OnAPendingPaymentWithNoInvoice_IsRefused() =>
        AssertInvalidTransition(() => Pending().MarkCompletedByMonobank("callback", Now));

    [Fact]
    public void MarkFailedByMonobank_OnAPendingPaymentWithNoInvoice_IsRefused() =>
        AssertInvalidTransition(() => Pending().MarkFailedByMonobank("failure", "callback", Now));

    [Fact]
    public void MarkCompletedByMonobankAfterFailure_OnAFailedPaymentWithNoInvoice_IsRefused()
    {
        var failed = Pending();
        failed.MarkFailed("declined", "callback", Now);

        AssertInvalidTransition(() => failed.MarkCompletedByMonobankAfterFailure("callback", Now));
    }

    [Fact]
    public void MarkPosChargeFailed_BeforeTheTerminalWasHandedTheCharge_IsRefusedWithPosChargeNotInitiated()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Pending().MarkPosChargeFailed("terminal_declined", Now));

        Assert.Equal("payment.pos_charge_not_initiated", ex.Message);
    }

    [Fact]
    public void MarkRefundConfirmed_OnARefundThatAlreadySettled_IsRefused() =>
        AssertInvalidTransition(() => SettledRefund().MarkRefundConfirmed(Now));

    [Fact]
    public void MarkRefundRejected_OnARefundThatAlreadySettled_IsRefused() =>
        AssertInvalidTransition(() => SettledRefund().MarkRefundRejected("provider_declined", Now));

    // #10937 — a refund closed as never opened that the bank then reports as made: the one route from RefundFailed to Completed.
    [Fact]
    public void MarkRefundConfirmedAfterClosure_OnARejectedRefund_CompletesItAndForgetsTheFailure()
    {
        var refund = RefundAttempt();
        refund.MarkRefundRejected("terminal.link_never_used", Now);
        refund.ClearDomainEvents();

        refund.MarkRefundConfirmedAfterClosure(Now);

        Assert.Equal(PaymentStatus.Completed, refund.Status);
        Assert.Equal(Now, refund.CompletedAt);
        Assert.Null(refund.FailureCode);
        Assert.Null(refund.FailedAt);
        Assert.Single(refund.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentRefundConfirmed>());
    }

    [Fact]
    public void MarkRefundConfirmedAfterClosure_OnARefundThatWasNeverClosed_IsRefused() =>
        AssertInvalidTransition(() => RefundAttempt().MarkRefundConfirmedAfterClosure(Now));

    [Fact]
    public void MarkRefundConfirmedAfterClosure_OnARefundThatAlreadySettled_IsRefused() =>
        AssertInvalidTransition(() => SettledRefund().MarkRefundConfirmedAfterClosure(Now));

    // #12415 — the bank's figure is kept beside the asked one and moves nothing.
    [Fact]
    public void RecordReportedRefundAmount_KeepsTheFigure_AndLeavesTheAttemptAsItWas()
    {
        var refund = RefundAttempt();
        var asked = refund.AmountKopecks;
        refund.ClearDomainEvents();

        refund.RecordReportedRefundAmount(asked - 1, DateTimeOffset.UnixEpoch);

        Assert.Equal(asked - 1, refund.ReportedRefundKopecks);
        Assert.Equal(asked, refund.AmountKopecks);
        Assert.Equal(PaymentStatus.Pending, refund.Status);
        Assert.Empty(refund.DomainEvents);
    }

    [Fact]
    public void RecordReportedRefundAmount_IsRefused_ForASettledRefund_AChargeRow_AndAnEmptyFigure()
    {
        AssertInvalidTransition(() => SettledRefund().RecordReportedRefundAmount(100, DateTimeOffset.UnixEpoch));
        Assert.Equal("payment.refund_confirm_requires_refund_kind", Assert.Throws<InvalidOperationException>(() => Pending().RecordReportedRefundAmount(100, DateTimeOffset.UnixEpoch)).Message);
        Assert.Equal("payment.amount_invalid", Assert.Throws<InvalidOperationException>(() => RefundAttempt().RecordReportedRefundAmount(0, DateTimeOffset.UnixEpoch)).Message);
    }

    // D52-X73 п. 1 — one fact per attempt, however many times the sweep reads the same answer.
    [Fact]
    public void RecordReportedRefundAmount_AboveWhatWasAsked_SaysSoOnce()
    {
        var refund = RefundAttempt();
        refund.ClearDomainEvents();

        refund.RecordReportedRefundAmount(60000, Now);
        refund.RecordReportedRefundAmount(60000, Now.AddMinutes(5));
        refund.RecordReportedRefundAmount(61000, Now.AddMinutes(10));

        var said = Assert.Single(refund.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentRefundBankReturnedMore>());
        Assert.Equal((refund.Id, 50000L, 60000L, Now), (said.PaymentId, said.AskedKopecks, said.ReturnedKopecks, said.OccurredAt));
        Assert.Equal(61000, refund.ReportedRefundKopecks);
    }

    [Fact]
    public void RecordRefundOverReturnedAfterClosure_IsForAClosedRefundAndALargerFigureOnly()
    {
        var closed = RefundAttempt();
        closed.MarkRefundRejected("terminal.link_never_used", Now);

        Assert.Equal("payment.amount_invalid", Assert.Throws<InvalidOperationException>(() => closed.RecordRefundOverReturnedAfterClosure(closed.AmountKopecks, Now)).Message);
        AssertInvalidTransition(() => RefundAttempt().RecordRefundOverReturnedAfterClosure(60000, Now));
        Assert.Equal("payment.refund_confirm_requires_refund_kind", Assert.Throws<InvalidOperationException>(() => Pending().RecordRefundOverReturnedAfterClosure(60000, Now)).Message);
    }

    [Fact]
    public void RecordRefundSuccessWithoutAmount_NotesItOnAPendingRefundOnly()
    {
        var refund = RefundAttempt();

        refund.RecordRefundSuccessWithoutAmount();

        Assert.True(refund.RefundSuccessWithoutAmount);
        Assert.Equal(PaymentStatus.Pending, refund.Status);
        AssertInvalidTransition(() => SettledRefund().RecordRefundSuccessWithoutAmount());
    }

    [Fact]
    public void ARefundTheBankReportedMadeWithNoSum_CannotBeRecordedByTheHost_OnlyRefused()
    {
        var refund = RefundAttempt();
        refund.RecordRefundSuccessWithoutAmount();
        refund.MarkRefundUnconfirmed(DateTimeOffset.UnixEpoch);

        Assert.True(refund.RefundAmountUnknown);
        AssertInvalidTransition(() => refund.ConfirmUnconfirmedRefundByHost("host", DateTimeOffset.UnixEpoch));
        Assert.Equal(PaymentStatus.Pending, refund.Status);

        refund.RecordReportedRefundAmount(100, DateTimeOffset.UnixEpoch);
        Assert.False(refund.RefundAmountUnknown);
        refund.ConfirmUnconfirmedRefundByHost("host", DateTimeOffset.UnixEpoch);
        Assert.Equal(PaymentStatus.Completed, refund.Status);
    }

    // #10937 layer 7 — a refund the provider cannot confirm is flagged for the host; the attempt stays Pending and keeps the order's refund slot.
    [Fact]
    public void MarkRefundUnconfirmed_FlagsAPendingRefundOnce_AndKeepsItsStatusAndFirstTime()
    {
        var refund = RefundAttempt();
        refund.ClearDomainEvents();

        refund.MarkRefundUnconfirmed(Now);
        refund.MarkRefundUnconfirmed(Now.AddHours(5));

        Assert.Equal(PaymentStatus.Pending, refund.Status);
        Assert.Equal(Now, refund.RefundUnconfirmedAt);
        Assert.Single(refund.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentRefundUnconfirmed>());
    }

    [Fact]
    public void MarkRefundUnconfirmed_OnARefundThatAlreadySettled_IsRefused() =>
        AssertInvalidTransition(() => SettledRefund().MarkRefundUnconfirmed(Now));

    [Fact]
    public void MarkRefundUnconfirmed_OnAChargeRow_IsRefused() =>
        Assert.Equal("payment.refund_confirm_requires_refund_kind", Assert.Throws<InvalidOperationException>(() => Pending().MarkRefundUnconfirmed(Now)).Message);

    [Fact]
    public void ConfirmUnconfirmedRefundByHost_CompletesTheAttempt_AttestedByThePerson()
    {
        var refund = RefundAttempt();
        refund.MarkRefundUnconfirmed(Now);
        refund.ClearDomainEvents();

        refund.ConfirmUnconfirmedRefundByHost("actor-1", Now.AddHours(30));

        Assert.Equal(PaymentStatus.Completed, refund.Status);
        Assert.Equal(Now.AddHours(30), refund.CompletedAt);
        Assert.Equal(RefundSource.ManualReconciliation, refund.RefundSourceKind);
        Assert.Equal("actor-1", refund.RefundActorId);
        Assert.Single(refund.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentRefundConfirmed>());
    }

    [Fact]
    public void RejectUnconfirmedRefundByHost_FailsTheAttempt_WithTheHostReportedCode()
    {
        var refund = RefundAttempt();
        refund.MarkRefundUnconfirmed(Now);
        refund.ClearDomainEvents();

        refund.RejectUnconfirmedRefundByHost("actor-1", Now.AddHours(30));

        Assert.Equal(PaymentStatus.RefundFailed, refund.Status);
        Assert.Equal(Payment.HostReportedNotMadeCode, refund.FailureCode);
        Assert.Equal("actor-1", refund.RefundActorId);
        Assert.Single(refund.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentRefundRejected>());
    }

    // The host's key is for an attempt the provider could not confirm, not a way past the provider on any pending refund.
    [Fact]
    public void TheHostsChoice_OnARefundNotFlaggedUnconfirmed_IsRefused()
    {
        AssertInvalidTransition(() => RefundAttempt().ConfirmUnconfirmedRefundByHost("actor-1", Now));
        AssertInvalidTransition(() => RefundAttempt().RejectUnconfirmedRefundByHost("actor-1", Now));
    }

    [Fact]
    public void TheHostsChoice_IsFinal_AfterItWasMade()
    {
        var refund = RefundAttempt();
        refund.MarkRefundUnconfirmed(Now);
        refund.RejectUnconfirmedRefundByHost("actor-1", Now);

        AssertInvalidTransition(() => refund.ConfirmUnconfirmedRefundByHost("actor-1", Now));
    }

    [Fact]
    public void InitiatePosRefund_OnARefundThatIsNoLongerPending_IsRefused() =>
        AssertInvalidTransition(() => SettledRefund().InitiatePosRefund(Token, Now));

    [Fact]
    public void PaymentErase_Repeated_ChangesNothingAndSaysSo()
    {
        var payment = Pending();

        Assert.True(payment.Erase(Now));
        payment.ClearDomainEvents();
        Assert.False(payment.Erase(Now));
        Assert.Empty(payment.DomainEvents);
    }

    [Fact]
    public void OrderErase_Repeated_ChangesNothingAndSaysSo()
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "subject-1", 10000, "Хатха-йога", Now);

        Assert.True(order.Erase(Now));
        order.ClearDomainEvents();
        Assert.False(order.Erase(Now));
        Assert.Empty(order.DomainEvents);
    }

    [Theory]
    [InlineData(1, 2000, true)]
    [InlineData(12, 2100, true)]
    [InlineData(0, 2026, false)]
    [InlineData(13, 2026, false)]
    [InlineData(6, 1999, false)]
    [InlineData(6, 2101, false)]
    public void Save_AcceptsAnExpiryOnlyInsideItsRange(int month, int year, bool accepted)
    {
        StoredPaymentMethod Save() => StoredPaymentMethod.Save(
            Tenant, Client, PaymentProvider.LiqPay, new ProviderToken("token-1"), "hash-1",
            new MaskedCardDisplay("Visa", "1902", month, year), Now);

        if (accepted)
            Assert.Equal(StoredPaymentMethodStatus.Active, Save().Status);
        else
            Assert.Equal("payment_method.raw_card_data_forbidden", Assert.Throws<InvalidOperationException>(Save).Message);
    }
}
