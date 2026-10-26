# Payments audit — issue bodies (issue #8608)

Final bodies for the issues the audit in `docs/audit/payments-audit.md` proposes, ready to create locally (`flowos issue create` — cloud sessions cannot run it). Common fields: parent relation `#8594`; milestone `M5 - Practitioner Platform`; project `FlowOS Roadmap`; `Design sources reviewed:` names what the audit read. **Priorities are proposals; Danylo decides.** Status words (Verified / Refuted / Unverified) are defined in `payments-audit.md` §3b. Priority changes after STOP 1: I2 split, payout half raised to P1 because the value reaches the DTO and UI untruncated (`payments-audit.md` §3a); card half stays P2 because every caller truncates first. Eleven issues below cover all 16 findings; I5 (AUD-PAYM-006) is a Task that must not be started before the owner's erasure ruling.

| # | Title | Type · Sev · Pri | Covers |
|---|---|---|---|
| I1 | Payments: a Refund-kind settlement row must refuse money-in transitions and oversized amounts | Bug · S2 · P2 | AUD-PAYM-001, 002 |
| I2a | Payments: the payout destination accepts a full IBAN (shown untruncated in the settings UI) | Bug · S2 · **P1** | AUD-PAYM-003 |
| I2b | Payments: `MaskedCardDisplay` accepts a full card number as `Last4` | Bug · S2 · P2 | AUD-PAYM-004 |
| I3 | Payments: a terminal `QueuedMonobankCallback` keeps the encrypted callback body (card token) | Bug · S2 · P2 | AUD-PAYM-005 |
| I4 | Payments: losing a unique-index race surfaces as a raw `DbUpdateException` | Bug · S2 · P2 | AUD-PAYM-007, 008 |
| I5 | Payments: erasure of `Payment` / `Order` personal data — **blocked: owner ruling** | Task · P1 | AUD-PAYM-006 |
| I6 | Payments: domain test gaps | Task · P2 | M06, M21, U10, AUD-PAYM-014 |
| I7 | Payments: docs drift in `invariants.md` | Task · P3 | AUD-PAYM-009 |
| I8 | Payments: conventions — domain argument errors as keys, explicit enum values, LiqPay `Last4` naming | Task · P3 | AUD-PAYM-010, 011, 016 |
| I9 | Payments: record the provider-reported amount; decide currency and LiqPay `sandbox` | Task · P3 | AUD-PAYM-012, 013 |

AUD-PAYM-015 (the finished `ClientKindClassificationBackfillJob`) is **I10**, the last entry. Its "finished" half is Unverified: it needs a database read (`audit.md` AUD-PAYM-015).

---

## I1 — Payments: a Refund-kind settlement row must refuse money-in transitions and oversized amounts

**Type:** Bug · **Priority:** P2 · **Severity:** S2

### Priority
P2

### Severity
S2 — an aggregate guard missing on a money path; latent until #6530 ships.

### Environment
Domain layer; no deployment needed to reproduce.

### Module/feature
Payments — `Payment` (settlement ledger, ADR-0017, DEC-069-A).

### Affected issue / relation (optional)
Parent #8594. Related: #5084 (the `Accept` guard this extends), #6530 (T2P refund desk entry point), #3419.

### Steps to reproduce
1. Create a Completed `Charge`, `MarkRefundOwed`, then `Payment.CreateRefundAttempt(...)`.
2. Call `attempt.MarkCompleted("cb", now)` (or `MarkFailed`, or after `InitiatePosRefund` call `MarkPosChargeCompleted`).
3. Call `Payment.CreateRefundAttempt(tenant, order, charge, charge.AmountKopecks + 1, …)`, and call it against a charge that is still `Pending`.
4. Call `Payment.CreateRecordedRefund(…, charge.AmountKopecks + 1, …)`.

`tests/Unit/FlowOS.Tests.Unit.Payments.Domain/AuditReproductionTests.cs` on branch `fix/payments-repro-tests-8608` has six tests for these steps (`Trait Finding=AUD-PAYM-001/002`).

### Expected behavior
A Refund-kind row accepts only the refund lifecycle (`MarkRefundConfirmed`, `MarkRefundRejected`, `InitiatePosRefund`), as `Accept` already does (`Payment.cs:293`). A refund row is refused (`payment.refund_amount_invalid` / `payment.refund_requires_completed`) when it exceeds what the charge it reverses can still return, or when the charge never settled.

