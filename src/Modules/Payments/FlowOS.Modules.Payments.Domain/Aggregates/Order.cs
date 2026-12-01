// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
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

    // DEC-094 rule 1 (#4544) — WHO is owed this money, which under hoteling is not the venue it is owed
    // AT. TenantId stays the isolation boundary and answers where the class happens; this answers whose
    // provider connection every settlement, callback and refund on this order must run through.
    //
    // It lives on the ORDER rather than on each Payment because a callback arrives from the provider
    // knowing nothing but a reference, and a refund must go back through the very rail that took the
    // money — so the party has to be readable from the obligation itself, once, rather than re-derived
    // per settlement from a slot that may since have been edited or deleted.
    public ConnectionOwner Payee { get; private set; }
    public PaymentClientId ClientId { get; private set; }
    public long AmountDueKopecks { get; private set; }
    public string Description { get; private set; } = string.Empty;

    // #5739 — the client's display name as known AT OBLIGATION TIME, for an order whose balance has never
    // had a settlement attempt against it: GetOutstandingOrdersInWindowQuery otherwise has no row to read a
    // name from (settlement rows are the only other carrier — see that query's own remark), and a debt for
    // a client the studio's CRM already knows should not read as anonymous only because nobody has tried to
    // pay it yet.
    public string? ClientDisplayName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? VoidedAt { get; private set; }
    public string? VoidReason { get; private set; }

    // #9386 (owner 2026-11-03: «Прибрати» hides, «Скасувати борг» voids) — WHEN the host took this order off «Оплати → Потребує дії» without recording a payment. The debt is
    // untouched: AmountDue and the settlements are what they were, the order still reads as owed everywhere else (the booking, the student's own «Оплатіть до»); only the host's
    // list stops asking. Null = on the list. Not a void: nothing here says the obligation is gone.
    public DateTimeOffset? HostHiddenAt { get; private set; }
    public DateTimeOffset? AttemptLapsedAt { get; private set; }

    // #8150 (owner C-1, DEC-284 / 18b §3) — the «Оплатіть до» moment the obligation was given AT ITS CREATION (OrderPayBy has the rule): the class start minus 30 minutes when the seat is released on
    // expiry, the class start when it is held, none under an optional or off policy and for a debt of nothing. Stamped once, like ClientDisplayName: a value fixed when the obligation arose
    // must not be re-derived from a policy read later. It was only on the OrderCreated event (and the studio's action item) until the student's own row needed to say it. Null for an order
    // created before this field existed — that reads as «no deadline», the same as an optional policy.
    public DateTimeOffset? PayByUtc { get; private set; }

    // #7329 — when the host last asked for a reminder to the payer; null until one was asked. State, not derived: the rate limit has to
    // survive a restart and a second host clicking, and nothing else records that a reminder was requested.
    public DateTimeOffset? LastReminderRequestedAt { get; private set; }

    // How soon a second manual reminder for the SAME order is allowed (A7, #7329). A payer who has been asked twice in a day has been
    // asked; the automatic sweep (PaymentReminderSweeper) keeps its own schedule and does not count against this.
    public static readonly TimeSpan ReminderInterval = TimeSpan.FromHours(24);

    public bool IsVoided => VoidedAt is not null;

    public IReadOnlyList<string> SubjectRefs => _subjectRefs;

    // The one the order stands for NOW. Reads of "which booking is this order about?" must use this and
    // not SubjectRefs[0], or a rescheduled order answers with the booking it no longer covers.
    public string CurrentSubjectRef => _subjectRefs[^1];

    // #11596 — a surface that takes money against an existing debt often holds only the payer's bare id and would file it as a CRM client, though the debt is filed under the person
    // (#4638: two identity spaces, one guid) — and the person's «Мої оплати» then loses the payment. The order that exists says which space its own payer is from.
    public PaymentClientId PayerFor(PaymentClientId claimed) => claimed.Value == ClientId.Value ? ClientId : claimed;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    [ExemptFromMoneyTransitionCoverage("persistence lifecycle hook, not a domain transition")]
    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Order() { }

    private Order(OrderId id, TenantId tenantId, ConnectionOwner payee, PaymentClientId clientId, string subjectRef,
        long amountDueKopecks, string description, string? clientDisplayName, DateTimeOffset createdAt, DateTimeOffset? payByUtc)
    {
        Id = id; TenantId = tenantId; Payee = payee; ClientId = clientId;
        AmountDueKopecks = amountDueKopecks; Description = description; ClientDisplayName = clientDisplayName;
        CreatedAt = createdAt; PayByUtc = payByUtc;
        _subjectRefs.Add(subjectRef);
    }

    public static Order Create(TenantId tenantId, ConnectionOwner payee, PaymentClientId clientId, string subjectRef,
        long amountDueKopecks, string description, DateTimeOffset now, string? clientDisplayName = null,
        DateTimeOffset? payByUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        // A payee is required rather than defaulted to the tenant. Defaulting is precisely the bug this
        // change removes — an order that silently pays the venue because nobody said otherwise — and it
        // would read as deliberate at every call site that simply never thought about it.
        if (payee.IsUnowned)
            throw new InvalidOperationException("payment.order_payee_missing");

        // A STUDIO payee can only be the studio the order belongs to: naming another tenant as the party
        // paid for this order would route money out of the venue that hosts it, and nothing downstream
        // could tell that from a legitimate value. A PRACTITIONER payee is unconstrained by design — a
        // platform actor has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)), and being paid while teaching in someone else's studio
        // is exactly what hoteling is. Same rule as Scheduling's SlotOwner.IsCoherentWith, deliberately.
        if (payee.Kind == ConnectionOwnerKind.Studio && payee.Id != tenantId.Value)
            throw new InvalidOperationException("payment.order_payee_foreign_studio");

        // Zero is legitimate — a free class is an order that owes nothing, and it still needs to exist so
        // a comp against it can be recorded. Negative is not.
        if (amountDueKopecks < 0)
            throw new InvalidOperationException("payment.amount_invalid");

        var order = new Order(OrderId.New(), tenantId, payee, clientId, subjectRef, amountDueKopecks, description, clientDisplayName, now, payByUtc);
        order._events.Add(new OrderCreated(tenantId, order.Id, clientId, subjectRef, amountDueKopecks, description, now, payByUtc));
        return order;
    }

    // #5797 — the retroactive half of #5739's gap: every order provisioned before that fix shipped was
    // left with a NULL ClientDisplayName, and nothing re-derives it once the order exists (Create is the
    // only writer). This lets a later reader (the debt-detail read path, resolving the CRM name lazily —
    // same shape as CRM's own BackfillClientPhoneCommand) fill it in after the fact. Never overwrites a
    // name the order already carries — a value stamped AT OBLIGATION TIME must not be replaced by one
    // read later, which is the exact property that makes it worth carrying on the order at all.
    [ExemptFromMoneyTransitionCoverage("names the client, touches no money state")]
    public void BackfillClientDisplayName(string clientDisplayName)
    {
        if (!string.IsNullOrWhiteSpace(ClientDisplayName)) return;
        if (string.IsNullOrWhiteSpace(clientDisplayName)) return;

        ClientDisplayName = clientDisplayName;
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

    // #6093, DEC-137 §4/§6 — this module's step of an operator-initiated account merge (#5975): every
    // order billed under the retired actor's PaymentClientId moves onto the survivor's. Idempotent — a
    // pure re-delivery that finds ClientId already repointed is a no-op, so at-least-once redelivery of
    // PlatformAccountsMerged cannot raise a second event. Amount, description and the subject trail are
    // untouched; only the payer reference moves.
    [ExemptFromMoneyTransitionCoverage("re-points the payer reference on an account merge; touches no money state")]
    public void RepointClientOnMerge(PaymentClientId newClientId, DateTimeOffset now)
    {
        if (ClientId == newClientId)
            return;

        var previous = ClientId;
        ClientId = newClientId;
        _events.Add(new OrderClientRepointedOnMerge(TenantId, Id, previous, newClientId, now));
    }

    // #8697 — anonymise in place: the obligation stays (amount, deadline, payee, subject trail, void state) because
    // it is also the studio's ledger; what goes is the client and the free text that can name them. Idempotent
    // by state, not by a flag (true when it changed something): the placeholder is derived from this order's own id, so an erased order is
    // recognisable by it.
    [ExemptFromMoneyTransitionCoverage("anonymises the payer's identity and free text; touches no money state")]
    public bool Erase(DateTimeOffset now)
    {
        var placeholder = ClientId.AnonymisedFor(Id.Value);
        if (ClientId == placeholder && ClientDisplayName is null && Description.Length == 0)
            return false;

        ClientId = placeholder;
        ClientDisplayName = null;
        Description = string.Empty;
        _events.Add(new OrderClientErased(TenantId, Id, now));
        return true;
    }

    // The balance, computed from the settlement rows the caller loaded for this order. Deliberately a
    // parameter and not a navigation: a Payment is its own aggregate, so the order does not own the rows
    // and must not be able to load them.
    //
    // A voided order reads zero regardless of AmountDueKopecks — voiding IS the statement that the
    // obligation it once named no longer exists (#3684); every caller of this member (checkout-open gate,
    // the host debt feed) must see that without adding its own IsVoided check.
    //
    // A Refunded charge already nets to zero, so a Completed Refund row that reverses it must not subtract
    // again — the pair would otherwise leave the order owing its price twice (#9010).
    public long OutstandingKopecks(IEnumerable<SettlementLine> settlements)
    {
        if (IsVoided)
            return 0;

        var lines = settlements as IReadOnlyCollection<SettlementLine> ?? settlements.ToList();
        var refundedCharges = lines
            .Where(l => l is { Status: PaymentStatus.Refunded, Id: not null })
            .Select(l => l.Id!.Value)
            .ToHashSet();
        var settled = lines
            .Where(l => !(l.Kind is SettlementKind.Refund && l.RefundOfPaymentId is { } target && refundedCharges.Contains(target)))
            .Sum(l => l.SettledKopecks);
        return AmountDueKopecks - settled;
    }

    // INV-PAY-040 (#9066, DEC-094 rule 1/6) — the owner of the money moves it. A hoteling practitioner's order
    // carries their own Payee while Order.TenantId names the venue, so "holds this order's TenantId" is the
    // venue's claim, not the payee's; accepting, recording or refunding runs through the payee's rail and
    // credential, and the venue's admin has no standing over it.
    [ExemptFromMoneyTransitionCoverage("authorisation guard over the acting party; changes no money state")]
    public void EnsureActedOnBy(ConnectionOwner actingParty)
    {
        if (actingParty != Payee)
            throw new InvalidOperationException("payment.actor_not_payee");
    }

    // "Is this paid?" — the derived answer, stored on neither side. Less-or-equal rather than equal so an
    // over-settled order (a comp recorded on top of a charge that then landed) still reads as settled
    // instead of as a debt.
    public bool IsSettled(IEnumerable<SettlementLine> settlements) => OutstandingKopecks(settlements) <= 0;

    // #5880 — a charge may collect at most what this order still owes. The Web pay path once charged a
    // discounted-trial order (owing 30000) the class list price (50000), and nothing in Payments refused it:
    // four real payers were overcharged, and the studio's bank statement aggregates acquiring payouts, so
    // this ledger is the only per-payment record that could have caught it. A caller's amount is therefore
    // checked against the balance here rather than trusted.
    [ExemptFromMoneyTransitionCoverage("a read-only guard before a charge is opened; changes no state")]
    public void EnsureChargeable(long amountKopecks, IEnumerable<SettlementLine> settlements)
    {
        var outstanding = OutstandingKopecks(settlements);
        if (outstanding <= 0)
            throw new InvalidOperationException("payment.order_already_settled");
        if (amountKopecks > outstanding)
            throw new InvalidOperationException("payment.amount_exceeds_outstanding");
    }

    // #9386 — the host's «Прибрати»: take the order off the host's «Потребує дії» list. Idempotent (a second tap changes nothing, and the first moment is kept). It moves no
    // money and settles nothing, so it is exempt from the money-transition coverage guard like the reminder; the acting party is checked by the caller (EnsureActedOnBy).
    [ExemptFromMoneyTransitionCoverage("hides an order from the host's list; moves no money, settles nothing, and leaves the balance exactly as it was")]
    public void HideFromHostList(DateTimeOffset now) => HostHiddenAt ??= now;

    // #3684 — the obligation this order named is gone (its booking was cancelled before anything was
    // collected against it). Idempotent no-op if already voided: this is called from an outbox consumer
    // under at-least-once delivery, and a replay must not raise a second event or overwrite the first
    // reason.
    //
    // Refuses on an order that already has money collected — Completed/Accepted settlements mean the debt
    // was real and paid; that money is owed BACK, not voided away, and PaymentRefundOwedOnBookingCancellationHandler
    // records that on the Payment side. Voiding here would make a paid order silently stop reading as a
    // debt-that-was-paid, which is a different fact.
    [ExemptFromMoneyTransitionCoverage(
        "the CONSEQUENCE a subscriber applies after deciding, not an announcement of abandonment — folding " +
        "it into the abandonment surface would demand a cancellation subscriber for every ordinary void")]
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

    // D52-X17a (#11261, layer 2) — «Зарахувати» of a late payment whose booking the lapse cancelled: the obligation the void said was gone is real again (its booking is given back and the money is kept). Only an order a CANCELLED
    // booking voided («booking.cancelled») is reopened; any other void is the host's or the system's word and stays. Idempotent on an order that is not voided. Raises no event of its own: LateSettlementCredited of the payment
    // saved with it is the record, and the order was never announced as paid.
    [ExemptFromMoneyTransitionCoverage("reopens an order a cancelled booking voided, together with the credit of a payment that already held the money; settles nothing and moves no money")]
    public void ReinstateAfterLateSettlement()
    {
        if (!IsVoided)
            return;

        if (VoidReason is not ("booking.cancelled" or "membership_purchase.payment_failed"))
            throw new InvalidOperationException("payment.order_void_not_reopenable");

        VoidedAt = null;
        VoidReason = null;
    }

    // #7329 (A7) — the host's «Нагадати»: ask for ONE reminder to the payer. Refused when there is nothing to remind about — the order is
    // paid, the obligation was voided, its window lapsed, money came back, or the online attempt expired — and when one was asked less than
    // ReminderInterval ago. It records the request and announces it; sending is the subscriber's, and no money moves. The balance is the
    // caller's to supply, as everywhere on this aggregate, because the order does not own its settlement rows.
    // #9386 — why a reminder cannot be sent to this order's payer for a reason that does not pass with time, or null when one can be asked for (the 24 h rate limit is not here: it
    // is a wait, not a state of the order). The one source of the answer: RequestReminder refuses with it, and the host's list asks it, so a row never offers «Нагадати» that the
    // domain will turn down.
    [ExemptFromMoneyTransitionCoverage("read-only answer to whether a reminder can be asked for; changes no state")]
    public string? ReminderRefusal(IEnumerable<SettlementLine> settlements)
    {
        var lines = settlements as IReadOnlyCollection<SettlementLine> ?? [.. settlements];

        if (IsVoided)
            return "payment.order_voided";

        if (AttemptLapsedAt is not null)
            return "payment.order_lapsed";

        if (IsSettled(lines))
            return "payment.order_already_settled";

        if (lines.Any(s => s.Kind is SettlementKind.Refund || s.Status is PaymentStatus.RefundOwed or PaymentStatus.Refunded))
            return "payment.order_refunded";

        // Every online attempt has expired and none is live: the link the payer was given no longer works, and a reminder to use it would
        // send them to a dead page. A fresh checkout starts a new attempt and makes the order remindable again.
        if (lines.Any(s => s.Status is PaymentStatus.Expired) && !lines.Any(s => s.Status is PaymentStatus.Pending))
            return "payment.order_attempt_expired";

        return null;
    }

    [ExemptFromMoneyTransitionCoverage("asks the payer to pay and records that it was asked; moves no money and settles nothing")]
    public void RequestReminder(IEnumerable<SettlementLine> settlements, PlatformActorId requestedBy, DateTimeOffset now)
    {
        if (requestedBy.Value == Guid.Empty)
            throw new InvalidOperationException("payment.reminder_requester_required");

        var lines = settlements as IReadOnlyCollection<SettlementLine> ?? [.. settlements];

        if (ReminderRefusal(lines) is { } refusal)
            throw new InvalidOperationException(refusal);

        if (LastReminderRequestedAt is { } last && now - last < ReminderInterval)
            throw new InvalidOperationException("payment.reminder_too_soon");

        LastReminderRequestedAt = now;
        _events.Add(new PaymentReminderRequested(TenantId, Id, ClientId, CurrentSubjectRef, OutstandingKopecks(lines), requestedBy, now));
    }

    // #3988 — this order's window ran out with NO settlement row ever created against it: not a failed
    // attempt, not an expired one, but an attempt that never began. The gap this closes is that every
    // other net in the module keys on a Payment row's transition, so a debt whose checkout was refused
    // before the row existed was invisible to all of them — no Payment to expire, no Payment to lapse.
    //
    // It announces and does NOT void, and that asymmetry against Void is the whole point. What an
    // unattempted order MEANS depends on what it is for, and Payments is the one module that must not
    // know: a membership purchase without money is nothing and must be cancelled, while a booking's is a
    // held seat the studio can still settle at the desk (the pay-then-get / book-then-pay asymmetry) —
    // or must give back, if that studio made online prepay Required (#5566). Both are the subscriber's call.
    // Voiding here would destroy the second to fix the first. The subscriber that understands the subject
    // decides; this says only that nothing was ever attempted.
    //
    // Idempotent, and the marker is why: the sweep runs every 15 minutes forever, so without a recorded
    // lapse an order that no subscriber acts on re-announces on every tick for the life of the row.
    // Mirrors Payment.FailureLapsedAt, which exists for the same reason.
    [EndsWithoutMoney(typeof(OrderAbandonedWithoutAttempt))]
    public void LapseWithoutAttempt(DateTimeOffset now)
    {
        if (AttemptLapsedAt is not null || IsVoided)
            return;

        AttemptLapsedAt = now;
        _events.Add(new OrderAbandonedWithoutAttempt(TenantId, Id, CurrentSubjectRef, now));
    }
}
