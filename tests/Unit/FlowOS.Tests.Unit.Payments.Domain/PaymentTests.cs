using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

public sealed class PaymentTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment Pending(long kopecks = 10000) =>
        Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", kopecks, "Test payment");

    [Fact]
    public void Create_ValidInput_EmitsPaymentCreated()
    {
        var p = Pending();
        Assert.Equal(PaymentStatus.Pending, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentCreated>());
    }

    [Fact]
    public void Create_ZeroAmount_Throws()
        => Assert.Throws<InvalidOperationException>(() => Pending(0));

    [Fact]
    public void MarkCompleted_FromPending_EmitsPaymentCompleted()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);
        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentCompleted>());
    }

    // #11962 — the consented analytics visitor of an online checkout: kept on a charge attempt, cleared by the erasure of the payer.
    [Fact]
    public void RecordConversionVisitor_OnACharge_KeepsIt_AndEraseClearsIt()
    {
        var p = Pending();

        p.RecordConversionVisitor(new ConversionVisitor("11.22", "1700000000", AdConsent: true));

        Assert.Equal(new ConversionVisitor("11.22", "1700000000", AdConsent: true), p.ConversionVisitor);
        Assert.True(p.Erase(Now));
        Assert.Null(p.ConversionVisitor);
        Assert.False(p.ConversionAdConsent);
    }

    [Fact]
    public void RecordConversionVisitor_IgnoresABlankClientId()
    {
        var p = Pending();

        p.RecordConversionVisitor(new ConversionVisitor(" ", null, AdConsent: false));

        Assert.Null(p.ConversionVisitor);
    }

    [Fact]
    public void RecordConversionVisitor_AfterTheErasure_KeepsNothing()
    {
        var p = Pending();
        Assert.True(p.Erase(Now));
        p.RecordConversionVisitor(new ConversionVisitor("11.22", null, AdConsent: false));

        Assert.Null(p.ConversionVisitor);
    }

    // #11072 — the trailing digits of the card the provider confirmed: set once on a settled charge, never on anything else.
    [Fact]
    public void RecordCardLastDigits_OnACompletedPayment_KeepsThem()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);

        p.RecordCardLastDigits("4417");

        Assert.Equal("4417", p.CardLastDigits);
    }

    [Fact]
    public void RecordCardLastDigits_IsSetOnceAndNeverOverwritten()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);
        p.RecordCardLastDigits("4417");

        p.RecordCardLastDigits("0001");

        Assert.Equal("4417", p.CardLastDigits);
    }

    [Fact]
    public void RecordCardLastDigits_OnAPaymentThatIsNotSettled_KeepsNothing()
    {
        var pending = Pending();
        var failed = Pending();
        failed.MarkFailed("payment.provider_failed", "callback_data", Now);

        pending.RecordCardLastDigits("4417");
        failed.RecordCardLastDigits("4417");

        Assert.Null(pending.CardLastDigits);
        Assert.Null(failed.CardLastDigits);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7")]
    [InlineData("12345")]
    [InlineData("44*7")]
    [InlineData("44 7")]
    public void RecordCardLastDigits_WithSomethingThatIsNotTwoToFourDigits_KeepsNothing(string? digits)
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);

        p.RecordCardLastDigits(digits);

        Assert.Null(p.CardLastDigits);
    }

    [Fact]
    public void Erase_ClearsTheCardDigits_AndReportsChangedOnce()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);
        p.RecordCardLastDigits("4417");

        Assert.True(p.Erase(Now));
        Assert.Null(p.CardLastDigits);
        Assert.False(p.Erase(Now));
    }

    [Fact]
    public void RecordCardLastDigits_AfterTheErasure_KeepsNothing()
    {
        var p = Pending();
        p.MarkCompleted("callback_data", Now);
        p.Erase(Now);

        p.RecordCardLastDigits("4417");

        Assert.Null(p.CardLastDigits);
    }

    [Fact]
    public void MarkCompleted_FromCompleted_Throws()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        Assert.Throws<InvalidOperationException>(() => p.MarkCompleted("data2", Now));
    }

    [Fact]
    public void MarkFailed_FromPending_EmitsPaymentFailed()
    {
        var p = Pending();
        p.MarkFailed("err_declined", "callback", Now);
        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Equal("err_declined", p.FailureCode);
        Assert.Single(p.DomainEvents.OfType<PaymentFailed>());
    }

    [Fact]
    public void MarkRefunded_FromCompleted_EmitsPaymentRefunded()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        p.MarkRefunded("test refund", Now);
        Assert.Equal(PaymentStatus.Refunded, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentRefunded>());
    }

    [Fact]
    public void MarkRefunded_FromPending_Throws()
    {
        var p = Pending();
        Assert.Throws<InvalidOperationException>(() => p.MarkRefunded("test", Now));
    }

    // #3444 — the host's settle action reaches a row after the cancellation handler has already moved it
    // to RefundOwed; without this transition RefundPaymentHandler could never actually be called on it,
    // which is exactly why it had zero production callers before this issue.
    [Fact]
    public void MarkRefunded_FromRefundOwed_EmitsPaymentRefunded()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        p.MarkRefundOwed("booking.cancelled", Now);
        p.MarkRefunded("host settled", Now);
        Assert.Equal(PaymentStatus.Refunded, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentRefunded>());
    }

    [Fact]
    public void MarkRefundOwed_FromCompleted_EmitsPaymentRefundOwed()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        p.MarkRefundOwed("booking.cancelled", Now);
        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Equal(Now, p.RefundOwedAt);
        Assert.Single(p.DomainEvents.OfType<PaymentRefundOwed>());
    }

    [Fact]
    public void MarkRefundOwed_FromAccepted_EmitsPaymentRefundOwed()
    {
        var p = Pending();
        p.Accept("cash", Now);
        p.MarkRefundOwed("booking.cancelled", Now);
        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentRefundOwed>());
    }

    [Fact]
    public void MarkRefundOwed_FromPending_Throws()
    {
        var p = Pending();
        Assert.Throws<InvalidOperationException>(() => p.MarkRefundOwed("booking.cancelled", Now));
    }

    [Fact]
    public void MarkRefundOwed_CalledTwice_IsIdempotent()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        p.MarkRefundOwed("booking.cancelled", Now);
        p.MarkRefundOwed("booking.cancelled", Now); // replay of the same at-least-once delivery
        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentRefundOwed>());
    }

    // #3824 — RefundReason is a closed set (RefundOwedReason), not a free string. A call site inventing a
    // sixth spelling must fail here, at the one place every call site passes through, rather than silently
    // widening the set every reader of RefundReason has to know about.
    [Fact]
    public void MarkRefundOwed_UnrecognisedReason_Throws()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        Assert.Throws<InvalidOperationException>(() => p.MarkRefundOwed("payment.order_voided", Now));
    }

    [Theory]
    [MemberData(nameof(ClosedSetReasons))]
    public void MarkRefundOwed_EveryClosedSetReason_IsAccepted(string reason)
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        p.MarkRefundOwed(reason, Now);
        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Equal(reason, p.RefundReason);
    }

    public static TheoryData<string> ClosedSetReasons() => new(RefundOwedReason.All);

    [Fact]
    public void AttachMonobankInvoice_FromPending_EmitsMonobankInvoiceCreated()
    {
        var p = Pending();
        var invoiceId = new MonobankInvoiceId("inv_123");
        p.AttachMonobankInvoice(invoiceId, "https://pay.monobank.ua/inv_123", Now);
        Assert.Equal(invoiceId, p.MonobankInvoiceId);
        Assert.Single(p.DomainEvents.OfType<MonobankInvoiceCreated>());
    }

    [Fact]
    public void AttachMonobankInvoice_FromCompleted_Throws()
    {
        var p = Pending();
        p.MarkCompleted("data", Now);
        Assert.Throws<InvalidOperationException>(() =>
            p.AttachMonobankInvoice(new MonobankInvoiceId("inv_x"), "https://pay.monobank.ua/inv_x", Now));
    }

    [Fact]
    public void MarkCompletedByMonobank_FromPending_EmitsMonobankPaymentCompleted()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_abc"), "https://pay.monobank.ua/inv_abc", Now);
        p.MarkCompletedByMonobank("{}", Now);
        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentCompleted>());
    }

    [Fact]
    public void MarkCompletedByMonobank_IsIdempotentWhenAlreadyCompleted()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_idem"), "https://pay.monobank.ua/inv_idem", Now);
        p.MarkCompletedByMonobank("{}", Now);
        p.MarkCompletedByMonobank("{}", Now); // second call must not throw
        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentCompleted>());
    }

    [Fact]
    public void MarkFailedByMonobank_FromPending_EmitsMonobankPaymentFailed()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_fail"), "https://pay.monobank.ua/inv_fail", Now);
        p.MarkFailedByMonobank("failure_code", "{}", Now);
        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentFailed>());
    }

    [Fact]
    public void MarkFailedByMonobank_IsIdempotentWhenAlreadyFailed()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_fi2"), "https://pay.monobank.ua/inv_fi2", Now);
        p.MarkFailedByMonobank("code", "{}", Now);
        p.MarkFailedByMonobank("code", "{}", Now); // second call must not throw
        Assert.Equal(PaymentStatus.Failed, p.Status);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentFailed>());
    }

    // #5060 — a genuine settlement arriving after an earlier (stale) failure must never be discarded, but
    // it also must not silently flip the row back to Completed: the Failed callback's consequences (seat
    // release, membership cancellation) already fired and cannot be walked back from here.
    [Fact]
    public void MarkCompletedByMonobankAfterFailure_AfterTheGraceLapsed_MovesToRefundOwedAndEmitsEvent()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_race"), "https://pay.monobank.ua/inv_race", Now);
        p.MarkFailedByMonobank("mono.decline", "{}", Now);
        p.LapseAfterFailure(Now);

        Assert.False(p.MarkCompletedByMonobankAfterFailure("{}", Now));

        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, p.RefundReason);
        Assert.Equal(Now, p.CompletedAt);
        Assert.Equal(Now, p.RefundOwedAt);
        var raised = Assert.Single(p.DomainEvents.OfType<MonobankPaymentSettledAfterFailure>());
        Assert.Equal("mono.decline", raised.SupersededFailureCode);
    }

    // #5890 — a refund done in the provider's dashboard reaches FlowOS only as `reversed`.
    [Fact]
    public void MarkReversedByProvider_FromCompleted_RecordsRefundedAndIsIdempotent()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_rev"), "https://pay.monobank.ua/inv_rev", Now);
        p.MarkCompletedByMonobank("{}", Now);

        p.MarkReversedByProvider("{}", Now);
        p.MarkReversedByProvider("{}", Now);

        Assert.Equal(PaymentStatus.Refunded, p.Status);
        Assert.Equal(RefundSource.ReportedByProvider, p.RefundSourceKind);
        Assert.Equal(RefundOwedReason.ReversedByProvider, p.RefundReason);
        Assert.Single(p.DomainEvents.OfType<PaymentRefunded>());
    }

    // #12367
    [Fact]
    public void MarkReversedByProvider_WithAPartOfTheChargeReturned_LeavesTheRowAsItIs()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_part"), "https://pay.monobank.ua/inv_part", Now);
        p.MarkCompletedByMonobank("{}", Now);

        p.MarkReversedByProvider("{}", Now, p.AmountKopecks - 1);

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Empty(p.DomainEvents.OfType<PaymentRefunded>());

        p.MarkReversedByProvider("{}", Now, p.AmountKopecks);

        Assert.Equal(PaymentStatus.Refunded, p.Status);
    }

    [Fact]
    public void MarkReversedByProvider_FromPending_Throws()
    {
        var p = Pending();

        var ex = Assert.Throws<InvalidOperationException>(() => p.MarkReversedByProvider("{}", Now));

        Assert.Equal("payment.refund_requires_completed", ex.Message);
    }

    // D52-X17 / #11261 — «Зарахувати»: the host keeps a payment that arrived after a refusal. RefundOwed (for exactly that reason) becomes Completed, the owed-back marks leave, one event says so, and a replay is silent.
    // #12365 — only a receipt taken by hand over an online checkout is deaf to `reversed`; «online» is the host confirming the provider's own money.
    [Theory]
    [InlineData("cash", PaymentStatus.Accepted)]
    [InlineData("pos", PaymentStatus.Accepted)]
    [InlineData("online", PaymentStatus.Refunded)]
    public void MarkReversedByProvider_OnAHandAcceptedOnlineCheckout_KeepsTheReceipt(string method, PaymentStatus expected)
    {
        var p = Payment.Create(Tenant, OrderId.New(), Client, "ref-hand", 10000, "Class", provider: PaymentProvider.LiqPay);
        p.Accept(method, Now);

        p.MarkReversedByProvider("{}", Now);

        Assert.Equal(expected, p.Status);
    }

    private static Payment LateSettled()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_credit"), "https://pay.monobank.ua/inv_credit", Now);
        p.MarkFailedByMonobank("mono.decline", "{}", Now);
        p.LapseAfterFailure(Now);
        p.MarkCompletedByMonobankAfterFailure("{}", Now);
        p.ClearDomainEvents();
        return p;
    }

    [Fact]
    public void CreditLateSettlement_MovesTheRowToCompleted_AndClearsTheOwedBackMarks()
    {
        var p = LateSettled();

        p.CreditLateSettlement(Now.AddHours(1), []);

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Null(p.RefundReason);
        Assert.Null(p.RefundOwedAt);
        Assert.Equal(Now.AddHours(1), p.CreditedAt);
        Assert.Single(p.DomainEvents.OfType<LateSettlementCredited>());
        Assert.Empty(p.DomainEvents.OfType<MonobankPaymentCompleted>());
    }

    [Fact]
    public void CreditLateSettlement_OnAnAlreadyCreditedRow_IsSilent()
    {
        var p = LateSettled();
        p.CreditLateSettlement(Now, []);
        p.ClearDomainEvents();

        p.CreditLateSettlement(Now.AddHours(1), []);

        Assert.Equal(Now, p.CreditedAt);
        Assert.Empty(p.DomainEvents);
    }

    // A refund attempt names the charge's provider, so the late-settled charge of the #12069 tests is a Monobank one.
    private static Payment LateSettledMonobank(OrderId? orderId = null)
    {
        var p = Payment.Create(Tenant, orderId ?? OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000, "Test payment", provider: PaymentProvider.Monobank);
        p.AttachMonobankInvoice(new MonobankInvoiceId($"inv_{Guid.NewGuid():N}"), "https://pay.monobank.ua/inv", Now);
        p.MarkFailedByMonobank("mono.decline", "{}", Now);
        p.LapseAfterFailure(Now);
        p.MarkCompletedByMonobankAfterFailure("{}", Now);
        p.ClearDomainEvents();
        return p;
    }

    [Fact]
    public void CreditLateSettlement_WhileARefundOfThisChargeIsPending_IsRefused_AndTheRowStaysOwedBack()
    {
        var p = LateSettledMonobank();
        var refund = Payment.CreateRefundAttempt(p.TenantId, p.OrderId, p, p.AmountKopecks, "refund-12069", "late", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => p.CreditLateSettlement(Now.AddHours(1), [p, refund]));

        Assert.Equal("payment.refund_already_pending", ex.Message);
        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Null(p.CreditedAt);
    }

    [Fact]
    public void CreditLateSettlement_AfterAPartOfThisChargeWasRefunded_IsRefused()
    {
        var p = LateSettledMonobank();
        var refund = Payment.CreateRefundAttempt(p.TenantId, p.OrderId, p, 1, "refund-12069-part", "late", Now);
        refund.MarkRefundConfirmed(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => p.EnsureLateSettlementCreditable([p, refund]));

        Assert.Equal("payment.credit_requires_late_settlement", ex.Message);
    }

    [Fact]
    public void CreditLateSettlement_IgnoresARefundOfAnotherChargeOnTheOrder()
    {
        var p = LateSettledMonobank();
        var other = LateSettledMonobank(p.OrderId);
        var refundOfOther = Payment.CreateRefundAttempt(other.TenantId, p.OrderId, other, other.AmountKopecks, "refund-other", "late", Now);

        p.CreditLateSettlement(Now.AddHours(1), [p, refundOfOther]);

        Assert.Equal(PaymentStatus.Completed, p.Status);
    }

    [Fact]
    public void CreditLateSettlement_RefusesARowThatIsNotOwedBackForALateSettlement()
    {
        var pending = Pending();
        Assert.Equal("payment.credit_requires_late_settlement", Assert.Throws<InvalidOperationException>(() => pending.CreditLateSettlement(Now, [])).Message);

        var ordinaryRefundOwed = Pending();
        ordinaryRefundOwed.MarkCompleted("{}", Now);
        ordinaryRefundOwed.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);
        Assert.Equal("payment.credit_requires_late_settlement", Assert.Throws<InvalidOperationException>(() => ordinaryRefundOwed.CreditLateSettlement(Now, [])).Message);
        Assert.Equal(PaymentStatus.RefundOwed, ordinaryRefundOwed.Status);
    }

    [Fact]
    public void MarkCompletedByMonobankAfterFailure_FromPending_IsANoOp()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_pend"), "https://pay.monobank.ua/inv_pend", Now);

        p.MarkCompletedByMonobankAfterFailure("{}", Now); // not Failed — nothing to supersede

        Assert.Equal(PaymentStatus.Pending, p.Status);
        Assert.Empty(p.DomainEvents.OfType<MonobankPaymentSettledAfterFailure>());
    }

    [Fact]
    public void MarkCompletedByMonobankAfterFailure_IsIdempotentOnRepeat()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_rep"), "https://pay.monobank.ua/inv_rep", Now);
        p.MarkFailedByMonobank("mono.decline", "{}", Now);
        p.LapseAfterFailure(Now);

        p.MarkCompletedByMonobankAfterFailure("{}", Now);
        p.MarkCompletedByMonobankAfterFailure("{}", Now); // replay — already moved on, must not throw or double-raise

        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentSettledAfterFailure>());
    }

    // #5886 — the LiqPay mirror of the MarkCompletedByMonobankAfterFailure block above (#5060's argument
    // applies verbatim on this rail too).
    [Fact]
    public void MarkCompletedByLiqPayAfterFailure_AfterTheGraceLapsed_MovesToRefundOwedAndEmitsEvent()
    {
        var p = Pending();
        p.MarkFailed("liqpay.decline", "{}", Now);
        p.LapseAfterFailure(Now);

        Assert.False(p.MarkCompletedByLiqPayAfterFailure("{}", Now));

        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, p.RefundReason);
        Assert.Equal(Now, p.CompletedAt);
        Assert.Equal(Now, p.RefundOwedAt);
        var raised = Assert.Single(p.DomainEvents.OfType<LiqPayPaymentSettledAfterFailure>());
        Assert.Equal("liqpay.decline", raised.SupersededFailureCode);
    }

    [Fact]
    public void MarkCompletedByLiqPayAfterFailure_FromPending_IsANoOp()
    {
        var p = Pending();

        p.MarkCompletedByLiqPayAfterFailure("{}", Now); // not Failed — nothing to supersede

        Assert.Equal(PaymentStatus.Pending, p.Status);
        Assert.Empty(p.DomainEvents.OfType<LiqPayPaymentSettledAfterFailure>());
    }

    [Fact]
    public void MarkCompletedByLiqPayAfterFailure_IsIdempotentOnRepeat()
    {
        var p = Pending();
        p.MarkFailed("liqpay.decline", "{}", Now);
        p.LapseAfterFailure(Now);

        p.MarkCompletedByLiqPayAfterFailure("{}", Now);
        p.MarkCompletedByLiqPayAfterFailure("{}", Now); // replay — already moved on, must not throw or double-raise

        Assert.Equal(PaymentStatus.RefundOwed, p.Status);
        Assert.Single(p.DomainEvents.OfType<LiqPayPaymentSettledAfterFailure>());
    }

    // #10908 — inside the grace window nothing the refusal implied has been undone, so the success is an ordinary Completed.
    [Fact]
    public void MarkCompletedByMonobankAfterFailure_InsideTheGrace_CompletesThroughTheOrdinaryPath()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_grace"), "https://pay.monobank.ua/inv_grace", Now);
        p.MarkFailedByMonobank("mono.decline", "{}", Now);

        Assert.True(p.MarkCompletedByMonobankAfterFailure("{}", Now.AddMinutes(4)));

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Null(p.RefundReason);
        Assert.Equal(Now.AddMinutes(4), p.CompletedAt);
        Assert.Single(p.DomainEvents.OfType<MonobankPaymentCompleted>());
        Assert.Empty(p.DomainEvents.OfType<MonobankPaymentSettledAfterFailure>());
    }

    [Fact]
    public void MarkCompletedByLiqPayAfterFailure_InsideTheGrace_CompletesThroughTheOrdinaryPath()
    {
        var p = Pending();
        p.MarkFailed("liqpay.decline", "{}", Now);

        Assert.True(p.MarkCompletedByLiqPayAfterFailure("{}", Now.AddMinutes(4)));

        Assert.Equal(PaymentStatus.Completed, p.Status);
        Assert.Single(p.DomainEvents.OfType<PaymentCompleted>());
        Assert.Empty(p.DomainEvents.OfType<LiqPayPaymentSettledAfterFailure>());
    }

    [Fact]
    public void MarkCompletedByMonobankAfterFailure_InsideTheGrace_IsIdempotentOnRepeat()
    {
        var p = Pending();
        p.AttachMonobankInvoice(new MonobankInvoiceId("inv_grace2"), "https://pay.monobank.ua/inv_grace2", Now);
        p.MarkFailedByMonobank("mono.decline", "{}", Now);

        p.MarkCompletedByMonobankAfterFailure("{}", Now);
        Assert.False(p.MarkCompletedByMonobankAfterFailure("{}", Now)); // replay: already Completed, changes nothing

        Assert.Single(p.DomainEvents.OfType<MonobankPaymentCompleted>());
    }

    // #12365 — whatever had already happened to the hand-taken money happens on its cash row; the online row starts clean and owed.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SplitOffHandReceipt_CarriesTheStateOfTheHandMoney(bool owedBack, bool returned)
    {
        var payment = Payment.Create(TenantId.New(), OrderId.New(), Client, "ref-twice", 35000, "Yin", provider: PaymentProvider.LiqPay);
        payment.Accept("cash", DateTimeOffset.UnixEpoch);
        if (owedBack)
            payment.MarkRefundOwed(RefundOwedReason.BookingCancelled, DateTimeOffset.UnixEpoch);
        if (returned)
            payment.MarkRefunded("host_settled", DateTimeOffset.UnixEpoch);
        var before = payment.Status;
        payment.ClearDomainEvents();

        var cash = payment.SplitOffHandReceipt("subject:desk:1", "{}", DateTimeOffset.UnixEpoch.AddHours(1));

        Assert.Equal((SettlementKind.Cash, before, "cash", "subject:desk:1"), (cash.Kind, cash.Status, cash.AcceptedMethod, cash.ProviderOrderRef));
        Assert.Null(cash.Provider);
        Assert.Equal((PaymentStatus.RefundOwed, RefundOwedReason.PaidTwice), (payment.Status, payment.RefundReason));
        Assert.Null(payment.AcceptedAt);
        Assert.Null(payment.RefundedAt);
        Assert.False(payment.IsAcceptedByHandOverOnlineCheckout);
        Assert.Single(payment.DomainEvents.OfType<PaymentRefundOwed>());
        Assert.Equal(before is PaymentStatus.RefundOwed ? 1 : 0, cash.DomainEvents.Count);
    }

    [Fact]
    public void FollowHandReceipt_MovesOnlyARefundOfThatRow()
    {
        var charge = Payment.Create(TenantId.New(), OrderId.New(), Client, "ref-follow", 35000, "Yin", provider: PaymentProvider.LiqPay);
        charge.Accept("cash", DateTimeOffset.UnixEpoch);
        var refund = Payment.CreateRefundAttempt(charge.TenantId, charge.OrderId, charge, 10000, "ref-follow-r", "host", DateTimeOffset.UnixEpoch);
        var cash = PaymentId.New();

        refund.FollowHandReceipt(PaymentId.New(), cash);
        Assert.Equal(charge.Id, refund.RefundOfPaymentId);
        refund.FollowHandReceipt(charge.Id, cash);
        Assert.Equal(cash, refund.RefundOfPaymentId);
    }
}
