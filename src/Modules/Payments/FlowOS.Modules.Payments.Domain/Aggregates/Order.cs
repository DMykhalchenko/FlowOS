// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// ADR-0017 — what is OWED. A Payment is one settlement row against it; paid-state is the balance of
// those rows and is stored nowhere.
//
// The subject list is what keeps Booking free of money state: it holds opaque strings ("booking-<guid>")
// that Payments never interprets, so the module boundary of ADR-0004 is unchanged — Payments still knows
// nothing about bookings, and Booking still references nothing here. It is append-only because the trail
// from a rescheduled booking back to the money that paid for it is the whole point; losing it is how the
// carry-forward ended up writing a second settled row (#3443).
public sealed class Order : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<string> _subjectRefs = [];

    public OrderId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PaymentClientId ClientId { get; private set; }
    public long AmountDueKopecks { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? VoidedAt { get; private set; }
    public string? VoidReason { get; private set; }
    public DateTimeOffset? AttemptLapsedAt { get; private set; }

    public bool IsVoided => VoidedAt is not null;

    public IReadOnlyList<string> SubjectRefs => _subjectRefs;

    // The one the order stands for NOW. Reads of "which booking is this order about?" must use this and
    // not SubjectRefs[0], or a rescheduled order answers with the booking it no longer covers.
    public string CurrentSubjectRef => _subjectRefs[^1];

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Order() { }

    private Order(OrderId id, TenantId tenantId, PaymentClientId clientId, string subjectRef,
        long amountDueKopecks, string description, DateTimeOffset createdAt)
    {
        Id = id; TenantId = tenantId; ClientId = clientId;
        AmountDueKopecks = amountDueKopecks; Description = description; CreatedAt = createdAt;
        _subjectRefs.Add(subjectRef);
    }

    public static Order Create(TenantId tenantId, PaymentClientId clientId, string subjectRef,
        long amountDueKopecks, string description, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        // Zero is legitimate — a free class is an order that owes nothing, and it still needs to exist so
        // a comp against it can be recorded. Negative is not.
        if (amountDueKopecks < 0)
            throw new InvalidOperationException("payment.amount_invalid");

        var order = new Order(OrderId.New(), tenantId, clientId, subjectRef, amountDueKopecks, description, now);
        order._events.Add(new OrderCreated(tenantId, order.Id, clientId, subjectRef, amountDueKopecks, description, now));
        return order;
    }

    // Idempotent: appending the subject the order already stands for is a no-op, so at-least-once
    // delivery of whatever triggers a repoint cannot grow the list without bound.
    //
    // Restates the amount and description to the new subject's own price (#3447) — a repoint onto a
    // differently-priced subject is exactly when what is owed changes, and the order must never keep
    // reading as settled against a price that no longer applies. The caller decides what an increase
    // means (nothing further — OutstandingKopecks reopens the Pay key on its own) and what a decrease
    // means (an explicit credit line, via the returned delta); the aggregate only restates the fact.
    public OrderRepointResult RepointSubject(
        string subjectRef, long newAmountDueKopecks, string newDescription, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(newDescription);

        if (newAmountDueKopecks < 0)
            throw new InvalidOperationException("payment.amount_invalid");

        var previousAmount = AmountDueKopecks;

        // A pure re-delivery must be a full no-op — including no amount/description churn — or
        // at-least-once redelivery of whatever triggers a repoint would keep re-touching the order.
        if (CurrentSubjectRef == subjectRef)
            return new OrderRepointResult(previousAmount, previousAmount);

        var previousSubject = CurrentSubjectRef;
        var previousDescription = Description;
        AmountDueKopecks = newAmountDueKopecks;
        Description = newDescription;
        _subjectRefs.Add(subjectRef);
        _events.Add(new OrderSubjectRepointed(
            TenantId, Id, previousSubject, subjectRef,
            previousAmount, newAmountDueKopecks, previousDescription, newDescription, now));

        return new OrderRepointResult(previousAmount, newAmountDueKopecks);
    }

    // The balance, computed from the settlement rows the caller loaded for this order. Deliberately a
    // parameter and not a navigation: a Payment is its own aggregate, so the order does not own the rows
    // and must not be able to load them.
    //
    // A voided order reads zero regardless of AmountDueKopecks — voiding IS the statement that the
    // obligation it once named no longer exists (#3684); every caller of this member (checkout-open gate,
    // the host debt feed) must see that without adding its own IsVoided check.
    public long OutstandingKopecks(IEnumerable<SettlementLine> settlements)
        => IsVoided ? 0 : AmountDueKopecks - settlements.Sum(s => s.SettledKopecks);

    // "Is this paid?" — the derived answer, stored on neither side. Less-or-equal rather than equal so an
    // over-settled order (a comp recorded on top of a charge that then landed) still reads as settled
    // instead of as a debt.
    public bool IsSettled(IEnumerable<SettlementLine> settlements) => OutstandingKopecks(settlements) <= 0;

    // #3684 — the obligation this order named is gone (its booking was cancelled before anything was
    // collected against it). Idempotent no-op if already voided: this is called from an outbox consumer
    // under at-least-once delivery, and a replay must not raise a second event or overwrite the first
    // reason.
    //
    // Refuses on an order that already has money collected — Completed/Accepted settlements mean the debt
    // was real and paid; that money is owed BACK, not voided away, and PaymentRefundOwedOnBookingCancellationHandler
    // records that on the Payment side. Voiding here would make a paid order silently stop reading as a
    // debt-that-was-paid, which is a different fact.
    public void Void(IEnumerable<SettlementLine> settlements, string reason, DateTimeOffset now)
    {
        if (IsVoided)
            return;

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (settlements.Any(s => s.Status is PaymentStatus.Completed or PaymentStatus.Accepted))
            throw new InvalidOperationException("payment.order_has_settlements");

        VoidedAt = now;
        VoidReason = reason;
        _events.Add(new OrderVoided(TenantId, Id, reason, now));
    }

    // #3988 — this order's window ran out with NO settlement row ever created against it: not a failed
    // attempt, not an expired one, but an attempt that never began. The gap this closes is that every
    // other net in the module keys on a Payment row's transition, so a debt whose checkout was refused
    // before the row existed was invisible to all of them — no Payment to expire, no Payment to lapse.
    //
    // It announces and does NOT void, and that asymmetry against Void is the whole point. What an
    // unattempted order MEANS depends on what it is for, and Payments is the one module that must not
    // know: a membership purchase without money is nothing and must be cancelled, while a booking's is a
    // held seat the studio can still settle at the desk (the pay-then-get / book-then-pay asymmetry).
    // Voiding here would destroy the second to fix the first. The subscriber that understands the subject
    // decides; this says only that nothing was ever attempted.
    //
    // Idempotent, and the marker is why: the sweep runs every 15 minutes forever, so without a recorded
    // lapse an order that no subscriber acts on re-announces on every tick for the life of the row.
    // Mirrors Payment.FailureLapsedAt, which exists for the same reason.
    public void LapseWithoutAttempt(DateTimeOffset now)
    {
        if (AttemptLapsedAt is not null || IsVoided)
            return;

        AttemptLapsedAt = now;
        _events.Add(new OrderAbandonedWithoutAttempt(TenantId, Id, CurrentSubjectRef, now));
    }
}