### Actual behavior
All six calls succeed. `MarkCompleted` on a refund attempt raises `PaymentCompleted` (money received) instead of `PaymentRefundConfirmed`. `ConfirmTerminalChargeHandler` (`ConfirmTerminalChargeCommand.cs:73`) selects by provider and token only and sits behind `POST /payments/mono-terminal/callback/{tenantId}/{paymentId}`, so once `StartMonobankTerminalRefundHandler` is wired a refund attempt's id fed to that route settles the refund as a charge and leaves the original charge `RefundOwed`. The refund-amount bound exists only in the handlers (`SettleRefundCommand.cs:50-54`, `StartMonobankTerminalRefundCommand.cs:86-90`, `RecordRefundCommand.cs:46-60`).

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped aggregates; no isolation change.

### Trace IDs
AUD-PAYM-001, AUD-PAYM-002; INV-PAY-001, INV-PAY-017

### Broken Invariant
INV-PAY-001 (state machine) for Refund-kind rows; the unnumbered "refund ≤ paid" rule (matrix U01).

### Regression Test Needed
Yes — the six reproductions move into the fix PR and must pass; add one for `ConfirmTerminalChargeHandler` returning `NotApplicable` on a Refund row.

### Design sources reviewed
Design sources reviewed: `docs/domain/invariants.md` (INV-PAY-001/017), ADR-0017, DEC-069-A comments in `Payment.cs`; `Payment.cs`, `ConfirmTerminalChargeCommand.cs`, `PaymentEndpoints.cs`, `PaymentRepository.cs` (read for this audit).

---

## I2a — Payments: the payout destination accepts a full IBAN (shown untruncated in the settings UI)

**Type:** Bug · **Priority:** P1 (raised at STOP 1: the value reaches DTO and UI untruncated) · **Severity:** S2 · **Status:** Verified (reproduced, exposure traced)

### Priority
P1

### Severity
S2 — INV-PAY-015 (High) rests on naming only.

### Environment
Domain layer plus the settings page (`PaymentsSettingsBody.razor`).

### Module/feature
Payments — `PaymentProviderConnection.PayoutDestination`.

### Affected issue / relation (optional)
Parent #8594. Related: #2344.

### Steps to reproduce
`PaymentProviderConnection.Connect(owner, provider, credential, new PayoutDestination("UA213223130000026007233566001", "ФОП Іванов І.І."), …)` — or type the same into the payout field on the payments settings page. Reproduction: `Connect_WithAFullIbanAsThePayoutDisplay_IsRefused` (branch `fix/payments-repro-tests-8608`).

### Expected behavior
Only a value in the positive format below is stored; anything else throws `payment.payout_destination_invalid` (key exists: `PaymentProviderConnection.cs:163-167`).

**Proposed format** (rejects by construction, no "digit run" heuristics):

```
display  := [label SP] mask [SP] last4 [SP "·" SP note]
label    := 2–16 letters                      (IBAN, Картка, Card)
mask     := 2–8 of "•" or "*"
last4    := exactly 4 ASCII digits (use [0-9], not \d: .NET \d matches other scripts)
note     := 1–64 of letters, space, ".", "'", "-"   (no digits)
regex    := ^(?:\p{L}{2,16} )?[•*]{2,8} ?[0-9]{4}(?: · [\p{L} .'\-]{1,64})?$
```

Net effect: the whole string contains exactly one digit run, of exactly four digits, always preceded by mask characters. Length limit stays 128.

| Input | Result | Why |
|---|---|---|
| `IBAN •• 4821` | accept | label, mask, last4 |
| `IBAN •• 4821 · ФОП Іванов І.І.` | accept | the INV-PAY-015 example |
| `Картка •••• 1902` | accept | |
| `** 4821` | accept | label is optional |
| `UA213223130000026007233566001` | reject | no mask, 27 digits |
| `UA21 3223 3130 0002 6007 2335 66` | reject | spaced IBAN: no mask, digit groups |
| `UA21 3223 •• 4821` | reject | digits before the mask |
| `IBAN •• 26007233566001` | reject | more than four digits after the mask |
| `IBAN •• 482` | reject | fewer than four digits |
| `IBAN •• 4821 · UA213223130000026007233566001` | reject | digits in the note |
| `4111 1111 1111 1111` | reject | no mask |
| `IBAN 4821` | reject | no mask characters |
| *(empty)* | reject | existing rule |

