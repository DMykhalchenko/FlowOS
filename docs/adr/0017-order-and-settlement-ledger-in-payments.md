# ADR-0017: An Order Carries a Ledger of Settlements; the Booking Aggregate Holds No Money State

- Status: Accepted
- Date: 2026-07-30
- Trace ID: TRC-ADR-0017
- Related: FlowOS#3411 (epic), FlowOS#3441 (this decision), FlowOS#3442 (the `Order` aggregate), FlowOS#3443 (reschedule), FlowOS#3444 (cancellation), FlowOS#3416 (host-added participant), DEC-069 / DEC-070 / DEC-071 (`docs/domain/decision-log.md`), ADR-0004 (module boundaries)

## Context

Three defects filed independently turned out to be one defect wearing three hats: a paid
booking could be cancelled with the money silently kept (#3415), rescheduled into a second
full charge (#3414), or created by a host with no payment record at all and therefore
indistinguishable from an abandoned checkout (#3416). Each was patched at its own site. The
shared cause was never addressed, and it is a modelling one.

`Payment` is a single row playing three parts at once:

- **what is owed** — the order,
- **what the provider is settling** — the attempt,
- **what was received** — the settlement.

It is filed under an `OrderId` **string** (`Payment.cs:14`, `private set`, assigned once in
the constructor, no mutator anywhere) whose value is derived from a fourth thing entirely:
the booking. `BookingPaymentOrderId.For(bookingId)` is `"booking-" + bookingId`
(`BookingPaymentOrderId.cs:10`), and it is the only link between the two aggregates — there is
no FK, deliberately, because Booking must not reference Payments and Payments is kept unaware
of bookings (ADR-0004).

Two facts about that column decide this ADR, and neither is guessable from the aggregate:

1. It is **unique per tenant**:

   ```csharp
   b.HasIndex(nameof(Payment.TenantId), nameof(Payment.OrderId))
    .IsUnique()
    .HasDatabaseName("uq_payments_tenant_order_id");   // PaymentsDbContext.cs:111-113
   ```

   so there is exactly one payment row per order, and `IPaymentRepository.FindByOrderIdAsync`
   returns a single `Payment?` accordingly.

2. It is the **provider's matching key**. `ProcessLiqPayCallbackHandler` resolves an incoming
   callback with `FindByOrderIdAsync(command.TenantId, command.OrderId, …)`
   (`ProcessLiqPayCallbackCommand.cs:48`). We hand this string to LiqPay/monobank and they hand
   it back.

A ledger — many settlement rows against one order: charge, comp, refund, write-off — needs that
key to be non-unique. A provider callback needs it to resolve exactly one row. **It is the same
column today**, which is why every attempt to fix one of the three defects locally has had to
work around it.

The alternative shape, one `Payment` carrying more statuses, is not hypothetical either — it is
already in the tree and already double-counting. DEC-070 step 1 shipped a carry-forward that,
on rescheduling a paid booking, writes a **second settled row** under the new booking's order id
(`RescheduleClient.cs:199-207`) tagged `AcceptedMethod = "reschedule_carry_forward"`, while the
original row stays `Completed` and, on cancellation, becomes `RefundOwed`. One student payment,
two rows in the tenant money view, told apart only by a magic method string; the code comment
says outright that it "may incorrectly offer a second charge until reconciled by hand". And a
comp cannot be expressed at all: `Payment.Create` throws `payment.amount_invalid` on a
non-positive amount (`Payment.cs:61-62`).

## Decision

**An order owns the amount due; a settlement is a row against the order; paid-state is derived
from the balance and is never stored.**

- **`Order`** — a new aggregate in Payments with **its own identity**, derived from nothing in
  Booking. It carries the tenant, the client, the amount due, a description, and an
  **append-only list of opaque subject references** (today `"booking-<guid>"` strings). A
  reschedule *appends* the new booking's key; the order does not move.
- **#4544 (DEC-094) — the order also carries a `Payee`**: the party the money is owed TO, a
  `ConnectionOwner(Kind, Id)` that is a studio or a practitioner. Recorded when the order is created,
  beside the amount and for the same reason, and read by every rail afterwards — the credential a
  checkout signs with, the key a callback is verified against, the account a refund is returned
  through. It lives here rather than on each `Payment` because a provider callback arrives knowing
  only a reference, and a refund must run through the very connection that took the money: the party
  has to be readable from the obligation itself, once, not re-derived per settlement from a slot that
  may since have been edited or deleted.
- **`Payment`** becomes one settlement row against an `Order`, keeping its own unique
  provider-facing reference so callback matching is unchanged. Settlement kinds: online charge,
  cash/desk receipt, comp, refund, write-off.
- **#3655 — a retried LiqPay checkout's provider-facing reference is distinct from the subject
  ref, not identical to it.** The first attempt under a booking keeps `ProviderOrderRef ==
  subjectRef` (unchanged); a retry, minted once the previous attempt is no longer `Pending`
  (`Expired`/`Failed`), gets `"{subjectRef}:retry:{guid}"` (`LiqPayAttemptReference`). This exists
  because the reference is what the callback matches on: the checkout **payload**'s `order_id`
  must carry the same value as `ProviderOrderRef`, or a retried attempt's callback resolves to
  nothing (or the stale row). "Attempts under this subject ref" is therefore a prefix match, not
  string equality — see `LiqPayAttemptReference.BelongsTo`, which also excludes rows this order
  carries under a *previous* subject ref after a reschedule.
  **Accepted risk (flagged in review, PR #3781):** minting a fresh reference means more than one
  hosted checkout can exist live at LiqPay under one subject ref for as long as both remain
  reachable there — before #3655 an `Expired` attempt permanently blocked a retry, which had the
  side effect of guaranteeing exactly one live checkout at a time. If LiqPay still honours a
  hosted checkout past this repository's own 24h TTL and the payer completes BOTH the retried
  attempt and the stale one it replaced, the order over-settles (a negative-balance credit,
  already a state `Order.IsSettled`/`OutstandingKopecks` tolerate — see `Order.cs`). The residual
  window is bounded by however long LiqPay itself keeps a hosted checkout alive, which this
  repository does not control and cannot verify from source. Detection of an over-settled order
  from this specific path is not yet built — tracked separately (see the payments epic #3411).
- **#6396 (DEC-150) — a desk settlement past the first gets its own reference too**,
  `"{subjectRef}:desk:{n}"`, `n` one past the desk rows already under the subject — so the rest of
  an order can be taken at the desk after an online attempt holds the bare subject ref. Derived, not
  random, so a concurrent double tap still collides on `uq_payments_tenant_order_id` (#4671).
  `SubjectRefOf` strips it; `BelongsTo` does not count it as an online attempt, and it is never sent
  to a provider.
- **"Is this paid?"** is computed from the order's balance. No field stores it, on either side.
- **The `Booking` aggregate gains no payment-adjacent field.** The link stays an opaque subject
  reference held on the Payments side — the same string coupling that exists today, not a new
  one — so ADR-0004's boundary is unchanged and Booking keeps no money state.

This supersedes the shared-settlement-field clause of **DEC-070 step 2** and **DEC-071**, both of
which called for a nullable settlement field on `Booking`. It does **not** disturb:

- **DEC-069** — cancelling a paid booking records a refund *obligation*; no automatic
  provider-side refund call is made. Only its representation changes (a ledger row, not a status
  on the conflated row).
- **DEC-070's rejection of option A**, re-pointing the provider-facing order id. That identifier
  is still never rewritten. The subject reference is a *different field*, internal to Payments and
  never sent to a provider, so appending to it races no in-flight callback.
- **DEC-071's product ruling** — the host picks will-pay-online / paid-at-the-desk / free at add
  time, defaulting to the tenant `PaymentTimingPolicy`. Only where the answer is stored changes:
  a settlement row, not a marker on `Booking`.

## Considered Options

- **A — a `Settlement` enum on `Booking`** (PaidOnline / PaidAtDesk / Comped / Invited /
  PendingOnline), reconciled against the presence of a payment row. Rejected: it adds a second
  source of truth about money and therefore needs a reconciliation to detect when the two
  disagree. It is also the non-standard shape — booking and POS systems record settlements as
  ledger lines against an order and derive paid-state from the balance.
- **B — one `Payment` with more statuses** (Cash / Comped / PendingOnline), dropping the unique
  index. Rejected on the two facts above: the column that would have to become non-unique is the
  one a provider callback matches on, so several rows sharing it would leave a callback picking
  `FirstOrDefault`. That is not a refactor, it is a money bug.
- **C — `Order` separate from `Payment`** (selected).
- **D — status quo**: patch each of the three defects at its own site. Rejected; that is what
  produced the duplicate-row carry-forward.

## Consequences

- A migration must backfill one `Order` per existing payment row, carrying the current order id
  as the first subject reference, or existing bookings lose their money. This is the risky step
  of #3442 and is why that issue is behaviour-neutral by design.
- Seven `FindByOrderIdAsync` call sites move to an order-by-subject lookup — six in the Payments
  application layer plus `PaymentRefundOwedOnBookingCancellationHandler` in the Web layer, which is the
  one that reaches it through the booking convention rather than through a provider order id.
- The rows already written by the step-1 carry-forward are double-counted today; #3443 must
  either reconcile them in the migration or list them for manual settlement — and say which.
  Leaving them silently double-counted is not an option.
  **#3443 chose listing, not migrating.** A carry-forward row carries no reference to the original
  booking it duplicates, so an automatic reconciliation would have to guess by amount-and-timestamp
  which cancelled booking's payment it stands for — a heuristic on money. The query is in DEC-070's
  step-2 note; staging (the only deployed environment) held zero such rows on 2026-07-30. The path
  that produced them is deleted, so the set cannot grow.
- `EventDetailClient.NeedsPayment` stops inferring "unpaid" from a missing row and reads the
  balance. This is what makes a host-added participant distinguishable again (#3416): a comp is a
  recorded row, so absence of a row means one thing only.
- A host-added participant appears in the «Оплати» feed with no new field, where today they
  appear in no money view at all.
- `INV-PAY-012` / `INV-PAY-016` (Pending is transient; a tenant-wide pending count gates
  credential rotation) must be restated against settlement rows rather than against the conflated
  row.

## Rollback / Revisit Criteria

- Revisit if a settlement ever needs to span more than one order (a single card charge covering
  several classes). The subject list makes one order carry many bookings over *time*; it does not
  model one payment settling several orders at *once*, and that would need a payment-to-order
  allocation, not a bigger `Order`.
- Revisit if a provider integration appears whose callback cannot be matched on a per-attempt
  identifier — the whole split rests on the attempt keeping a unique key of its own.
- Rollback is a migration back to one row per order and is only cheap before #3443 and #3444 have
  shipped behaviour on top of the balance.

## Related Documents

- `docs/domain/decision-log.md` — DEC-069, DEC-070, DEC-071, DEC-072
- `docs/adr/0004-define-module-boundary-and-contract-model.md`
- `docs/architecture/eventing.md`
