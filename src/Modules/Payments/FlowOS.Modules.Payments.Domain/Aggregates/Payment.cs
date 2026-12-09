// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

public sealed class Payment : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public PaymentId Id { get; private set; }
    public TenantId TenantId { get; private set; }

    // ADR-0017 — the order this row settles. What used to be a string derived from the booking is now two
    // separate things: this identity, and the provider-facing reference below.
    public OrderId OrderId { get; private set; }

    // The string a provider hands back on its callback, unique per tenant (uq_payments_tenant_order_id).
    // It is the ONLY identifier in this aggregate that ever leaves FlowOS, and it is never rewritten once
    // assigned — DEC-070 rejected re-pointing it precisely because an in-flight callback is matched on it.
    public string ProviderOrderRef { get; private set; } = string.Empty;

    public SettlementKind Kind { get; private set; }
    public PaymentClientId ClientId { get; private set; }
    public long AmountKopecks { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public PaymentStatus Status { get; private set; }
    public string? CallbackData { get; private set; }
    public string? FailureCode { get; private set; }
    public string? ClientDisplayName { get; private set; }
    public MonobankInvoiceId? MonobankInvoiceId { get; private set; }

    // #5582 follow-up — carried on the ROW, not only on the MonobankInvoiceCreated event this repository
    // never replays. Before this, a Pending monobank attempt had no way to be RESUMED the way
    // ResumeLiqPayCheckoutHandler resumes LiqPay's re-signed payload: the invoice's hosted page is
    // monobank's own URL, minted once at creation and never reconstructible from the invoice id alone. A
    // payer retrying within the invoice's own live window (validity = 3600 at monobank) was refused
    // outright rather than handed the SAME still-payable page back — the correct answer was sitting one
    // field away the whole time.
    public string? MonobankPageUrl { get; private set; }

    /// <summary>How long a Monobank invoice accepts a payment from its creation (the client sends <c>validity = 3600</c>).</summary>
    public static readonly TimeSpan MonobankInvoiceValidity = TimeSpan.FromSeconds(3600);

    /// <summary>
    /// #10937 B5 — whether the payer can still pay THIS attempt on the hosted page it was handed: a Monobank charge with a stored page, inside the invoice's validity, that is Pending, or Failed
    /// and not yet lapsed (a declined card is retried on the same invoice; the lapse has already released the seat). While it is true, a second invoice must not be minted for the same order —
    /// two live invoices are the double charge — and the same page is handed back instead.
    /// </summary>
    public bool IsMonobankInvoiceStillPayable(DateTimeOffset now) =>
        Provider is PaymentProvider.Monobank
        && Kind is SettlementKind.Charge
        && !string.IsNullOrEmpty(MonobankPageUrl)
        && now < CreatedAt + MonobankInvoiceValidity
        && (Status is PaymentStatus.Pending || (Status is PaymentStatus.Failed && FailureLapsedAt is null));
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public string? AcceptedMethod { get; private set; }
    public DateTimeOffset? RefundedAt { get; private set; }
    public string? RefundReason { get; private set; }
    public DateTimeOffset? RefundOwedAt { get; private set; }

    // D52-X69a (#12188) — how much of this charge is owed back when it is LESS than the whole of it (a class moved to a cheaper one returns the difference); null = the whole charge, as for every other reason.
    public long? RefundOwedKopecks { get; private set; }

    public long RefundDueKopecks => RefundOwedKopecks ?? AmountKopecks;

    // #12298 — only the cancelled booking turns a difference still owed into the whole charge; any other report on such a row changes nothing.
    public bool IsWidenedBy(string reason) => IsOwedInPart && reason == RefundOwedReason.BookingCancelled;

    // #12298 — owed back for the difference only: returning it leaves the rest of the charge paying for the class, so the row is never Refunded as a whole.
    public bool IsOwedInPart => Status is PaymentStatus.RefundOwed && RefundDueKopecks < AmountKopecks;

    // D52-X17 / #11261 — when the host kept a late settlement (RefundOwed → Completed through CreditLateSettlement); null for every other row. The marker that makes the credit idempotent.
    public DateTimeOffset? CreditedAt { get; private set; }
    public DateTimeOffset? ExpiredAt { get; private set; }

    // #3832 / owner ruling on #3845 — when this REFUSED attempt's grace window ran out, if it ever did.
    // Idempotency only: the sweep that lapses stale refusals is at-least-once and must be able to see the
    // same row twice without raising a second event. Deliberately NOT a status change — see LapseAfterFailure.
    public DateTimeOffset? FailureLapsedAt { get; private set; }

    // DEC-069-A (#3419) — which real-money provider settled this row. Nullable because Cash/Comp/WriteOff
    // rows never touch a provider. Set at Create time for a Charge row going forward; existing rows are
    // backfilled once, deterministically, from MonobankInvoiceId — see the migration. Once set, refund
    // dispatch must read THIS field, never fall back to the MonobankInvoiceId-nullability heuristic.
    public PaymentProvider? Provider { get; private set; }

    // DEC-069-A (#3419) — set only on a SettlementKind.Refund row: the charge row it is reversing. A plain
    // field, not a navigation property, matching how OrderId/ProviderOrderRef already model relationships
    // in this aggregate (Payment is its own aggregate root; it does not load its sibling rows).
    public PaymentId? RefundOfPaymentId { get; private set; }

    // DEC-069-A (#3419) ruling #5 — how a Refunded row got there: a real provider call, or a host
    // attesting it happened out of band. Only set once the row is Refunded.
    public RefundSource? RefundSourceKind { get; private set; }
    public string? RefundActorId { get; private set; }

    // #10937 layer 7 — set only on a Refund-kind attempt the provider could not confirm for the configured time: the status sweep no longer asks about it and the host chooses
    // «Повернення пройшло» / «Не пройшло». It is what the sweep's filter and the host's row read; the choice itself is RefundActorId plus the attempt's own final status and time.
    public DateTimeOffset? RefundUnconfirmedAt { get; private set; }
    // #12415 (D52-X72) — on a refund attempt: what the bank says it returned when that is not what was asked, and, once the host has recorded the bank's figure, what had been asked.
    public long? ReportedRefundKopecks { get; private set; }
    public long? AskedRefundKopecks { get; private set; }
    // #12415 (D52-X73 п. 2) — the bank said the refund was made and named no sum in UAH: the status sweep keeps asking, flagged or not, until it does or says otherwise.
    public bool RefundSuccessWithoutAmount { get; private set; }
    // No sum in UAH known at all: nothing says what left, so nothing may be recorded as made.
    public bool RefundAmountUnknown => RefundSuccessWithoutAmount && ReportedRefundKopecks is null;
    public string? RefundProviderTransactionReference { get; private set; }

    // #2872 — the in-person terminal operation handle, recorded when the charge is handed to the terminal app
    // and kept so the bank's answer can be correlated across the app-to-app round-trip: PrivatBank's token.php
    // JWT (check.php/reverse.php), or monobank Tap-to-Phone's deeplink id, which FlowOS mints (#6407). Null for
    // every non-POS payment.
    public PosOperationToken? PosOperationToken { get; private set; }

    // #11072 — the trailing digits of the card the provider says it charged, as far as the provider discloses them (monobank: four; LiqPay's sender_card_mask2: two).
    // Set once, when the provider confirms the charge; null for a cash, terminal-by-staff, membership or old row. Never logged and never longer than four digits.
    public string? CardLastDigits { get; private set; }

    // #11962 — the analytics visitor of an online checkout whose payer granted analytics consent; null otherwise. Read by the
    // server-side conversion on completion, cleared by Erase.
    public string? ConversionClientId { get; private set; }

    public string? ConversionSessionId { get; private set; }

    public bool ConversionAdConsent { get; private set; }

    public ConversionVisitor? ConversionVisitor =>
        ConversionClientId is { } clientId ? new ConversionVisitor(clientId, ConversionSessionId, ConversionAdConsent) : null;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    [ExemptFromMoneyTransitionCoverage("persistence lifecycle hook, not a domain transition")]
    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Payment() { }

    private Payment(PaymentId id, TenantId tenantId, OrderId orderId, string providerOrderRef,
        SettlementKind kind, PaymentClientId clientId, long amountKopecks, string description,
        string? clientDisplayName, PaymentProvider? provider, PaymentId? refundOfPaymentId, DateTimeOffset createdAt)
    {
        Id = id; TenantId = tenantId; OrderId = orderId; ProviderOrderRef = providerOrderRef;
        Kind = kind; ClientId = clientId;
        AmountKopecks = amountKopecks; Description = description;
        ClientDisplayName = clientDisplayName;
        Provider = provider; RefundOfPaymentId = refundOfPaymentId;
        Status = PaymentStatus.Pending; CreatedAt = createdAt;
    }

    public static Payment Create(TenantId tenantId, OrderId orderId, PaymentClientId clientId,
        string providerOrderRef, long amountKopecks, string description,
        SettlementKind kind = SettlementKind.Charge, string? clientDisplayName = null,
        PaymentProvider? provider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerOrderRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        // ADR-0017 — a zero-amount row is a legitimate settlement for every kind that moves NO money: a
        // comp of a free class is exactly that, and the old blanket `<= 0` guard is what made it
        // impossible to record one, leaving a host-added participant indistinguishable from an abandoned
        // checkout (#3416). A charge of nothing is still meaningless, so that case keeps its guard.
        if (amountKopecks < 0)
            throw new InvalidOperationException("payment.amount_invalid");

        if (amountKopecks == 0 && kind is SettlementKind.Charge or SettlementKind.Cash)
            throw new InvalidOperationException("payment.amount_invalid");

        var now = DateTimeOffset.UtcNow;
        var payment = new Payment(PaymentId.New(), tenantId, orderId, providerOrderRef, kind, clientId,
            amountKopecks, description, clientDisplayName, provider, refundOfPaymentId: null, now);
        payment._events.Add(new PaymentCreated(tenantId, payment.Id, providerOrderRef, clientId, amountKopecks, description, now, provider, payment.Kind));
        return payment;
    }

    // DEC-069-A (#3419) — a provider refund attempt, modelled as its own SettlementKind.Refund row against
    // the SAME order (ADR-0017/DEC-072 ledger shape), never as a mutation of the charge row it reverses.
    // `originalPayment` supplies the Provider to dispatch to and the RefundOfPaymentId back-reference;
    // whether `amountKopecks` fits within what the ledger has not yet returned is the caller's job (the
    // handler, which has loaded the full ledger) — this factory knows its own row and the charge it reverses,
    // so it refuses a charge that never settled and an amount above that charge's own (#8692).
    public static Payment CreateRefundAttempt(TenantId tenantId, OrderId orderId, Payment originalPayment,
        long amountKopecks, string providerOrderRef, string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(originalPayment);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerOrderRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (amountKopecks <= 0)
            throw new InvalidOperationException("payment.amount_invalid");

        if (originalPayment.Kind is not (SettlementKind.Charge or SettlementKind.Cash)
            || originalPayment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed))
            throw new InvalidOperationException("payment.refund_requires_completed");

        if (originalPayment.Provider is null)
            throw new InvalidOperationException("payment.refund_provider_unknown");

        if (amountKopecks > originalPayment.AmountKopecks)
            throw new InvalidOperationException("payment.refund_amount_invalid");

        var payment = new Payment(PaymentId.New(), tenantId, orderId, providerOrderRef, SettlementKind.Refund,
            originalPayment.ClientId, amountKopecks, reason, originalPayment.ClientDisplayName,
            originalPayment.Provider, originalPayment.Id, now);
        payment._events.Add(new PaymentCreated(tenantId, payment.Id, providerOrderRef, payment.ClientId,
            amountKopecks, reason, now, payment.Provider, payment.Kind));
        return payment;
    }

    // #5883 — a refund the host has ALREADY paid out of band (cash at the desk, a transfer from the
    // studio's own account) and now records. Same ledger shape as CreateRefundAttempt — its own
    // SettlementKind.Refund row against the same order, never a mutation of the charge it reverses — but
    // no provider was called and none will answer, so it is born Completed: there is no in-flight state
    // for a reconciliation worker to resolve. RefundActorId/RefundSourceKind mark it as attested by a
    // human, the same way MarkRefundedManually does, so a report never reads it as provider-confirmed.
    // Whether `amountKopecks` fits the order's over-settled amount is the handler's job; this factory knows
    // its own row and the charge it reverses, and refuses an amount above that charge's own (#8692).
    [ExemptFromMoneyTransitionCoverage(
        "a refund row born Completed: money leaving, recorded after the fact (Kind is Refund by construction); " +
        "excluded from money-IN and from abandonment by definition")]
    public static Payment CreateRecordedRefund(TenantId tenantId, OrderId orderId, Payment originalPayment,
        long amountKopecks, string providerOrderRef, string reason, string actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(originalPayment);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerOrderRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);

        if (amountKopecks <= 0)
            throw new InvalidOperationException("payment.amount_invalid");

        if (originalPayment.Kind is not (SettlementKind.Charge or SettlementKind.Cash)
            || originalPayment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            throw new InvalidOperationException("payment.refund_requires_completed");

        if (amountKopecks > originalPayment.AmountKopecks)
            throw new InvalidOperationException("payment.refund_amount_invalid");

        var payment = new Payment(PaymentId.New(), tenantId, orderId, providerOrderRef, SettlementKind.Refund,
            originalPayment.ClientId, amountKopecks, reason, originalPayment.ClientDisplayName,
            originalPayment.Provider, originalPayment.Id, now);
        payment._events.Add(new PaymentCreated(tenantId, payment.Id, providerOrderRef, payment.ClientId,
            amountKopecks, reason, now, payment.Provider, payment.Kind));

        // The same transition a provider-confirmed refund makes, so there is exactly one way a refund row
        // reaches Completed.
        payment.MarkRefundConfirmed(now);
        payment.RefundReason = reason;
        payment.RefundedAt = now;
        payment.RefundSourceKind = RefundSource.ManualReconciliation;
        payment.RefundActorId = actorId;
        return payment;
    }

    // #3417 — the states an AUTHORITATIVE settlement may still act on.
    //
    // Expired is here on purpose, and it is the load-bearing half of the fix. The reaper marks a payment
    // Expired because no callback arrived in time — that is a presumption about an abandoned checkout,
    // never a fact about the money, and the provider is the only authority on whether the charge went
    // through. If expiry closed the row for good, a charge that SUCCEEDED at the bank and whose callback
    // landed late would be rejected forever, and the studio would have taken money FlowOS denies having.
    // Expiry must be cheap to undo, or it is worse than the deadlock it replaces.
    //
    // Deliberately NOT extended to AttachMonobankInvoice / InitiatePosCharge: those START a charge, and a
    // lapsed row is not somewhere to start one. Settling an expired attempt is recovery; opening a new
    // attempt on it would resurrect a checkout the student walked away from.
    //
    // Public because the application layer needs the same question answered: ProcessLiqPayCallbackHandler
    // short-circuits repeat callbacks BEFORE reaching the aggregate, and if it decided settleability from
    // its own copy of this list the two would drift — silently, in the direction of dropping a real
    // payment. One predicate, asked in both places.
    public bool IsSettleable => Status is PaymentStatus.Pending or PaymentStatus.Expired;

    // #12365 — the host took the money by hand while the online page was still open (the #6442 escape): the row holds THAT receipt, so nothing the provider
    // says about its own invoice describes it. «online» is the one method that means the host confirmed the provider's own money.
    public bool IsAcceptedByHandOverOnlineCheckout =>
        Kind is SettlementKind.Charge
        && Provider is PaymentProvider.Monobank or PaymentProvider.LiqPay
        && AcceptedAt is not null
        && AcceptedMethod is not "online";

    // #12365 — the provider confirms the online money of a checkout the host had accepted by hand: two sums for one order. The ONLINE money stays on this row (it holds the
    // provider's reference, so its refund goes to the provider) and is owed back; everything the row said about the hand-taken money — accepted, owed back, returned — moves
    // to the cash row this returns, which the caller saves in the same unit of work. No second PaymentAccepted: that receipt was announced when the host took it.
    [ExemptFromMoneyTransitionCoverage("moves an already announced hand receipt to its own row and records the provider's second sum as owed back; never a first settlement of what the order asked for")]
    public Payment SplitOffHandReceipt(string cashOrderRef, string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cashOrderRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        if (!IsAcceptedByHandOverOnlineCheckout)
            throw new InvalidOperationException("payment.invalid_transition");

        var cash = new Payment(PaymentId.New(), TenantId, OrderId, cashOrderRef, SettlementKind.Cash, ClientId, AmountKopecks, Description,
            ClientDisplayName, provider: null, refundOfPaymentId: null, AcceptedAt!.Value)
        {
            Status = Status,
            AcceptedAt = AcceptedAt,
            AcceptedMethod = AcceptedMethod,
            RefundReason = RefundReason,
            RefundOwedAt = RefundOwedAt,
            RefundOwedKopecks = RefundOwedKopecks,
            RefundedAt = RefundedAt,
            RefundSourceKind = RefundSourceKind,
            RefundActorId = RefundActorId,
            RefundProviderTransactionReference = RefundProviderTransactionReference,
        };
        // The refund still owed on the hand money is now this row's, so the host's item has to point at it.
        if (cash.Status is PaymentStatus.RefundOwed)
            cash._events.Add(new PaymentRefundOwed(TenantId, cash.Id, cash.ProviderOrderRef, cash.RefundReason ?? RefundOwedReason.BookingCancelled, now, ClientId.AsPlatformActorId));

        Status = PaymentStatus.RefundOwed;
        CallbackData = callbackData;
        CompletedAt = now;
        AcceptedAt = null;
        AcceptedMethod = null;
        RefundReason = RefundOwedReason.PaidTwice;
        RefundOwedAt = now;
        RefundOwedKopecks = null;
        RefundedAt = null;
        RefundSourceKind = null;
        RefundActorId = null;
        RefundProviderTransactionReference = null;
        _events.Add(new PaymentRefundOwed(TenantId, Id, ProviderOrderRef, RefundOwedReason.PaidTwice, now, ClientId.AsPlatformActorId));
        return cash;
    }

    // #12365 — a refund already made against the hand-taken money follows it to its cash row.
    [ExemptFromMoneyTransitionCoverage("re-points the charge a refund row reverses; touches no money state")]
    public void FollowHandReceipt(PaymentId onlineRow, PaymentId cashRow)
    {
        if (Kind is SettlementKind.Refund && RefundOfPaymentId == onlineRow)
            RefundOfPaymentId = cashRow;
    }

    // #3417 — the in-flight window ran out with no callback. Pending is transient, not absorbing
    // (INV-PAY-016): until this existed, an abandoned checkout, a provider outage or a swallowed webhook
    // left a row Pending forever, and RotatePaymentProviderCredentialHandler's Pending count (INV-PAY-012,
    // provider-scoped since #4073) turned that row into a permanent block on the credential change that
    // was often the only thing that would have let the payment complete (#3408).
    //
    // Idempotent: at-least-once sweeping must be able to see the same stale row twice.
    [EndsWithoutMoney(typeof(PaymentExpired))]
    public void Expire(DateTimeOffset now)
    {
        if (Status is PaymentStatus.Expired)
            return;

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Expired;
        ExpiredAt = now;
        _events.Add(new PaymentExpired(TenantId, Id, ProviderOrderRef, now, Provider, Kind));
    }

    // #3832 / owner ruling on #3845 — the grace window after a REFUSAL has run out.
    //
    // A refusal is not abandonment. The client is standing at the checkout when their card is declined and
    // typically reaches for a second one within seconds; releasing the seat on the spot takes it from
    // someone who is actively trying to pay, and — because cancelling a booking voids its order
    // (PaymentRefundOwedOnBookingCancellationHandler) and a voided order reads as settled — leaves the
    // retry they are about to press refused with payment.order_already_settled. So the refusal starts a
    // clock instead, and only its expiry costs the seat: «grace окно мне кажется оптимальным».
    //
    // WHY THIS IS NOT `Expire()` WIDENED TO ACCEPT `Failed`, which is the obvious shortcut:
    //   · the host's money view reads STATUS. A declined card that silently becomes "expired" tells the
    //     studio the client drifted off when in fact their bank refused them — the one fact a host needs
    //     to know to say anything useful to that client.
    //   · `IsSettleable` is `Pending or Expired`, so relabelling would make a refused row settleable
    //     again: a late "success" would then land on a charge the client was already told had failed.
    // The row therefore stays `Failed`, keeps its FailureCode, and only records that its grace elapsed.
    //
    // Idempotent, because the sweep is at-least-once: a second pass finds FailureLapsedAt set and returns
    // without raising a second event.
    [ExemptFromMoneyTransitionCoverage(
        "records the grace window elapsing on an already-Failed row; the abandonment already happened " +
        "when the row went Failed, so this is not itself a settlement or an abandonment")]
    public void LapseAfterFailure(DateTimeOffset now)
    {
        if (FailureLapsedAt is not null)
            return;

        if (Status != PaymentStatus.Failed)
            throw new InvalidOperationException("payment.invalid_transition");

        FailureLapsedAt = now;
        _events.Add(new PaymentAbandonmentLapsed(TenantId, Id, ProviderOrderRef, now, Provider));
    }

    // #5084 — a REFUND ATTEMPT is not acceptable, and `IsSettleable` alone could not say so. Accept
    // records that money was RECEIVED; a SettlementKind.Refund row exists to send money OUT, so
    // accepting one writes the opposite of what happened into the ledger and the order's outstanding
    // arithmetic reads it as an inbound settlement.
    //
    // It was reachable because a refund attempt is `Pending` by construction (CreateRefundAttempt saves
    // the row before the provider call), and `Pending` was doing duty as a proxy for "a charge awaiting
    // confirmation" in three places at once — this guard, the host's pending-payments query, and the
    // sheet that renders it. The proxy stopped holding when #3419 gave a refund attempt its own row.
    //
    // Guarded here rather than only in the query, because this is an invariant of the aggregate and the
    // query is a filter on what a host is SHOWN. A refund attempt's lifecycle is MarkRefundConfirmed /
    // MarkRefundRejected; Accept has no meaning on it from any caller.
    //
    // Only Refund, deliberately. Cash, Comp and CreditOwed all reach Accept legitimately, each from its
    // own creating command (RecordOfflinePayment, RecordComp, RepointOrderSubject) — checked one by one
    // rather than assumed, because the sibling of this bug was an enumeration claimed exhaustive after
    // one alternative was examined.
    [SettlesMoneyIn(typeof(PaymentAccepted))]
    public void Accept(string method, DateTimeOffset now, PlatformActorId? confirmedBy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(method);

        if (Kind is SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_not_acceptable");

        if (!IsSettleable)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Accepted;
        AcceptedAt = now;
        AcceptedMethod = method;
        _events.Add(new PaymentAccepted(TenantId, Id, ProviderOrderRef, method, now, Provider, confirmedBy));
    }

    // #8692 (AUD-PAYM-001) — Accept refuses a Refund-kind row (#5084); every other transition that records
    // money IN or the refusal of a charge is refused the same way. A Refund row sends money OUT and has its
    // own lifecycle (MarkRefundConfirmed / MarkRefundRejected / InitiatePosRefund). Without this, a refund
    // attempt's id fed to a charge callback settled the refund as a charge: PaymentCompleted (money received)
    // instead of PaymentRefundConfirmed, with the original charge left RefundOwed. Before the idempotent
    // early-returns, so a replayed charge answer cannot be swallowed as "already handled" either.
    private void RequireChargeKind()
    {
        if (Kind is SettlementKind.Refund)
            throw new InvalidOperationException("payment.invalid_transition");
    }

    [SettlesMoneyIn(typeof(PaymentCompleted))]
    public void MarkCompleted(string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        RequireChargeKind();

        if (!IsSettleable)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Completed;
        CallbackData = callbackData;
        CompletedAt = now;
        _events.Add(new PaymentCompleted(TenantId, Id, ProviderOrderRef, now));
    }

    [ExemptFromMoneyTransitionCoverage("records the payer's consented analytics visitor on a charge attempt; it neither settles nor abandons money")]
    public void RecordConversionVisitor(ConversionVisitor visitor)
    {
        // A charge attempt only: a refund or a recorded settlement is not a checkout a visitor walked through.
        if (Kind is not SettlementKind.Charge || IsClientErased || string.IsNullOrWhiteSpace(visitor.ClientId))
            return;

        ConversionClientId = visitor.ClientId;
        ConversionSessionId = visitor.SessionId;
        ConversionAdConsent = visitor.AdConsent;
    }

    [ExemptFromMoneyTransitionCoverage("records a display fact of an already settled charge; it neither settles nor abandons money")]
    public void RecordCardLastDigits(string? digits)
    {
        // An erased payment has no person left to belong to (#9009), so a callback that lands after the erasure stores nothing.
        if (Kind is SettlementKind.Refund || CardLastDigits is not null || IsClientErased)
            return;

        if (Status is not (PaymentStatus.Completed or PaymentStatus.RefundOwed))
            return;

        if (digits is not { Length: >= 2 and <= 4 } || !digits.All(char.IsAsciiDigit))
            return;

        CardLastDigits = digits;
    }

    [EndsWithoutMoney(typeof(PaymentFailed))]
    public void MarkFailed(string failureCode, string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        RequireChargeKind();

        if (!IsSettleable)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
        CallbackData = callbackData;
        FailedAt = now;
        _events.Add(new PaymentFailed(TenantId, Id, ProviderOrderRef, failureCode, now));
    }

    [ExemptFromMoneyTransitionCoverage("starts a charge; carries no settlement or abandonment status change")]
    public void AttachMonobankInvoice(MonobankInvoiceId invoiceId, string pageUrl, DateTimeOffset now)
    {
        // A Refund row sends money out and is never collected through an invoice (#9077); the Monobank transitions refuse it too, this keeps it from carrying one at all.
        if (Kind is SettlementKind.Refund)
            throw new InvalidOperationException("payment.invoice_attach_requires_charge_kind");

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        MonobankInvoiceId = invoiceId;
        MonobankPageUrl = pageUrl;
        _events.Add(new MonobankInvoiceCreated(TenantId, Id, ProviderOrderRef, invoiceId, pageUrl, now));
    }

    [SettlesMoneyIn(typeof(MonobankPaymentCompleted))]
    public void MarkCompletedByMonobank(string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        RequireChargeKind();

        if (!IsSettleable)
            return; // idempotent — same invoiceId, already processed

        if (MonobankInvoiceId is null)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Completed;
        CallbackData = callbackData;
        CompletedAt = now;
        _events.Add(new MonobankPaymentCompleted(TenantId, Id, ProviderOrderRef, MonobankInvoiceId.Value, now));
    }

    [EndsWithoutMoney(typeof(MonobankPaymentFailed))]
    public void MarkFailedByMonobank(string failureCode, string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        RequireChargeKind();

        if (!IsSettleable)
            return; // idempotent

        if (MonobankInvoiceId is null)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
        CallbackData = callbackData;
        FailedAt = now;
        _events.Add(new MonobankPaymentFailed(TenantId, Id, ProviderOrderRef, MonobankInvoiceId.Value, failureCode, now));
    }

    // #5060 — monobank does not guarantee webhook ordering, and a stale `failure` delivered before a
    // fresher `success` for the same invoice used to be swallowed permanently: `MarkCompletedByMonobank`
    // no-ops once the row is already terminal (IsSettleable false), so the genuine success vanished and
    // the client was charged with nothing to show. This is NOT that method widened to accept `Failed` as
    // a starting state, for the same reason `LapseAfterFailure` is not `Expire()` widened (see that
    // comment above). THE REST OF THIS COMMENT DESCRIBES THE ROW AFTER THE LAPSE (#10908: inside the grace window nothing has been
    // undone and the success completes the payment, see below): by then a refusal already had CONSEQUENCES by the time a late success can arrive — the
    // seat was released or the membership purchase cancelled and its order voided — both, since #6426,
    // gated on the SAME grace window this row's own LapseAfterFailure raises
    // (SeatReleaseOnAbandonmentLapseHandler / MembershipPurchaseOnAbandonmentLapsedHandler) — and neither
    // is walked back here. Flipping straight to Completed would tell the studio a seat is filled that may
    // already be sold to someone else. The money is real, so the row goes to RefundOwed instead: settled, but owed
    // back, exactly like any other row this studio cannot honour (INV-PAY-016 addendum, DEC-112).
    [ExemptFromMoneyTransitionCoverage(
        "after the grace lapse lands the row in RefundOwed, not Completed/Accepted — money is real but immediately owed back, " +
        "not a first-time settlement; inside the grace it completes through MarkCompleted*, which carries the settlement coverage itself")]
    // #10908 — returns true when the success landed INSIDE the grace window (FailureLapsedAt still null) and the row went
    // Completed through the ordinary path; false when it went to RefundOwed (after the lapse) or was a replay that changed nothing.
    public bool MarkCompletedByMonobankAfterFailure(string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        // Idempotent: a replay that finds the row already moved on (RefundOwed from this same call, or
        // anything else) is the ordinary at-least-once case, not an error.
        if (Status != PaymentStatus.Failed)
            return false;

        if (MonobankInvoiceId is null)
            throw new InvalidOperationException("payment.invalid_transition");

        if (FailureLapsedAt is null)
        {
            ReopenWithinFailureGrace();
            MarkCompletedByMonobank(callbackData, now);
            return true;
        }

        var supersededFailureCode = FailureCode ?? string.Empty;

        Status = PaymentStatus.RefundOwed;
        CallbackData = callbackData;
        CompletedAt = now;
        RefundReason = RefundOwedReason.LateSettlementAfterFailure;
        RefundOwedAt = now;
        _events.Add(new MonobankPaymentSettledAfterFailure(
            TenantId, Id, ProviderOrderRef, MonobankInvoiceId.Value, supersededFailureCode, now));
        return false;
    }

    // #5886 — the LiqPay mirror of MarkCompletedByMonobankAfterFailure directly above, for the identical
    // reason (#5060's argument applies verbatim: LiqPay's callback delivery carries no ordering guarantee
    // either). Before this existed, ProcessLiqPayCallbackHandler's IsSettleable guard simply returned on a
    // Failed row with no event, no log line, nothing — the mirror gap #5886 names. No MonobankInvoiceId
    // equivalent to null-check: LiqPay has no invoice concept distinct from ProviderOrderRef.
    [ExemptFromMoneyTransitionCoverage(
        "after the grace lapse lands the row in RefundOwed, not Completed/Accepted — money is real but immediately owed back, " +
        "not a first-time settlement; inside the grace it completes through MarkCompleted*, which carries the settlement coverage itself")]
    // #10908 — same contract as the Monobank mirror: true when completed inside the grace window, false for RefundOwed / a replay.
    public bool MarkCompletedByLiqPayAfterFailure(string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        // Idempotent: a replay that finds the row already moved on (RefundOwed from this same call, or
        // anything else) is the ordinary at-least-once case, not an error.
        if (Status != PaymentStatus.Failed)
            return false;

        if (FailureLapsedAt is null)
        {
            ReopenWithinFailureGrace();
            MarkCompleted(callbackData, now);
            return true;
        }

        var supersededFailureCode = FailureCode ?? string.Empty;

        Status = PaymentStatus.RefundOwed;
        CallbackData = callbackData;
        CompletedAt = now;
        RefundReason = RefundOwedReason.LateSettlementAfterFailure;
        RefundOwedAt = now;
        _events.Add(new LiqPayPaymentSettledAfterFailure(
            TenantId, Id, ProviderOrderRef, supersededFailureCode, now));
        return false;
    }

    // #10908 — inside the grace window nothing the failure implied has been undone (the seat release and the membership
    // cancellation wait for PaymentAbandonmentLapsed, #6426), so a success is an ordinary success and goes through the ordinary
    // Completed path with its guards (voided order, over-settlement). FailedAt and FailureCode stay as the record of the refusal.
    private void ReopenWithinFailureGrace()
    {
        RequireChargeKind();
        Status = PaymentStatus.Pending;
    }

    // #2872 — the in-person terminal charge (PrivatBank «Термінал», monobank Tap-to-Phone — #6407) is realtime
    // and BANK-CONFIRMED, so it models like the online (Monobank) flow and NOT the manual Accept: Create
    // (Pending) → record the operation handle as the terminal handoff starts → MarkPosChargeCompleted/Failed on
    // the bank's answer. The order must NOT be fulfilled before completion — a token in flight is not money received.
    [ExemptFromMoneyTransitionCoverage("opens the POS handoff; no settlement or abandonment status change")]
    public void InitiatePosCharge(PosOperationToken token, DateTimeOffset now)
    {
        RequireChargeKind();

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        if (PosOperationToken is not null)
            throw new InvalidOperationException("payment.pos_charge_already_initiated");

        PosOperationToken = token;
        _events.Add(new PosChargeInitiated(TenantId, Id, ProviderOrderRef, now));
    }

    [SettlesMoneyIn(typeof(PosChargeCompleted))]
    public void MarkPosChargeCompleted(string bankReference, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bankReference);

        RequireChargeKind();

        // Idempotent: check.php can be polled more than once, and a terminal state is sticky — a late
        // result never flips an already-settled charge. Expired is not settled, only presumed (#3417).
        if (!IsSettleable)
            return;

        if (PosOperationToken is null)
            throw new InvalidOperationException("payment.pos_charge_not_initiated");

        Status = PaymentStatus.Completed;
        CallbackData = bankReference;
        CompletedAt = now;
        _events.Add(new PosChargeCompleted(TenantId, Id, ProviderOrderRef, now));
    }

    // #10905 (audit H5) — the terminal rail's mirror of MarkCompletedByMonobankAfterFailure, for the same reason: a POS charge the bank
    // reported failed is Failed and its consequences may already have run, then the bank's own status read says the money did move.
    // MarkPosChargeCompleted no-ops on a Failed row (IsSettleable is false), so that success used to vanish with no event, no log, no item.
    // The money is real. After the grace lapse the seat may be sold on, so the row goes to RefundOwed; INSIDE the grace window (FailureLapsedAt still null) nothing the refusal implied has been undone, so — as for the monobank
    // and LiqPay mirrors since #10908 — the success completes the payment through the ordinary path (#11263).
    [ExemptFromMoneyTransitionCoverage(
        "after the grace lapse lands the row in RefundOwed, not Completed/Accepted — money is real but immediately owed back, " +
        "not a first-time settlement; inside the grace it completes through MarkPosChargeCompleted, which carries the settlement coverage itself")]
    public void MarkPosChargeCompletedAfterFailure(string bankReference, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bankReference);

        RequireChargeKind();

        if (Status != PaymentStatus.Failed)
            return;

        if (PosOperationToken is null)
            throw new InvalidOperationException("payment.pos_charge_not_initiated");

        if (FailureLapsedAt is null)
        {
            ReopenWithinFailureGrace();
            MarkPosChargeCompleted(bankReference, now);
            return;
        }

        Status = PaymentStatus.RefundOwed;
        CallbackData = bankReference;
        CompletedAt = now;
        RefundReason = RefundOwedReason.LateSettlementAfterFailure;
        RefundOwedAt = now;
        _events.Add(new PaymentRefundOwed(TenantId, Id, ProviderOrderRef, RefundOwedReason.LateSettlementAfterFailure, now, ClientId.AsPlatformActorId));
    }

    [EndsWithoutMoney(typeof(PosChargeFailed))]
    public void MarkPosChargeFailed(string failureCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        RequireChargeKind();

        if (!IsSettleable)
            return; // idempotent, same as completion

        if (PosOperationToken is null)
            throw new InvalidOperationException("payment.pos_charge_not_initiated");

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
        FailedAt = now;
        _events.Add(new PosChargeFailed(TenantId, Id, ProviderOrderRef, failureCode, now));
    }

    // D52-X17 / #11261 — «Зарахувати»: the host keeps a payment that arrived after a refusal instead of refunding it. The row held the money since it arrived and the order's own consequences (the booking, the voided order)
    // are the caller's, in one orchestration with this transition; this method states only what the PAYMENT may do — leave RefundOwed for Completed, and only a row that is owed back for exactly this reason. It is not a
    // widening of MarkCompleted* (which require IsSettleable and would raise a first-time settlement again). A replay on an already credited row is silent.
    [ExemptFromMoneyTransitionCoverage(
        "the host attests that a late settlement is kept: RefundOwed to Completed on a row that already held the money — not a first-time settlement, so no consumer of one may run")]
    public void CreditLateSettlement(DateTimeOffset now, IReadOnlyCollection<Payment> settlements, PlatformActorId? confirmedBy = null)
    {
        if (Status == PaymentStatus.Completed && CreditedAt is not null)
            return;

        EnsureLateSettlementCreditable(settlements);

        Status = PaymentStatus.Completed;
        RefundReason = null;
        RefundOwedAt = null;
        CreditedAt = now;
        _events.Add(new LateSettlementCredited(TenantId, Id, ProviderOrderRef, now, confirmedBy));
    }

    // #12069 — what «Зарахувати» needs of the payment, asked by the host's composition BEFORE it gives back a booking or a membership (those saves
    // cannot be undone by this row's refusal) and again by CreditLateSettlement. The order's other settlements are passed in: a refund of THIS
    // charge still Pending (the provider answered Unknown) may yet be confirmed, and one already Completed returned part of the money — keeping
    // the row in either case would grant the seat against money that went back (the cash refund's guard, RefundByChosenWayHandler, #10905 H2).
    [ExemptFromMoneyTransitionCoverage(
        "a precondition check: it changes no state and raises no event, it only refuses")]
    public void EnsureLateSettlementCreditable(IReadOnlyCollection<Payment> settlements)
    {
        if (Status != PaymentStatus.RefundOwed || RefundReason != RefundOwedReason.LateSettlementAfterFailure)
            throw new InvalidOperationException("payment.credit_requires_late_settlement");

        var refunds = settlements.Where(p => p.Kind is SettlementKind.Refund && p.RefundOfPaymentId == Id).ToList();
        if (refunds.Any(p => p.Status is PaymentStatus.Pending))
            throw new InvalidOperationException("payment.refund_already_pending");
        if (refunds.Any(p => p.Status is PaymentStatus.Completed))
            throw new InvalidOperationException("payment.credit_requires_late_settlement");
    }

    // #3444 — the host's settle action reaches a row AFTER MarkRefundOwed has already moved it to
    // RefundOwed, so that status must be an accepted starting point here too — a settlement that could
    // only ever be refunded before the obligation was recorded is a dock key wired to nothing (it was:
    // RefundPaymentHandler had zero production callers, and this guard is why it could never have had one).
    [ExemptFromMoneyTransitionCoverage(
        "reverses an already-settled row; money going OUT, not a first-time settlement or an abandonment")]
    public void MarkRefunded(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status is not (PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed))
            throw new InvalidOperationException("payment.refund_requires_completed");

        if (IsOwedInPart)
        {
            KeepTheRest();
        }
        else
        {
            Status = PaymentStatus.Refunded;
            RefundReason = reason;
            RefundedAt = now;
            RefundSourceKind = RefundSource.Provider;
        }

        _events.Add(new PaymentRefunded(TenantId, Id, ProviderOrderRef, reason, now));
    }

    // #12367 — the sum a provider says went back is below the charge. Unknown (null) is not partial: only a part that was actually read keeps the row from Refunded.
    public bool IsPartialProviderReturn(long? returnedKopecks) => returnedKopecks is > 0 and var returned && returned < AmountKopecks;

    // #5890 — the provider reported `reversed` for a row FlowOS holds as settled: the money already left
    // (a refund or reversal done in the provider's own dashboard), so this is Refunded, not RefundOwed.
    // Idempotent on redelivery; a row that never settled has nothing to reverse and is left to the
    // caller's failure path.
    [ExemptFromMoneyTransitionCoverage(
        "reverses an already-settled row on the provider's word; money going OUT, not a first-time settlement or an abandonment")]
    public void MarkReversedByProvider(string callbackData, DateTimeOffset now, long? returnedKopecks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        if (Status is PaymentStatus.Refunded || IsAcceptedByHandOverOnlineCheckout)
            return;

        // #12367 — a word that came with a part of the charge returned is not the whole charge leaving: the row is left as it is, never marked Refunded for a sum that did not go back.
        if (IsPartialProviderReturn(returnedKopecks))
            return;

        if (Status is not (PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed))
            throw new InvalidOperationException("payment.refund_requires_completed");

        Status = PaymentStatus.Refunded;
        CallbackData = callbackData;
        RefundReason = RefundOwedReason.ReversedByProvider;
        RefundedAt = now;
        RefundSourceKind = RefundSource.ReportedByProvider;
        _events.Add(new PaymentRefunded(TenantId, Id, ProviderOrderRef, RefundOwedReason.ReversedByProvider, now));
    }

    // DEC-069-A (#3419) ruling #5 — a host attesting the refund happened via the provider's own
    // back-office dashboard, out of band from IRefundProvider. Requires actor identity and a provider
    // transaction reference so the attestation is auditable and distinguishable from a real
    // IRefundProvider confirmation in every report that reads RefundSourceKind.
    [ExemptFromMoneyTransitionCoverage(
        "reverses an already-settled row via out-of-band attestation; not a first-time settlement or an abandonment")]
    public void MarkRefundedManually(string reason, string actorId, string providerTransactionReference, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerTransactionReference);

        if (Status is not (PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed))
            throw new InvalidOperationException("payment.refund_requires_completed");

        // #12298 — a part attested by hand leaves the charge standing; the caller records the part that went back as its own Refund row.
        if (IsOwedInPart)
        {
            KeepTheRest();
        }
        else
        {
            Status = PaymentStatus.Refunded;
            RefundReason = reason;
            RefundedAt = now;
            RefundSourceKind = RefundSource.ManualReconciliation;
            RefundActorId = actorId;
            RefundProviderTransactionReference = providerTransactionReference;
        }

        _events.Add(new PaymentRefundedManually(TenantId, Id, ProviderOrderRef, reason, actorId, providerTransactionReference, now));
    }

    // #12298 — back to what the charge was before the difference was owed. What went back stays on its own Refund rows, so the balance and any later refund count it.
    private void KeepTheRest()
    {
        Status = CompletedAt is null ? PaymentStatus.Accepted : PaymentStatus.Completed;
        RefundOwedKopecks = null;
        RefundOwedAt = null;
        RefundReason = null;
    }

    // DEC-069 — cancelling the booking this payment funded records the obligation; it makes no
    // provider-side call (#3419's scope). Idempotent: at-least-once outbox delivery must be able to
    // see the same cancellation twice without erroring on the second one.
    //
    // #3824 — reason is a CLOSED set (RefundOwedReason), not a free string: five call sites had already
    // drifted onto five spellings of the same two facts before this guard existed. Enforced here, at the
    // one place every call site passes through, so a sixth spelling fails at the call site that invents
    // it rather than silently widening the set a report has to know about. Checked AFTER the idempotent
    // early-return above it, not before — a replay of an already-RefundOwed row must still no-op per the
    // DEC-069 at-least-once guarantee, whatever reason string a stale or misbehaving caller passes it.
    [ExemptFromMoneyTransitionCoverage(
        "records an already-settled row is now owed back; not itself a first-time settlement or an abandonment")]
    public void MarkRefundOwed(string reason, DateTimeOffset now, long? owedKopecks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (owedKopecks is <= 0 || owedKopecks > AmountKopecks)
            throw new InvalidOperationException("payment.refund_owed_amount_invalid");

        // #12298 — the one thing a row already owed can still become: owed as a WHOLE while it was owed for the difference only (the booking is cancelled before it went back).
        var widens = (owedKopecks is null && IsWidenedBy(reason))
            // #12298 — a second cheaper move before the first difference went back: the same charge now owes both.
            || (reason == RefundOwedReason.TransferDifference && IsOwedInPart && (owedKopecks ?? AmountKopecks) > RefundDueKopecks);
        if (Status is PaymentStatus.RefundOwed && !widens)
            return;

        if (!RefundOwedReason.All.Contains(reason))
            throw new InvalidOperationException("payment.refund_owed_reason_not_recognised");

        if (!widens && Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            throw new InvalidOperationException("payment.refund_owed_requires_completed");

        Status = PaymentStatus.RefundOwed;
        RefundReason = reason;
        RefundOwedAt = now;
        RefundOwedKopecks = owedKopecks;
        _events.Add(new PaymentRefundOwed(TenantId, Id, ProviderOrderRef, reason, now, ClientId.AsPlatformActorId));
    }

    // DEC-069-A (#3419) — the provider confirmed THIS refund-attempt row's money moved. Called on the
    // Refund-kind row itself, never on the charge row it reverses — the charge row stays RefundOwed
    // (ruling #1); whether the order is now fully settled is an application-layer question over the
    // whole ledger, not something this single row can answer.
    [ExemptFromMoneyTransitionCoverage(
        "a refund attempt's own money leaving (Kind is Refund by construction); excluded from money-IN by definition")]
    public void MarkRefundConfirmed(DateTimeOffset now)
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        if (!IsSettleable)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Completed;
        CompletedAt = now;
        _events.Add(new PaymentRefundConfirmed(TenantId, Id, ProviderOrderRef, RefundOfPaymentId!.Value, now));
    }

    // #10937 — a refund attempt that was closed as never opened (RefundFailed, an invented presumption: the bank had not seen the link yet) and that the bank then
    // reports as MADE. The money has left; leaving the row RefundFailed would show the charge still owed and invite a second refund. Only the attempt's own row moves —
    // whether the charge is now fully refunded stays an application-layer question over the ledger, exactly as for MarkRefundConfirmed.
    [ExemptFromMoneyTransitionCoverage(
        "a refund attempt's own money leaving, reported by the bank after the attempt was closed; excluded from money-IN by definition")]
    public void MarkRefundConfirmedAfterClosure(DateTimeOffset now)
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        if (Status is not PaymentStatus.RefundFailed)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Completed;
        CompletedAt = now;
        FailureCode = null;
        FailedAt = null;
        _events.Add(new PaymentRefundConfirmed(TenantId, Id, ProviderOrderRef, RefundOfPaymentId!.Value, now));
    }

    // #12438 (D52-X73 п. 1) — the same attempt, but the bank reports MORE than it asked: nothing settles (#10937), the figure is kept and the space is told once.
    [ExemptFromMoneyTransitionCoverage("keeps the bank's figure beside a closed refund attempt; no money state changes")]
    public void RecordRefundOverReturnedAfterClosure(long kopecks, DateTimeOffset now)
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        if (Status is not PaymentStatus.RefundFailed)
            throw new InvalidOperationException("payment.invalid_transition");

        if (kopecks <= AmountKopecks)
            throw new InvalidOperationException("payment.amount_invalid");

        if ((ReportedRefundKopecks ?? 0) <= AmountKopecks)
            _events.Add(new PaymentRefundBankReturnedMore(TenantId, Id, AmountKopecks, kopecks, now));

        ReportedRefundKopecks = kopecks;
    }

    // DEC-069-A (#3419) — the provider EXPLICITLY rejected this refund attempt (never for a timeout or an
    // ambiguous response — ruling #6 keeps an ambiguous attempt Pending for the reconciliation worker).
    // The original charge row is untouched: it stays RefundOwed so a host can retry the attempt.
    [ExemptFromMoneyTransitionCoverage(
        "a refund attempt's own refusal; the original charge stays untouched, and it lands in RefundFailed, " +
        "not Failed — excluded from abandonment by construction")]
    public void MarkRefundRejected(string failureCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_reject_requires_refund_kind");

        if (!IsSettleable)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.RefundFailed;
        FailureCode = failureCode;
        FailedAt = now;
        _events.Add(new PaymentRefundRejected(TenantId, Id, ProviderOrderRef, RefundOfPaymentId!.Value, failureCode, now));
    }

    // #10937 layer 7 — the provider has not confirmed this refund attempt for as long as the studio allows. Only flags it (the attempt stays Pending and holds the order's refund slot,
    // because the money may have left); the sweep stops asking and the host decides. Idempotent: the first flag keeps its time.
    [ExemptFromMoneyTransitionCoverage("flags a refund attempt for the host's decision; no settlement or abandonment status change")]
    public void MarkRefundUnconfirmed(DateTimeOffset now)
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        if (RefundUnconfirmedAt is not null)
            return;

        if (Status is not PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        RefundUnconfirmedAt = now;
        _events.Add(new PaymentRefundUnconfirmed(TenantId, Id, ProviderOrderRef, RefundOfPaymentId!.Value, now));
    }

    // #12415 — the bank reports the refund made, for another amount than the attempt asked. Nothing settles on that alone: the figure is kept for the host, who decides.
    [ExemptFromMoneyTransitionCoverage("keeps the bank's figure beside a pending refund attempt; no money state changes")]
    public void RecordReportedRefundAmount(long kopecks, DateTimeOffset now)
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        if (Status is not PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        if (kopecks <= 0)
            throw new InvalidOperationException("payment.amount_invalid");

        // D52-X73 п. 1 — the space is told once, when the figure first passes what was asked: the sweep reads the same answer again.
        if (kopecks > AmountKopecks && (ReportedRefundKopecks ?? 0) <= AmountKopecks)
            _events.Add(new PaymentRefundBankReturnedMore(TenantId, Id, AmountKopecks, kopecks, now));

        ReportedRefundKopecks = kopecks;
    }

    [ExemptFromMoneyTransitionCoverage("notes the bank's answer on a pending refund attempt; no money state changes")]
    public void RecordRefundSuccessWithoutAmount()
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        if (Status is not PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        RefundSuccessWithoutAmount = true;
    }

    // #10937 layer 7 — the host looked in the provider's cabinet and the refund WAS made. The same transition a provider confirmation makes, attested by a person
    // (RefundSource.ManualReconciliation, the actor recorded). Only for an attempt flagged unconfirmed: any other attempt is the provider's to confirm.
    [ExemptFromMoneyTransitionCoverage(
        "a refund attempt's own money leaving, attested by the host; excluded from money-IN by definition")]
    public void ConfirmUnconfirmedRefundByHost(string actorId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);

        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_confirm_requires_refund_kind");

        RequireFlaggedPending();

        // #12415 (D52-X73 п. 2) — «Повернення пройшло» only with a sum in UAH: without one the screen has no such key, and a screen drawn before the answer is refused here.
        if (RefundAmountUnknown)
            throw new InvalidOperationException("payment.invalid_transition");

        // #12415 (D52-X72) — the ledger records the money that left: the bank's figure where it named one, never the asked one it did not return.
        if (ReportedRefundKopecks is { } reported && reported != AmountKopecks)
        {
            AskedRefundKopecks = AmountKopecks;
            AmountKopecks = reported;
        }

        Status = PaymentStatus.Completed;
        CompletedAt = now;
        RefundSourceKind = RefundSource.ManualReconciliation;
        RefundActorId = actorId;
        _events.Add(new PaymentRefundConfirmed(TenantId, Id, ProviderOrderRef, RefundOfPaymentId!.Value, now));
    }

    public const string HostReportedNotMadeCode = "refund.host_reported_not_made";

    // #10937 layer 7 — the host looked in the provider's cabinet and the refund was NOT made: the attempt fails, the charge stays RefundOwed and the host can refund again.
    [ExemptFromMoneyTransitionCoverage(
        "a refund attempt's own refusal, reported by the host; the original charge stays untouched")]
    public void RejectUnconfirmedRefundByHost(string actorId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);

        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_reject_requires_refund_kind");

        RequireFlaggedPending();

        Status = PaymentStatus.RefundFailed;
        FailureCode = HostReportedNotMadeCode;
        FailedAt = now;
        RefundActorId = actorId;
        _events.Add(new PaymentRefundRejected(TenantId, Id, ProviderOrderRef, RefundOfPaymentId!.Value, HostReportedNotMadeCode, now));
    }

    private void RequireFlaggedPending()
    {
        if (Status is not PaymentStatus.Pending || RefundUnconfirmedAt is null)
            throw new InvalidOperationException("payment.invalid_transition");
    }

    // #6425 — a Refund-kind attempt handed to a terminal app (monobank Tap-to-Phone's paymentType=refund
    // deeplink) exactly the way InitiatePosCharge hands a Charge-kind row to one; kept as its own method
    // rather than widening InitiatePosCharge because the two raise direction-distinct events
    // (PosRefundInitiated vs PosChargeInitiated) a feed/report must be able to tell apart.
    [ExemptFromMoneyTransitionCoverage("opens the POS handoff for a refund attempt; no settlement or abandonment status change")]
    public void InitiatePosRefund(PosOperationToken token, DateTimeOffset now)
    {
        if (Kind is not SettlementKind.Refund)
            throw new InvalidOperationException("payment.refund_pos_initiate_requires_refund_kind");

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        if (PosOperationToken is not null)
            throw new InvalidOperationException("payment.pos_charge_already_initiated");

        PosOperationToken = token;
        _events.Add(new PosRefundInitiated(TenantId, Id, ProviderOrderRef, now));
    }

    // #7486 / DEC-277 item 5 — the settlement of a booking that a client merge cancelled as a duplicate moves onto the order of the booking that stays. Only a row that holds real money moves
    // (a settled Charge or Cash: a Comp or WriteOff moves nothing a person paid, and a Pending or Failed attempt is not a settlement), and only its order reference changes — amount, status, kind,
    // provider and the provider-facing reference (never rewritten, DEC-070) stay, so an in-flight callback still finds it. Idempotent: a row already on that order does nothing.
    [ExemptFromMoneyTransitionCoverage("re-points the order reference of a settled row on a client merge; touches no money state")]
    public void MoveToOrderOnMerge(OrderId newOrderId, DateTimeOffset now)
    {
        if (OrderId == newOrderId)
            return;

        if (Kind is not (SettlementKind.Charge or SettlementKind.Cash) || Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            throw new InvalidOperationException("payment.move_requires_settled_money");

        var previous = OrderId;
        OrderId = newOrderId;
        _events.Add(new PaymentMovedToOrderOnMerge(TenantId, Id, previous, newOrderId, now));
    }

    // #6093, DEC-137 §4/§6 — this module's step of an operator-initiated account merge (#5975): every
    // settlement row billed under the retired actor's PaymentClientId moves onto the survivor's.
    // Idempotent — a pure re-delivery that finds ClientId already repointed is a no-op. Amount, status
    // and every other settlement fact are untouched; only the payer reference moves. Deliberately
    // unguarded by IsSettleable/Status — a settled or refunded row's attribution moves just as much as a
    // Pending one's; this is not a settlement transition.
    [ExemptFromMoneyTransitionCoverage("re-points the payer reference on an account merge; touches no money state")]
    public void RepointClientOnMerge(PaymentClientId newClientId, DateTimeOffset now)
    {
        if (ClientId == newClientId)
            return;

        var previous = ClientId;
        ClientId = newClientId;
        _events.Add(new PaymentClientRepointedOnMerge(TenantId, Id, previous, newClientId, now));
    }

    // #9009 — an erased payment's payer is the placeholder derived from its own id, so a card token that arrives
    // for it later (a callback or a reconcile) has no person to belong to and must not be stored.
    public bool IsClientErased => ClientId == ClientId.AnonymisedFor(Id.Value);

    // #8697 — anonymise in place: the settlement stays (amount, kind, status, provider references, every
    // timestamp) because it is the studio's ledger; the client, the free text that can name them, the raw
    // provider payload and the host-typed refund reason go. RefundActorId is the host's id and FailureCode a
    // system code, so both stay; the last digits of the payer's card (#11072) go with them. Idempotent by state (true when it changed something): the placeholder is derived from this row's own id.
    [ExemptFromMoneyTransitionCoverage("anonymises the payer's identity and free text; touches no money state")]
    public bool Erase(DateTimeOffset now)
    {
        var placeholder = ClientId.AnonymisedFor(Id.Value);
        if (ClientId == placeholder && ClientDisplayName is null && Description.Length == 0
            && CallbackData is null && RefundReason is null && CardLastDigits is null && ConversionClientId is null)
            return false;

        ClientId = placeholder;
        ClientDisplayName = null;
        Description = string.Empty;
        CallbackData = null;
        RefundReason = null;
        CardLastDigits = null;
        ConversionClientId = null;
        ConversionSessionId = null;
        ConversionAdConsent = false;
        _events.Add(new PaymentClientErased(TenantId, Id, now));
        return true;
    }
}
