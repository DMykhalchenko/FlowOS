// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #2982 — the status of one payment, addressed by the order id its checkout was created with.
//
// This exists for the moment a payer comes BACK from a hosted checkout. That redirect carries no
// authority: the student's own browser performs it, and it happens whether they paid, abandoned, or
// pressed back. The settlement arrives separately, server-to-server, on the provider's callback. So a
// return surface must ASK what the payment's state is rather than conclude one from the redirect —
// which is precisely what this query is for, and why it is allowed to answer "no payment record yet".
//
// ADR-0017 — OrderId here is the caller's opaque SUBJECT reference ("booking-<guid>"), which is how the
// booking side has always addressed this. It now resolves an Order and reads that order's settlement
// ledger rather than the one conflated row.
public sealed record GetPaymentStatusByOrderIdQuery(TenantId TenantId, string OrderId);

// Null status = no settlement row for this order. That is a real, expected answer, not an error: the
// checkout may have been abandoned before the provider ever created one — or the order may exist with
// nothing settled against it yet.
//
// ADR-0017 — "is this paid?" is the BALANCE, and a caller deciding whether to offer a pay key must read
// that rather than infer "unpaid" from a missing row. Two fields carry it, and they answer two different
// questions that used to be conflated in `Status is null`:
//
//   OutstandingKopecks       — what is still owed. Null means there is no order for this subject at all, which
//                              is not the same as "nothing owed": the price is knowable only to the caller
//                              then, so null must not read as settled.
//   AttemptUnderThisRefStatus — the state of the settlement row carrying THIS subject as its provider-facing
//                              reference, or null when there is none. A row existing at all means a fresh
//                              checkout under this reference would be refused (`payment.order_id_exists`,
//                              GenerateLiqPayCheckoutCommand.cs:42-44). This is per-reference, not per-order:
//                              after a reschedule the order's ledger is full of rows keyed to the OLD
//                              booking, and none of them blocks a checkout on the new one.
//
// #3637 — the STATUS of that row, not merely its existence, is what the field carries, and the difference is
// the whole bug. A `bool` could only ever say "a checkout was opened once", which every surface then had to
// read as "do not offer to pay" — so the first abandoned checkout stranded the booking permanently, on every
// surface, with the seat held and the money owed. An attempt that is still Pending has not consumed anything;
// it can be handed back to the payer as-is.
public sealed record PaymentStatusView(
    PaymentStatus? Status, long AmountKopecks, string? FailureCode, long? OutstandingKopecks, PaymentStatus? AttemptUnderThisRefStatus, long? OrderAmountDueKopecks = null,
    // #8150 — the order's «Оплатіть до» moment (Order.PayByUtc); null = no deadline (an optional policy, nothing owed, or an order older than the field).
    DateTimeOffset? PayByUtc = null,
    // #10937 B5 — the attempt under this reference is a FAILED Monobank charge whose invoice still accepts a payment (a declined card is retried on the same hosted page): a second checkout must not
    // open beside it, and the same page is handed back instead (CanResumeCheckout).
    bool FailedAttemptInvoiceLive = false,
    // #11046 — the acquirer of the newest attempt under this reference. A checkout that can be RESUMED is handed back whichever acquirer the payer now picks, so a pay step must not offer a choice beside it.
    PaymentProvider? AttemptProvider = null)
{
    // Kept as the name every caller already asks by, now derived rather than passed: two fields that must
    // agree about the same row are two chances for them to disagree.
    public bool HasAttemptUnderThisRef => AttemptUnderThisRefStatus is not null;

    // #3655 — a checkout can be OPENED whenever there is no LIVE attempt in the way, not merely no attempt
    // at all. Before this fix, any attempt ever made — including one the 24h reaper had already flipped to
    // Expired — permanently set `HasAttemptUnderThisRef` true and this stayed false forever: the actual bug,
    // since GenerateLiqPayCheckoutHandler's refusal (`payment.order_id_exists`) reads the same way. Now that
    // handler refuses only a Pending attempt, so this must ask the identical question or the key becomes an
    // affordance that still refuses after the fix that was supposed to unblock it.
    //
    // Money is owed AND a checkout could actually be created for it. One member because it is a money rule
    // and both Web call sites — the one that offers the key and the one that acts on it — must ask it
    // identically or the key becomes an affordance that refuses. `null or > 0` reads the unknown balance as
    // owed; it cannot collapse to `!= 0`, since an over-settled order is deliberately negative (Order.cs:88).
    public bool CanOpenCheckout =>
        (AttemptUnderThisRefStatus is null or not PaymentStatus.Pending) && !FailedAttemptInvoiceLive && OutstandingKopecks is null or > 0;

    // #3637 — money is owed and an unconsumed attempt already exists under this reference, so the payer can
    // be handed BACK that same checkout. Deliberately Pending-only: `Expired` is a presumption of abandonment
    // made by a 24h reaper, and while resuming one is no riskier here (same row, same order — `IsSettleable`
    // admits it), whether the provider still honours a day-old hosted checkout is not knowable from this
    // repository. Widening it is a separate, provider-verified decision.
    public bool CanResumeCheckout => (AttemptUnderThisRefStatus is PaymentStatus.Pending || FailedAttemptInvoiceLive) && OutstandingKopecks is null or > 0;

    // What a surface deciding whether to OFFER a pay key must ask — the two routes to a working checkout,
    // asked as one question so no caller can implement half of it. Opening and resuming are mutually
    // exclusive by construction: one requires no attempt under this reference, the other requires one.
    public bool CanPay => CanOpenCheckout || CanResumeCheckout;

    // #3637 — a debt this system can actually NAME, as opposed to one it merely cannot rule out. The
    // difference is the null above: no order exists for this subject, which `CanOpenCheckout` deliberately
    // reads as "may be owed" because the caller is the one who knows the price.
    //
    // That reading is right for a payer who PRESSED a pay key — they are telling you they intend to pay. It
    // was wrong for anything that acts on its own, because the commonest reason an order used to be
    // missing was that nothing was owed at all: a booking drawn from a membership, a free class, a trial.
    //
    // #3656 closed that hole rather than only documenting it. `OrderOnBookingConfirmedHandler` now
    // provisions a ZERO-debt order for exactly those cases instead of leaving no row, so `OutstandingKopecks`
    // reads `0`, not `null`, and `HasOutstandingDebt` names them correctly without help from this comment.
    // A missing order today means the `BookingConfirmed` outbox event has not drained yet, or the booking
    // was confirmed before #3656 shipped — both genuine "may be owed" cases — so anything unattended must
    // still ask THIS, not `CanPay`.
    public bool HasOutstandingDebt => OutstandingKopecks is > 0;
}

