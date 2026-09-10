# Payment Patterns

Trace ID: TRC-PATTERN-PAYMENT-001
Related: TRC-DOCS-NORM-S4-001 (settlement contour resolutions S4, 2026-06-14)

## Purpose

Define payment workflow boundaries for FlowOS with LiqPay as primary provider.
The settlement contour (money) is entirely separate from the trust contour (Довіра) —
payment presence/absence is never a source of a trust delta (DISC-003 / invariant 3).

## Settlement Contour Overview (RES-S4-1)

FlowOS models three payment flows, each supporting online and offline settlement:

| Flow | Direction | Mode |
|---|---|---|
| Session fee | Student → Host (studio) | Online (LiqPay) or offline (recorded fact) |
| Space rent | Teacher → Host | Online (LiqPay) or offline (recorded fact); option C: recorded fact on teacher↔host edge |
| Teacher payout | Host → Teacher | Online or offline |

**Offline / recorded-fact mode:** the system records that settlement occurred (or did not)
as a FACT; no funds are moved or held by the platform. Settlement status is state on the
relevant domain edge or entity. The system never acts as a custodian or money transmitter
(PRINCIPLE-001: the system surfaces ordinary settlement, does not execute or hold it).

**Settlement vs. trust/proof scope — online sessions:** the settlement contour supports
online payments regardless of session mode, but the trust contour does not: online sessions
have no physical Host anchor, and proof-of-participation for them is deferred
(`trust-mechanism-spec.md` K4, open). ToS/Payment Policy language must not imply an online
session carries the same trust/proof guarantees as a physical one — scope such language to
the physical-presence baseline or state the online limitation explicitly (DEC-086 note).

## Domain Separation Rules

- Separate student-to-host (session fees) from host-to-platform (platform billing subscription).
- Do not share state models between these two payment domains.
- Keep payment orchestration in the Payments module, not in UI components.
- Keep internal credits separate from external money/payment provider states.
- **Internal credits = state/rights (entitlements), NOT money balances.** Credits represent
  a right to a specific future service (e.g. "owed one session"). They are non-transferable,
  non-tradeable, and hold no monetary value in the system (see §Entitlement Mapping).

## Workflow Patterns

### Online payment flow (LiqPay)

Standard online flow:

1. create checkout request
2. store pending payment intent/state
3. redirect client to provider flow
4. validate callback/webhook signature and payload
5. reconcile final status asynchronously
6. publish payment status events for downstream modules

### Offline / recorded-fact flow

Offline settlement (cash, bank transfer, agreed outside the system):

1. Host (or host staff) records that settlement occurred / did not occur
2. System stores the settlement fact (status + recorded-by + timestamp) on the relevant entity
3. No funds are moved or held; no provider interaction
4. Publish settlement-status-recorded event for downstream modules
5. State transitions are auditable and idempotent (same status recorded twice = idempotent)

Offline mode is a first-class settlement mode, not a fallback. Both online and offline
statuses flow through the same status model below.

### Prepayment as commitment (RES-S4-2)

Prepayment at registration is part of the commitment (Намір / "word"), not the act's
constitution. **Presence (the "deed") still constitutes the act** — paying ≠ attending.
In the trust contour, a paid and an unpaid commitment are indistinguishable: money confers
no trust priority (invariant 4 — Довіра is non-convertible). The distinction between paid
and unpaid commitment exists only in the settlement contour.

No-show after prepayment: the act did not occur (no presence → no act). Refund policy and
resolution are participant decisions, not system judgments.

### Teacher→Host rent (RES-S4-1, option C — owner-confirmed)

Rent paid by a Teacher to a Host for space use is a **recorded fact on the teacher↔host
edge**, not a separate INV-PAY platform payment lane. The system records the fact (terms,
amount if declared, settlement mode) without moving or holding funds. This is consistent
with PRINCIPLE-001: the system surfaces ordinary settlement, does not execute it.

### Automated split distribution (RES-S4-4 — POST-MVP)

Automatic distribution of session revenue by pre-agreed terms (teacher share, host rent
share) is deferred post-MVP. When built:
- System = recorder of terms + calculator of the split; execution goes through the payment
  provider, not the platform (avoids money-transmitter classification).
- Split applies to online payments only; offline (cash) stays manual/recorded-fact.
- Pre-agreed terms are an attribute of the teacher↔host relationship (rent lives on that edge).
- **The split allocates teacher share and host share only — never a platform share.** Platform
  income is flat-rate tool access, never a percentage of session or practitioner revenue, per
  constitution II.3 and DEC-086 (decision-log.md). This is stated explicitly here, not left
  implicit by omission, so a future implementer of this POST-MVP feature has a citable
  constraint to design against.