Consequences to settle in the PR: the demo seeds `IBAN •• 0000 · Demo S10` (`Seeding/DemoTrialClassScenario.cs:194`) and `IBAN •• 0000 · Демо-стенд` (`DemoBookableStandScenario.cs:273`) — the first has digits in the note and must be changed (e.g. `Demo S`); existing stored rows that do not match need a read-only count on staging first and, if any exist, a one-off scrub. **Open:** `RecipientDisplayName` (free text, 256) can also carry an IBAN; business names legitimately contain digits, so no format is proposed — the maintainer decides whether to cap it or leave it.

### Actual behavior
Accepted. The path to the screen, all untruncated: UI input (`PaymentsSettingsBody.razor:122-123,249-250`) → `PaymentProviderConnectionsClient.cs:275` → column `payout_masked_account_display` (`PaymentsDbContext.cs:54`) → `PaymentProviderConnectionDto.cs:23` → rendered at `PaymentsSettingsBody.razor:112,239,647`. Not in events (`PayoutDestinationUpdated` has no display field) and not in logs.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Connection owner may be a practitioner (no tenant).

### Trace IDs
AUD-PAYM-003; INV-PAY-015

### Broken Invariant
INV-PAY-015

### Regression Test Needed
Yes — the reproduction plus one test per row of the table above.

### Design sources reviewed
Design sources reviewed: `docs/domain/invariants.md` INV-PAY-015; `PaymentProviderConnection.cs`, `PaymentProviderConnectionsClient.cs`, `PaymentsSettingsBody.razor`, `PaymentProviderConnectionDto.cs`, events (read for this audit). UI copy for the field is a `src/Web/**` change only if a hint is added — then the board gate applies.

---

## I2b — Payments: `MaskedCardDisplay` accepts a full card number as `Last4`

**Type:** Bug · **Priority:** P2 · **Severity:** S2 · **Status:** Verified (reproduced); active exposure Refuted

### Priority
P2 — stays P2: every caller truncates before the aggregate (`MonobankCallbackApplier.cs:58`, `ProcessLiqPayCallbackCommand.cs:269`), the event carries no display, nothing logs it (`payments-audit.md` §3a).

### Severity
S2

### Environment
Domain layer.

### Module/feature
Payments — `StoredPaymentMethod`, INV-PAY-005 (Critical).

### Affected issue / relation (optional)
Parent #8594. Related: #2296, DEC-067.

### Steps to reproduce
`StoredPaymentMethod.Save(…, new MaskedCardDisplay("visa", "4111111111111111", 12, 2030), …)`. Reproduction: `Save_WithAFullCardNumberAsLast4_IsRefused`.

### Expected behavior
`Last4` is exactly four characters and `Brand`/expiry are in range, else the documented key (`payment_method.raw_card_data_forbidden`, or the key chosen in I7). Note the callers' own output must pass: LiqPay's two-character suffix and the `"0000"` placeholder (see I8) — decide the rule together.

### Actual behavior
Accepted. Only `display_last4 varchar(4)` (`PaymentsDbContext.cs:270`) stops it, as an unhandled `DbUpdateException`.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped.

### Trace IDs
AUD-PAYM-004; INV-PAY-005

### Broken Invariant
INV-PAY-005

### Regression Test Needed
Yes

### Design sources reviewed
Design sources reviewed: `invariants.md` INV-PAY-005; `StoredPaymentMethod.cs`, `MaskedCardDisplay.cs`, both callback parsers (read for this audit).

---

## I3 — Payments: a terminal `QueuedMonobankCallback` keeps the encrypted callback body (card token)

**Type:** Bug · **Priority:** P2 · **Severity:** S2

### Priority
P2

### Severity
S2

### Environment
Domain layer; observable in any database after a held callback resolves.