public sealed class GetPaymentStatusByOrderIdQueryHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _time;

    public GetPaymentStatusByOrderIdQueryHandler(IPaymentRepository payments, IOrderRepository orders, TimeProvider? time = null)
    {
        _payments = payments;
        _orders = orders;
        _time = time ?? TimeProvider.System;
    }

    public async Task<PaymentStatusView> HandleAsync(GetPaymentStatusByOrderIdQuery query, CancellationToken cancellationToken)
    {
        var order = await _orders.FindBySubjectRefAsync(query.TenantId, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return new PaymentStatusView(null, 0, null, null, null);

        var settlements = await _payments.GetByOrderAsync(order.Id, query.TenantId, cancellationToken).ConfigureAwait(false);
        var outstanding = order.OutstandingKopecks(settlements.Select(SettlementLine.From));
        // #3655 — the most recent attempt UNDER THIS SUBJECT REF, not an exact provider-ref string match: a
        // retried checkout mints its own reference distinct from the subject ref (`query.OrderId`), so past
        // the first attempt no row's ProviderOrderRef equals it verbatim. `LiqPayAttemptReference.BelongsTo`
        // recognises both the first attempt and any retry under it, while excluding rows this order carries
        // under a PREVIOUS subject ref (#3443 — a reschedule) — those must not read as "an attempt exists"
        // for the NEW ref. `GetByOrderAsync` is ordered by CreatedAt, so the last matching element is newest.
        var lastAttempt = settlements.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, query.OrderId));
        var attemptUnderThisRef = lastAttempt?.Status;
        var failedInvoiceLive = lastAttempt is { Status: PaymentStatus.Failed } && lastAttempt.IsMonobankInvoiceStillPayable(_time.GetUtcNow());

        // A settled row outranks a later unsettled one: an order that was paid and then had a second
        // attempt opened against it is paid, and a caller asking "did this go through?" must not be told
        // "pending" by the newest row. With one row — every order in the tree before #3442 — this is the
        // row itself, unchanged.
        var reported = settlements.LastOrDefault(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted)
                       ?? settlements.LastOrDefault();

        // D52-X69a (#12188) — a charge owed back for only PART of its amount (a class moved to a cheaper one returns the difference) is still a paid seat: the rest of it stays with the class.
        // Reading it as RefundOwed would show the whole seat «Повернено» on the space's roster and the person's card while only the difference is going back.
        var reportedStatus = reported is { Status: PaymentStatus.RefundOwed } && reported.RefundDueKopecks < reported.AmountKopecks ? PaymentStatus.Completed : reported?.Status;

        // An order with no settlement row at all still answers "nothing settled", but it can state what is
        // owed — the caller asked about money, and the amount due is the knowable part.
        return reported is null
            ? new PaymentStatusView(null, order.AmountDueKopecks, null, outstanding, attemptUnderThisRef, order.AmountDueKopecks, order.PayByUtc, failedInvoiceLive, lastAttempt?.Provider)
            : new PaymentStatusView(reportedStatus, reported.AmountKopecks, reported.FailureCode, outstanding, attemptUnderThisRef, order.AmountDueKopecks, order.PayByUtc, failedInvoiceLive, lastAttempt?.Provider);
    }
}