## State Pattern

Recommended status states:

- Pending — payment created, awaiting confirmation
- Authorized (optional — online only)
- Succeeded — provider-settled online payment
- Failed
- Canceled
- Accepted — host-confirmed offline receipt (cash / POS / manual online); replaces the earlier `RecordedFact` concept. `RecordOfflinePaymentCommand` creates a payment and transitions directly to Accepted in one step.
- Refunded — permitted from `Succeeded` or `Accepted`. `MarkRefunded(reason, now)` requires a mandatory reason. Consumers of `PaymentRefunded` must not assume a prior `PaymentSucceeded` — an `Accepted` → `Refunded` path is valid.

State transitions must be auditable and idempotent.

Internal credit transactions must also be auditable and idempotent.

### Refund lifecycle — no outbox consumer, by design (#3913)

`Payment.cs`'s five refund transitions (`MarkRefundOwed`, `MarkRefunded`, `MarkRefundedManually`,
`MarkRefundConfirmed`, `MarkRefundRejected`) raise `PaymentRefundOwed` / `PaymentRefunded` /
`PaymentRefundedManually` / `PaymentRefundConfirmed` / `PaymentRefundRejected`, and **none of the five has a
registered `IOutboxEventHandler`** — confirmed by grep of every `AddScoped<IOutboxEventHandler, ...>()`
registration in `Program.cs` against every handler's declared `EventType` (#3913 audit, 2026-08-12).
Audited and found to be a **justified absence**, not a gap:

