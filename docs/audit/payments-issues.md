# Payments audit — issue bodies, second pass (issue #8608)

Final bodies for the issues the second audit (`docs/audit/payments-audit.md`, audited commit `1052f68`) proposes, ready to create locally (`flowos issue create` — cloud sessions cannot run it). Common fields: parent relation `#8594`; milestone `M5 - Practitioner Platform`; project `FlowOS Roadmap`; `Design sources reviewed:` names what the audit read. **Priorities are proposals; Danylo decides.** The first pass's issues are #8692–#8697, #8699 and #8700, all closed; #8701 (AUD-PAYM-010, 011), #8702 (012, 013) and #8703 (015) are still open and are **not** repeated here.

| # | Title | Type · Sev · Pri | Covers | Reproduction |
|---|---|---|---|---|
| N1 | Payments: the GDPR erase endpoint misses a client linked to an account | Bug · S1 · P1 | AUD-PAYM-017 (+ 029) | `PaymentsErasureEndpointAuditReproTests` |
| N2 | Payments: a fully refunded charge is counted twice in the order balance | Bug · S1 · P1 | AUD-PAYM-018 | `OrderLedgerAuditReproTests`, `SettleRefundLedgerAuditReproTests` |
| N3 | Payments: two requests can record the same returned excess twice | Bug · S2 · P2 | AUD-PAYM-019 | `RecordRefundRaceAuditReproTests` |
| N4 | Payments: the studio's seat-on-expiry policy can never be set | Task · S2 · P2 (decision) | AUD-PAYM-020 | none (absence) |
| N5 | Payments: who may act on money that belongs to a practitioner? | Task · S2 · P2 (owner decision) | AUD-PAYM-021 | none |
| N6 | Payments: scrub payout displays stored before the format check | Task · S2 · P2 (unverified) | AUD-PAYM-022 | none |
| N7 | Payments: domain test gaps, second pass | Task · S3 · P2 | AUD-PAYM-023, 025 | — |
| N8 | Payments: docs and small guards left by the second audit | Task · S3 · P3 | AUD-PAYM-024, 026, 027, 028 | — |

**Created on 2026-10-29:** N1 is #9009, N2 is #9010, N3 is #9011 (bugs, from the bodies below). N4 to N8 are not created: N4 and N5 wait for the owner's decisions, N7 for the approval of Stage 4.

Branches: reproductions on `fix/payments-repro-tests-8608` (tests carry `[Trait("KnownDefect", "AUD-PAYM-NNN")]`; the implementing PR takes them and drops the trait, as the Notifications audit did); the audit text on `chore/audit-payments-8608`. N7 is the Stage 4 slice and waits for the decisions at STOP 1.

---

## N1 — Payments: the GDPR erase endpoint misses a client linked to an account

**Type:** Bug · **Priority:** P1 · **Severity:** S1 · **Status:** Verified (reproduced)

### Priority
P1

### Severity
S1 — breaks the privacy invariant #2369 and #8697 exist for: after an "erased" answer a stored card token is still chargeable and the ledger still names the person.

### Environment
Web composition (`POST /admin/gdpr/erase/{clientId}`) over CRM and Payments.

### Module/feature
Payments erasure, driven from Web (`GdprEndpoints`, `PaymentPayerResolver`).

### Affected issue / relation (optional)
Parent #8594. Related: #2369, #4638, #8697.

### Steps to reproduce
1. A student has an account (platform actor) and is a CRM client of the studio linked to it; they have a saved card and a paid booking. Payments bills them under the **actor-kind** `PaymentClientId` (`PaymentPayerResolver.cs:36-38`).
2. The studio admin calls `POST /admin/gdpr/erase/{clientId}`.
3. Read the stored method and the order/payment rows.

Reproduction: `tests/Component/FlowOS.Tests.Component/PaymentsErasureEndpointAuditReproTests.cs`, `EraseEndpoint_ForAClientLinkedToAnAccount_…` on `fix/payments-repro-tests-8608` (runs the real endpoint delegate; control `…ForAClientWithNoAccount_…` passes).

### Expected behavior
The card token is erased and the orders and payments of the person are anonymised, whatever id they are billed under.

### Actual behavior
The endpoint erases the CRM client first (`GdprEndpoints.cs:41`, saved at `EraseClientDataCommand.cs:21`); `Client.Erase()` sets `LinkedActorId = null` (`Client.cs:407`); only then does it ask the resolver which id to erase (`GdprEndpoints.cs:51`), and the resolver reads the field it has just cleared (`PaymentPayerResolver.cs:36-38`) and answers the CRM-kind id. Both Payments handlers look under an id nothing was billed under. The response is 200 with `paymentTokensErased: 0`, `paymentOrdersErased: 0`, `paymentsErased: 0`, and `erasure-status` answers `isErased: true`. A second call cannot recover: the client is already erased, so the link is still gone.