### Module/feature
Payments — `QueuedMonobankCallback` (INV-PAY-021, #5887).

### Affected issue / relation (optional)
Parent #8594. Related: data-retention ruling (I5).

### Steps to reproduce
Build a `QueuedMonobankCallback.Received(…, isWalletCallback: true, rawBodyCipherText: "…", …)` and call `MarkReplayed`, `MarkExpired` or `MarkVerificationFailed`. Reproduction: `ATerminalQueuedCallback_NoLongerHoldsTheCiphertextOfItsBody` (3 cases).

### Expected behavior
Once a row is terminal nothing can replay it, so it holds no ciphertext: `RawBodyCipherText` (and `XSignBase64`) are cleared in the transition. The erasure pass reaches the table too.

### Actual behavior
Status and `ResolvedAt` change; the ciphertext of a body that can carry the wallet card token stays in `payments.queued_monobank_callbacks` indefinitely (`QueuedMonobankCallback.cs:81-110`; the repository has no delete and no job clears it). `MaxAge` bounds retries, not retention.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
Tenant-scoped; ciphertext is keyed to the order's payee.

### Trace IDs
AUD-PAYM-005; INV-PAY-021, INV-PAY-010

### Broken Invariant
None violated as written; the retention the INV-PAY-021 note ("bounded … aged out") implies is not delivered.

### Regression Test Needed
Yes — the reproduction, plus the first direct domain tests of the aggregate (see I6).

### Design sources reviewed
Design sources reviewed: `invariants.md` INV-PAY-021, `data-retention.md`; `QueuedMonobankCallback.cs`, `QueuedMonobankCallbackRepository.cs`, `ReconcileMonobankInvoicesCommand.cs:365-` (read for this audit).

---

## I4 — Payments: losing a unique-index race surfaces as a raw `DbUpdateException`

**Type:** Bug · **Priority:** P2 · **Severity:** S2

### Priority
P2

### Severity
S2 — an ordinary double-tap becomes an unhandled 500; same class as #4612 / #4671.

### Environment
PostgreSQL (Testcontainers reproduces it).

### Module/feature
Payments — `SettleRefundHandler`, `StartMonobankTerminalRefundHandler`, `ConnectPaymentProviderHandler`.

### Affected issue / relation (optional)
Parent #8594. Related: #4612, #4671, INV-PAY-009.

### Steps to reproduce
Run `AuditConstraintTranslationReproTests` (`tests/Integration/FlowOS.Tests.Integration.Payments.Domain`, branch `fix/payments-repro-tests-8608`, needs Docker). Each test writes the competing row from a second context between the handler's read-side check and its insert, so the race is deterministic.

### Expected behavior
`SettleRefund` loses → `InvalidOperationException("payment.refund_already_pending")`. `ConnectPaymentProvider` loses → `payment.provider_already_connected`.

### Actual behavior
`DbUpdateException` ← `PostgresException 23505` on `uq_payments_pending_refund` and on `uq_payment_provider_connections_owner_provider`. The inserts (`SettleRefundCommand.cs:84`, `StartMonobankTerminalRefundCommand.cs:124`, `ConnectPaymentProviderCommand.cs:45`) have no catch, and `PaymentRepository.TrySaveChangesAsync` answers only for `uq_payments_tenant_order_id` (`:281-286`). Secondary (not reproduced): `PaymentProviderConnection` has no concurrency token, so two concurrent `Reconnect`s lose a `CredentialVersion` increment.

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Tenant context (if applicable)
n/a

### Trace IDs
AUD-PAYM-007, AUD-PAYM-008; INV-PAY-009

### Broken Invariant
INV-PAY-009 (documented key not delivered on the race)

### Regression Test Needed
Yes — the two integration reproductions move into the fix PR.

### Design sources reviewed
Design sources reviewed: `invariants.md` INV-PAY-009; the migrations that create both indexes; `SettleRefundCommand.cs`, `ConnectPaymentProviderCommand.cs`, `PaymentRepository.cs` (read for this audit).

---

## I5 — Payments: erasure of `Payment` / `Order` personal data — blocked: owner ruling

**Type:** Task · **Priority:** P1 · **Status:** BLOCKED — owner ruling (Danylo's to give; not yet available) · Finding status: Unverified (see audit §3b)

### Parent relation
#8594 (Epic). Blocked by the owner's ruling in `docs/architecture/data-retention.md` ("The open ruling — erase vs anonymise, per module", draft #3878). **Do not start, and do not write erasure code, before the ruling is merged.**

### Task objective
Implement the Payments half of the ruling once it exists. The decision it must make, entity by entity — answer each with **erase**, **anonymise (keep the row)** or **keep unchanged**, and name what must survive for accounting:

1. **`Order`** — `ClientId` (→ sentinel, or erase?), `ClientDisplayName`, `Description` (class title; free text). Candidate survivors: `AmountDueKopecks`, `CreatedAt`, `PayByUtc`, `Payee`, `SubjectRefs` (opaque booking keys), `VoidedAt`/`VoidReason`.
2. **`Payment`** — `ClientId`, `ClientDisplayName`, `Description`, `CallbackData` (a raw provider payload; may carry card mask and payer metadata: redact fields, or delete the payload?), `RefundReason` (free text typed by a host), `RefundActorId` (the host's id, not the client's), `FailureCode`. Candidate survivors: `AmountKopecks`, `Kind`, `Status`, `Provider`, `ProviderOrderRef`, `RefundProviderTransactionReference`, all timestamps, `AcceptedMethod`.
3. **`StoredPaymentMethod`** — after `EraseToken` today `TokenHash` (deterministic SHA-256 of the card token) and `Display` (last4, expiry) remain. Keep as audit trail, or clear?
4. **`QueuedMonobankCallback`** — hard-delete the client's rows (no accounting value is claimed)? (needs I3 first)
5. **Outbox events** already written (`PaymentCreated` carries `ClientId` and `Description`) — leave the immutable log as is, or rewrite/purge payloads for an erased client?
6. **Retention floor** — the legal minimum period the ledger rows must be kept (owner/legal to state; the audit does not assert a figure) and whether anonymise-now, delete-after-period is wanted.
7. **Sentinel** — one reserved global id or a per-tenant tombstone (already an open question in the same document).

Verified, so the ruling need not worry about it: replacing `ClientId` with a shared sentinel collides with no unique key (the only client-bearing unique index, `uq_stored_payment_methods_active_token`, is filtered to Active and `EraseToken` revokes first).

### Definition of done for this task
- [ ] The ruling, answering 1–7, is merged in `data-retention.md`
- [ ] `Order`/`Payment` erase methods (idempotent; events without personal data) and a handler wired into the erasure pass beside `EraseStoredPaymentTokensHandler`
- [ ] Tests: idempotency, ledger arithmetic unchanged after erasure (`OutstandingKopecks` before = after), two erased clients of one tenant collide with nothing
- [ ] Decision on historic outbox events recorded and applied

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-006; TRC-PRIVACY (data-retention)

### Design sources reviewed
Design sources reviewed: `docs/architecture/data-retention.md` (draft ruling table), `Payment.cs`, `Order.cs`, `StoredPaymentMethod.cs`, `PaymentsDbContext.cs`, migrations with indexes (read for this audit).

### Command/Query Scope
`ErasePaymentRecordsForClient` (command, new); no new queries.

---

## I6 — Payments: domain test gaps

**Type:** Task · **Priority:** P2 · **Status:** done on branch `task/payments-test-gaps-8608` (no PR; two commits, `./dev.ps1 fast` and `./dev.ps1 test` green at HEAD — see `payments-audit.md` §6). Remaining for the PR: review, and the `Verified` mutation results below.

### Parent relation
#8594 (Epic).

### Task objective
Close the `enforced-untested` rows and the hygiene findings of the Payments audit (this is the Stage 4 slice): direct domain tests for `QueuedMonobankCallback` (M21), `ProviderToken` redaction (M06), `payment.refund_owed_reason_not_recognised` (U10) and `EraseStoredPaymentTokensHandler`; assert the exact key in the five Domain test files that assert none (`PaymentClientIdTests`, `PaymentExpiryTests`, `PaymentFailureLapseTests`, `PaymentProviderConnectionTests`, `StoredPaymentMethodTests`).

### Definition of done for this task
- [x] One test per row above, synchronous (the handler test uses one hand-written fake), asserting the exact key where it exists in code
- [x] Each new guard test seen failing once with the guard temporarily removed (§6 table)
- [x] No production code changes

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-014; INV-PAY-006, INV-PAY-021

### Design sources reviewed
Design sources reviewed: `docs/audit/payments-audit.md` (matrix M06, M21, U10); the named test files.

### Command/Query Scope
tests only

---

## I7 — Payments: docs drift in `invariants.md`

**Type:** Task · **Priority:** P3

### Parent relation
#8594 (Epic).

### Task objective
Bring the Payments section of `docs/domain/invariants.md` in line with the code: INV-PAY-001 states (`Succeeded`/`Canceled` do not exist; add `RefundOwed`, `Expired`, `RefundFailed` and the Refund-kind lifecycle); replace the keys no code throws (`payment.already_processed`, `integration.liqpay.signature_invalid`, `payment.domain_separation_violation`, `payment_method.*`, `payment.credential_exposure_forbidden`) with the real ones or mark the invariant structural; drop the "target — not yet implemented" on INV-PAY-005..008; add the eleven enforced-but-unnamed rules (matrix U01–U11). Coordinate with I1–I3 so the keys named there are the ones written.

### Definition of done for this task
- [ ] Every `Error Code:` in the Payments section is thrown somewhere in `src`, or the entry says it is structural
- [ ] U01–U11 each have an entry or a stated reason not to

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-009

### Design sources reviewed
Design sources reviewed: `docs/audit/payments-audit.md` section 2.

### Command/Query Scope
docs only

---

## I8 — Payments: conventions — domain argument errors as keys, explicit enum values

**Type:** Task · **Priority:** P3

### Parent relation
#8594 (Epic).

### Task objective
(a) Replace `ArgumentException.ThrowIfNullOrWhiteSpace` / `ThrowIfNull` in the Payments Domain (28 + 2 sites, plus the handler guards at `StartMonobankTerminalRefundCommand.cs:59-60`) with `InvalidOperationException` and a dot-namespaced key, as AGENTS.md requires — or record the exception for pure programmer-error guards. (b) AUD-PAYM-016: LiqPay's parser stores a two-character suffix in `Last4` and both parsers store the placeholder `"0000"` for a missing mask, which renders as a real-looking `•••• 0000` (`ProcessLiqPayCallbackCommand.cs:262-269`, `MonobankCallbackApplier.cs:56`) — rename the field or store what the provider gave, and show nothing for unknown. (c) Write `StoredPaymentMethodStatus` values out (`Active = 0`, `Revoked = 1`) and make the two migration filters (`status = 0`) read as that.

### Definition of done for this task
- [ ] Decision on (a) recorded; if changed, every key is localised or deliberately not user-facing
- [ ] (b) done with no migration-snapshot diff

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-010, AUD-PAYM-011, AUD-PAYM-016

### Design sources reviewed
Design sources reviewed: `AGENTS.md` (Development Rules, Code Conventions); `StoredPaymentMethodStatus.cs`, migration `20260827214725_PaymentClientIdKind.cs`.

### Command/Query Scope
n/a (refactor)

---

## I9 — Payments: record the provider-reported amount; decide currency and LiqPay `sandbox`

**Type:** Task · **Priority:** P3

### Parent relation
#8594 (Epic).

### Task objective
Decisions first, code second. (1) `ProviderReportedAmount.Flag` logs the reported amount and flags `RefundOwed(amount_mismatch)` on the minted one; decide whether to store the reported amount so a refund cannot exceed what was received. (2) Decide whether LiqPay `sandbox` may settle a non-demo tenant's order (`ProcessLiqPayCallbackCommand.cs:143,203,214`). (3) Decide whether `Order`/`Payment` need a currency (UAH is implied at `MonobankApiClient.cs:30`, `LiqPayCheckoutPayload.cs:41`, `ConfirmTerminalChargeCommand.cs:136`). Items (1) and (2) are unverified at runtime.

### Definition of done for this task
- [ ] Each of the three has a recorded decision (DEC entry or "no change")
- [ ] Code and tests for each decision that says "change"

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-012, AUD-PAYM-013

### Design sources reviewed
Design sources reviewed: `ProviderReportedAmount.cs`, `ProcessLiqPayCallbackCommand.cs`, `MonobankApiClient.cs`, `LiqPayCheckoutPayload.cs`, `ConfirmTerminalChargeCommand.cs` (read for this audit).

### Command/Query Scope
`ProcessLiqPayCallback`, `ProcessMonobankCallback`, `MarkPosChargeCompleted` (only if (1) changes)

---

## I10 — Payments: delete `ClientKindClassificationBackfillJob` if it has finished its job

**Type:** Task · **Priority:** P3

### Parent relation
#8594 (Epic). Related: #4644 (closed), #8602.

### Task objective
The job's own header says "Remove once every resolvable PaymentClientId row has been reclassified — tracked in #4644"; #4644 is closed and the job still runs on every boot (`Program.cs:1492`), injecting `PaymentsDbContext` into a Web class and reading `crm.clients` with raw SQL. Check the reconciliation log line on staging and production data (read-only), then delete the job and its test, or record why it stays.

### Definition of done for this task
- [ ] The job's last-run reclassified count is read (staging, then production via Grafana) and recorded in the PR
- [ ] Job, its call in `Program.cs` and `ClientKindClassificationBackfillJobTests` removed — or a note on #4644 / the code explaining why not

### Target milestone
M5 - Practitioner Platform

### Project
FlowOS Roadmap

### Trace IDs
AUD-PAYM-015

### Design sources reviewed
Design sources reviewed: `ClientKindClassificationBackfillJob.cs`, `Program.cs:1492`.

### Command/Query Scope
n/a (removal)