- All five are host- and/or client-facing bookkeeping facts, read directly off the queried `Payment`
  row/DTO rather than pushed. The host detail sheet (`PaymentDetail.razor`) reads `RefundedAt` and
  `RefundOwedAt` straight off the feed row it already has, and gates its own "settle the refund" action on
  `Status == RefundOwed` (#3444). The client receipt page (`BookingPage.razor`) reads `PaymentStatus.Refunded`
  the same way.
- `PaymentRefundConfirmed` and `PaymentRefundRejected` (both raised on the Refund-kind attempt row, never the
  charge row) reach the host **synchronously** as the return value of `SettleRefundCommand` →
  `HostPaymentClient.SettleRefundAsync` when triggered by a host action, and via `ReconcileStuckRefundsCommand`
  otherwise — in the reject case, the original charge row deliberately stays `RefundOwed` so the same
  `RefundOwedAt` read path re-surfaces the "still owed" fact regardless of which path resolved it.
- No backlog item asks for a push notification on any of the five — `PaymentHostNotificationHandler`
  (#3872/#3821, the "studio learns nothing" notification) explicitly excludes them: it fans out only over
  the four *money-in* settlement events and re-reads the row's current status specifically to avoid
  announcing a stale "you were paid" fact on a row that has since moved to `RefundOwed`/`Refunded`.

Per-event detail and the exact reading code are recorded in `docs/domain/events.md` under each event's own
entry, and in the machine-checked matrix `tests/Architecture/FlowOS.Tests.Architecture/Payments/PaymentOutcomeConsumerCensusTests.cs`
(#3909).

## Unattempted-order sweep — announce, never void (#3988/#3991/#4000)

An order whose checkout was refused *before* any `Payment` row existed is invisible to every other net in
this module, because all of them are predicates over a `Payment` (`ExpireStalePayments` takes `Pending`,
`LapseFailedPayments` takes `Failed`, the cancellation handlers key on a payment *event*). With zero rows
there is nothing for a predicate to be true of. `PaymentExpiryWorker`'s third sweep closes that hole:
`LapseUnattemptedOrdersCommand` finds live orders older than the 24h `Ttl` with no settlement row
(`IOrderRepository.GetUnattemptedAsync`, an anti-join), and `Order.LapseWithoutAttempt` sets an
`AttemptLapsedAt` marker and raises `OrderAbandonedWithoutAttempt`.

**It announces; it does not void.** A subject ref is opaque to Payments by design (ADR-0004) and the right
reaction differs by owner: pay-then-get means a membership with no money is nothing and should be
cancelled, while book-then-pay means a booking's unattempted order is a **held seat the studio can still
settle at the desk**. Voiding centrally would destroy the second to fix the first, so the Web-layer
subscriber decides.

**#5566 — the booking subscriber, and why "settle at the desk" is only most of the answer.** That
asymmetry holds under `Off`/`Optional`, where an unpaid booking is a legal state (owner ruling on #3639).
Under **`Required` + `ReleaseOnExpiry` it does not**: the studio said the class must be paid for online,
and a seat that never started a payment is held against class capacity by a booking nobody will ever
collect on. Both existing seat-release routes are events raised BY a payment row, so a booking whose
checkout never started reached neither — measured on production 2026-09-10 as a `Confirmed` booking, an
order owing 300,00 ₴, and zero payment rows anywhere in the database. `ReleaseSeatOnOrderUnattemptedHandler`
is the third route, and `BookingPaymentOrderId.Prefix` is back in the sweep's announced set alongside it.
The cost #3991 measured is real and now paid deliberately: an `Off`/`Optional` studio's ordinary unpaid
book-then-pay orders are announced again — once each, since the marker is a one-way door — and declined at
the subscriber's timing gate. A row claimed by nobody and a row whose claimant decided it had nothing to do
are different things.

**Two owner rulings, 2026-09-10, both about how far that reaches.** *(1)* It releases **every** such seat,
not only one a student opened: a host's `Unsettled` participant, a Telegram-bot booking and a `POST /bookings`
booking all have no payment row either, and on a `Required` studio all of them are released 24h after
confirmation. Required means required. *(2)* `AttemptLapsedAt` is stamped by the **sweep**, before the timing
policy is read at drain time, so a studio that later switches to `Required` keeps the seats it was already
holding — a policy change governs new bookings, not old seats. That is accepted, not a defect: unlike the
#4000 residue below, a subscriber existed and declined.

**The sweep is scoped to subjects that have a subscriber** (#3991). `AddPaymentsInfrastructure` takes the
announced prefixes from `Program.cs`, next to the handler registrations, so the two facts sit in one place —
*adding an `OrderAbandonedWithoutAttempt` subscriber for a new kind of subject means adding its prefix
there too, or the sweep will never announce that kind at all.*

### The marker is a one-way door — why the pre-#3991 residue was cleared (#4000)

`LapseWithoutAttempt` returns early on a non-null `AttemptLapsedAt`, permanently; `GetUnattemptedAsync`'s
filter and the partial index `ix_orders_unattempted_created_at` both exclude a marked row. That is correct
for a row whose subscriber saw the announcement, and a trap for one whose subject had no subscriber: the
row stays invisible to a subscriber added later, and looks exactly like a row that was correctly handled.

#3988 shipped announcing every subject and ran that way for ~55 minutes on staging before #3991 deployed,
marking orders nobody listens for. **Decision: cleared, not accepted** — via the data migration
`20260812210756_ClearPreScopeAttemptLapseMarkers`, so every stand converges rather than depending on
someone remembering to run SQL.

It clears the marker on orders that are **otherwise still sweepable** — live, unsettled, non-tombstone —
and that predicate is the point. It is not keyed on subject shape, because which refs went unsubscribed is
a Web-layer fact this module must not learn (ADR-0004). It is also **not keyed on a timestamp**, which was
the first attempt and is subtly wrong: only staging auto-deploys on merge, while prod and demo are promoted
manually by digest, so a stand running the #3988 digest necessarily runs it *after* any instant measured on
staging — the environments a staging-derived cutoff most needs to describe are exactly the ones it cannot.
Targeting the stuck state instead is environment-independent, and it also removes the re-announcement
question rather than answering it: a marker on a voided or settled order is left standing, because
`GetUnattemptedAsync` excludes those rows anyway and clearing it would change nothing.

## Entitlement Mapping (RES-S4-3)

"Entitlement" is an umbrella concept over existing constructs; it is NOT a new aggregate:

| Scenario | Maps to | Module |
|---|---|---|
| "Student is owed one session" (reschedule after cancellation) | **internal credit** | Payments |
| "Student has right to N or unlimited sessions" (pass/membership) | **membership** | Memberships |

Both represent **state / a right to a specific future service** — they are non-transferable,
non-tradeable, and cannot be accumulated as money. The moment a credit or membership could be
transferred or exchanged, it becomes quasi-currency, exposing the platform to Article II risk
(Довіра non-convertibility) and money-transmitter classification.

Verify: Memberships and Payments-internal-credit modules must hold state/right, not a money
balance. The term "wallet" in this codebase refers to internal credit accounting, not a
monetary balance — confirm the implementation does not store a Decimal money amount as the
primary wallet balance.

## Security Pattern

- verify LiqPay callback authenticity before state changes
- never trust raw callback status without validation
- do not log sensitive secrets or card data

## Testing Pattern

Add integration tests for:

- valid callback signature path
- invalid callback signature rejection
- duplicate callback idempotency
- reconciliation update path