**Suggested fix.** Resolve the payer id before the CRM erase and use it for both Payments handlers; or erase under both the actor-kind and the CRM-kind id. Decide what the endpoint does for a client already erased with the link lost (rows may already be unreachable by id; a one-off check on staging counts how many).

**Check in the same change (AUD-PAYM-029, unverified):** a wallet-token save after the erasure (`ProcessMonobankCallbackCommand.cs:133-135`, `ReconcileMonobankInvoicesCommand.cs:466-469`) uses `payment.ClientId`, which is by then the per-row placeholder, so a chargeable token could be stored under an id no erasure looks for. Decide whether a payment of an erased client may store a card.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped: the handler already erases only the requesting studio's rows (`ErasePaymentRecordsForClientCommand.cs`).

### Trace IDs
AUD-PAYM-017, AUD-PAYM-029; DEC-067

### Broken Invariant
No `INV-PAY` entry covers erasure (AUD-PAYM-024); the rule is DEC-067 and `data-retention.md` → *Payments ruling (#8697)*.

### Regression Test Needed
Yes — the reproduction moves into the fix PR and must pass; add the already-erased retry case.

### Design sources reviewed
Design sources reviewed: `docs/architecture/data-retention.md` (*The open ruling*, *Payments ruling (#8697)*), `GdprEndpoints.cs`, `PaymentPayerResolver.cs`, `Client.cs`, `EraseClientDataCommand.cs`, `ErasePaymentRecordsForClientCommand.cs` (read for this audit).

---

## N2 — Payments: a fully refunded charge is counted twice in the order balance

**Type:** Bug · **Priority:** P1 · **Severity:** S1 · **Status:** Verified (reproduced twice); needs a modelling decision

### Priority
P1

### Severity
S1 — breaks INV-PAY-017 (paid-state is derived from the balance) and lets the overcharge guard of INV-PAY-031 accept twice the price.

### Environment
Domain layer (`SettlementLine`, `Order`) and the refund handlers; no deployment needed to reproduce.

### Module/feature
Payments — order balance after a provider refund.

### Affected issue / relation (optional)
Parent #8594. Related: #3419 / DEC-069-A ruling #1, #5880 (the overcharge guard).

### Steps to reproduce
1. A paid order (due 10000): the charge is `Completed`; the booking is cancelled and `PaymentRefundOwedOnBookingCancellationHandler` marks the charge `RefundOwed` and leaves the order standing, because money had settled (`:83`, `:117`).
2. The host settles the refund through the provider (`SettleRefundHandler`, full amount): a `Refund` row is `Completed` and the charge is flipped to `Refunded` (`SettleRefundCommand.cs:165`; the same pair is written by `ReconcileStuckRefundsCommand.cs:257` and `ConfirmMonobankTerminalRefundCommand.cs:127`).
3. Read `order.OutstandingKopecks(rows)`.

Reproductions: `OrderLedgerAuditReproTests` (domain) and `SettleRefundLedgerAuditReproTests.AfterTheHostRefundsTheWholeCharge_…` (through the real handler), `fix/payments-repro-tests-8608`; three controls pass.

### Expected behavior
A client who paid 10000 and was refunded 10000 has net 0 settled, so the order owes its amount due once: 10000.

### Actual behavior
20000. `SettlementLine.SettledKopecks` gives a `Refunded` row 0 (`SettlementLine.cs:17-21`, "a Refunded row nets to zero") **and** a Completed `Refund` row `-amount` (`:25`); the pair subtracts the refund from a balance the charge has already stopped contributing to. Measured: `[Charge Refunded 30000, Refund Completed 30000]` → 60000, `[Charge RefundOwed 30000, Refund Completed 30000]` → 30000, `[Charge Refunded 30000]` alone (the manual path) → 30000. Consequences: `GetOutstandingOrdersInWindowQuery.cs:70` lists the order as a debt of twice its price, and `Order.EnsureChargeable` (`Order.cs:226-233`) accepts a charge of 60000 against a 30000 order. Not checked: whether the Web debt list filters orders of cancelled bookings.

**Options for the owner / `flowos-domain-designer`.**
(a) A `Refunded` charge that has a Completed refund row keeps contributing its amount (the refund row then nets it to zero). Needs `SettlementLine` to know the charge has a refund row, or the handlers to leave the charge `RefundOwed`.
(b) A `Refund` row stops subtracting once the charge it reverses is `Refunded` (needs `RefundOfPaymentId` and the target's status on the line).
(c) Stop flipping the charge to `Refunded` when a refund row exists; `Refunded` stays for the manual and reversed-by-provider paths. This changes what the host's money view shows for a refunded payment.
Recommendation: (b) or (c) after reading how `Refunded` is consumed by the feeds and the consumer census (`PaymentOutcomeConsumerCensusTests`); (a) touches the most readers.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped aggregates; no isolation change.

### Trace IDs
AUD-PAYM-018; INV-PAY-017, INV-PAY-031

### Broken Invariant
INV-PAY-017 (derived paid-state) for a fully refunded charge; INV-PAY-031 (charge ≤ outstanding) as a consequence.

### Regression Test Needed
Yes — the reproductions move into the fix PR; add a case per handler that writes the pair (`ReconcileStuckRefunds`, `ConfirmMonobankTerminalRefund`) and the existing `OrderTests.cs:137-182` lines the combined case never had.

### Design sources reviewed
Design sources reviewed: `docs/domain/invariants.md` (INV-PAY-017/028/029/031), ADR-0017, DEC-069-A comments in `Payment.cs` and `SettlementLine.cs`; `SettleRefundCommand.cs`, `ConfirmMonobankTerminalRefundCommand.cs`, `PaymentRefundOwedOnBookingCancellationHandler.cs`, `GetOutstandingOrdersInWindowQuery.cs` (read for this audit).

---

## N3 — Payments: two requests can record the same returned excess twice

**Type:** Bug · **Priority:** P2 · **Severity:** S2 · **Status:** Verified (reproduced)

### Priority
P2

### Severity
S2 — "refund ≤ paid" is not race-safe on the recorded-refund path; the ledger then says the studio returned twice what it did.

### Environment
PostgreSQL; two concurrent requests (a double tap, two hosts).

### Module/feature
Payments — `RecordRefundHandler` («повернути надлишок»).

### Affected issue / relation (optional)
Parent #8594. Related: #5883, #7329 (the lock `RemindToPay` takes for the same shape).

### Steps to reproduce
An order due 10000 collected twice (over-settled by 10000). Two `RecordRefundCommand`s for 10000 reach the handler together; the second reads the ledger before the first has inserted. Reproduction: `RecordRefundRaceAuditReproTests.RecordRefund_LosingTheRaceForTheSameExcess_…` (Testcontainers; the rival commits between the handler's read and its insert); control `…AskedTwiceInSequence_RefusesTheSecond` passes.

### Expected behavior
The second request is refused (`payment.order_not_over_settled` or `payment.refund_amount_invalid`); the excess is recorded as returned once.

### Actual behavior
Both succeed: 20000 kopecks recorded as returned against an excess of 10000. `RecordRefundCommand.cs:42-66` reads, checks and inserts with no lock; the refund row is born Completed (`Payment.cs:198`), so the partial unique index on Pending refunds (`20260801160734_AddPaymentRefundLedgerColumns.cs:75-77`) does not see it. `RemindToPayHandler` takes `IOrderRepository.LockSubjectAsync` before reading (`RemindToPayCommand.cs:35`); this handler does not.

**Suggested fix.** Take the same per-order advisory lock before the read (smallest); or add a constraint that a recorded refund cannot exceed the order's excess. Check `StartMonobankTerminalRefundHandler`/`SettleRefundHandler` are covered by the Pending index (they are, per INV-PAY-030).

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped; the lock is keyed on (tenant, subject).

### Trace IDs
AUD-PAYM-019; INV-PAY-029

### Broken Invariant
INV-PAY-029 (refund ≤ what is still refundable) under concurrency.

### Regression Test Needed
Yes — the reproduction moves into the fix PR and must pass.

### Design sources reviewed
Design sources reviewed: `docs/domain/invariants.md` (INV-PAY-026/029/030), `RecordRefundCommand.cs`, `RemindToPayCommand.cs`, `Payment.cs` (`CreateRecordedRefund`), the migration that creates `uq_payments_pending_refund` (read for this audit).

---

## N4 — Payments: the studio's seat-on-expiry policy can never be set

**Type:** Task · **Priority:** P2 · **Severity:** S2 · **Status:** Verified (caller search with a control); needs a decision

### Parent relation
#8594 (Epic).

### Task objective
`PaymentExpirySeatPolicy` has three values (owner ruling #3639: `ReleaseOnExpiry`, `HoldUntilClassStart`, `NotifyHostOnly`) and INV-PAY-025 defines a different pay-by deadline for the held-seat values, but nothing can set a value other than the default. `SetPaymentTimingPolicyHandler` creates the policy without it (`SetPaymentTimingPolicyCommand.cs:24`) and never updates it; `TenantPaymentPolicy.SetExpirySeatPolicy` (`:49-53`) has no caller in `src` or `tests`; the column (`PaymentsDbContext.cs:336`) has no other writer. Every studio therefore releases an unpaid seat on expiry, and the held-seat branches (`OrderPayBy.cs:34`, `SeatReleaseOnPaymentAbandonmentHandler.cs:124`) are unreachable in production. Decide: expose the setting (a command, a field on the payments settings tab — a board is needed first, `AGENTS.md` → board-index gate) or remove `HoldUntilClassStart`/`NotifyHostOnly`, the setter and the INV-PAY-025 text that depends on them.

### Definition of done for this task
- [ ] Owner decision recorded on this issue (expose or remove)
- [ ] If exposed: a command that sets the value with its test, and the settings control drawn on a board and built from it; if removed: the enum values, the setter, the branches and the invariant text, with an ordinal-safe handling of any stored value (the column is persisted by ordinal)
- [ ] `TenantPaymentPolicy` has a Domain test for whichever setters remain (its three mutants are NoCoverage)

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-020; INV-PAY-025

### Design sources reviewed
Design sources reviewed: `docs/domain/invariants.md` (INV-PAY-025), `TenantPaymentPolicy.cs`, `SetPaymentTimingPolicyCommand.cs`, `OrderPayBy.cs`, `SeatReleaseOnPaymentAbandonmentHandler.cs`, `PaymentsDbContext.cs`; grep for every writer of `ExpirySeatPolicy` / `expiry_seat_policy` in `src` and `scripts`. Not read: `docs/ui` (whether a board for this control exists).

### Command/Query Scope
`SetPaymentTimingPolicyCommand` (or a sibling); `GetPaymentExpirySeatPolicyQuery`.

---

## N5 — Payments: who may act on money that belongs to a practitioner?

**Type:** Task · **Priority:** P2 · **Severity:** S2 · **Status:** Ambiguous (owner decision); not reproduced

### Parent relation
#8594 (Epic).

### Task objective
Accept, manual refund and provider refund are authorised by the studio alone: `HostPaymentClient` passes `(tenantId, paymentId)` (`HostPaymentClient.cs:424` and neighbours), the studio's payment list returns every payment of the tenant including orders whose `Payee` is a hoteling practitioner (`PaymentRepository.cs:41-46`, `GetTenantPaymentsInWindowQuery.cs:37`), and the refund then runs through the payee's rail (`SettleRefundCommand.cs:99`) — the practitioner's merchant credential. `TeacherPaymentClient.cs:23-27` records that "no actor-scoped authorization rule exists yet". Decide whether the venue's admin may accept, record and refund money whose payee is a guest practitioner; if not, the handlers need the acting party and a rule (the payee, or an admin of the payee's tenant), with the studio's list limited accordingly.

### Definition of done for this task
- [ ] Owner decision recorded on this issue
- [ ] If restricted: the rule as an invariant (`INV-PAY-040`), enforced where the money moves (Application, not only the Web client), with tests for the venue admin, the payee and a third party

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-021; DEC-094

### Design sources reviewed
Design sources reviewed: `HostPaymentClient.cs`, `TeacherPaymentClient.cs`, `SettleRefundCommand.cs`, `PaymentRepository.cs`, `GetTenantPaymentsInWindowQuery.cs`; DEC-094 as quoted in the code comments. Not read: the decision log entry itself.

### Command/Query Scope
`AcceptPaymentCommand`, `RefundPaymentCommand`, `SettleRefundCommand`, `RecordRefundCommand`, `RecordOfflinePaymentCommand`.

---

## N6 — Payments: scrub payout displays stored before the format check

**Type:** Task · **Priority:** P2 · **Severity:** S2 · **Status:** Unverified (needs a data read)

### Parent relation
#8594 (Epic).

### Task objective
#8693 made the payout display a positive format, but it is checked only when a value is written (`PaymentProviderConnection.cs:163-167`). No migration touched `payout_masked_account_display` after the one that created the column, so a full IBAN stored before the fix is still there, and the first audit traced it to the settings page untruncated (`PaymentsSettingsBody.razor:112,239`, not re-read in the second). Count the rows that do not match `PayoutDestination.IsValidDisplay` on staging; a production read is the owner's call (`AGENTS.md` → *Production*). Scrub them with a one-off migration if any exist. `RecipientDisplayName` (free text) is still unconstrained; decide whether to cap it.

### Definition of done for this task
- [ ] A read-only count on staging, reported on this issue (the audit could not run it)
- [ ] If non-zero: a one-off migration (or Web startup task, like the other backfills) that replaces a non-matching value with a masked form, and a test over seeded legacy rows
- [ ] Decision on `RecipientDisplayName`

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-022; INV-PAY-015

### Design sources reviewed
Design sources reviewed: `PayoutDestination.cs`, `PaymentProviderConnection.cs`, the Payments migration list; `docs/audit` first pass §3a (exposure trace, not re-measured).

### Command/Query Scope
`UpdatePayoutDestinationCommand`, `ConnectPaymentProviderCommand`; a one-off scrub.

---

## N7 — Payments: domain test gaps, second pass

**Type:** Task · **Priority:** P2 · **Severity:** S3 · **Status:** Proposed (Stage 4 target; waits for STOP 1 decisions)

### Parent relation
#8594 (Epic).

### Task objective
Close the `enforced-untested` rows the second audit found, with domain-level synchronous tests and exact keys, no production code: M04 (add Payments to `ProjectDependencyRulesTests.M1Modules`, `:11`); M28 (`RequireChargeKind` on `MarkCompletedByMonobank` and `MarkFailedByMonobank`); `Order.EnsureChargeable` at the aggregate (both keys); `SettlementLine` — a `CreditOwed` row never contributes; the full-amount boundary of `CreateRecordedRefund` (`Payment.cs:187`); `MarkRefundedManually` (guard, key, event); the nine `payment.invalid_transition`/`payment.pos_charge_not_initiated` throws named in the audit §6; the keys `payment.refund_owed_requires_completed` and `payment.stored_method_not_found`; the idempotent return of `Order.Erase`/`Payment.Erase`; the expiry bounds of `StoredPaymentMethod`. Each new guard test is seen failing once with its guard removed.

### Definition of done for this task
- [ ] One test per item above, synchronous, fixed instants (no `DateTimeOffset.UtcNow`), exact keys where the key exists
- [ ] Each guard test seen failing with the guard temporarily removed, then restored
- [ ] `./dev.ps1 fast` and `./dev.ps1 test` green; the mutation score re-measured and written to `docs/process/quality-gates.md` if the Payments row there exists

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-023, AUD-PAYM-025; INV-PAY-001, INV-PAY-004, INV-PAY-017, INV-PAY-028, INV-PAY-031

### Design sources reviewed
Design sources reviewed: `docs/audit/payments-audit.md` (matrix M04, M28, M31; §6 mutation survivors).

### Command/Query Scope
tests only

---

## N8 — Payments: docs and small guards left by the second audit

**Type:** Task · **Priority:** P3 · **Severity:** S3

### Parent relation
#8594 (Epic).

### Task objective
(a) AUD-PAYM-024: `docs/architecture/data-retention.md` still presents *The open ruling* as a blocker for Payments although *Payments ruling (#8697)* is ruled and shipped — say which rows are ruled; add `INV-PAY-040` (erasure of a client's `Order`/`Payment` rows) and an entry for `StoredPaymentMethod.EraseToken`; fix INV-PAY-013's error code (`tenant.isolation_violation` is not thrown). (b) AUD-PAYM-026: take a `TimeProvider` in `Payment.Create` and the Application handlers that read `DateTimeOffset.UtcNow` (start with the refund and expiry paths), as `ErasePaymentRecordsForClientHandler` already does. (c) AUD-PAYM-027: restrict `MaskedCardDisplay.Brand` to the `CardBrand` values. (d) AUD-PAYM-028: add a row version to `PaymentProviderConnection`.

### Definition of done for this task
- [ ] (a) docs only; (b)–(d) each with a test (the `Brand` and row-version ones fail before the change)
- [ ] No behaviour change outside the four items

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-024, AUD-PAYM-026, AUD-PAYM-027, AUD-PAYM-028

### Design sources reviewed
Design sources reviewed: `docs/architecture/data-retention.md`, `docs/domain/invariants.md` (Payments section), `Payment.cs`, `StoredPaymentMethod.cs`, `PaymentsDbContext.cs`.

### Command/Query Scope
none (docs + domain guards)
