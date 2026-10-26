# Policies

Trace ID: TRC-DOMAIN-POLICIES-001

## Purpose

Define cross-aggregate business policies that coordinate domain behavior across modules.

Policies describe decision rules and orchestration intent, not low-level implementation.

## Policy Rules

- Policies must be explicit and testable.
- Policies must be tenant-aware when data is tenant-owned.
- Policies must emit/trigger events through established contracts.
- Policies must not bypass aggregate invariants.

---

## 1. Booking Eligibility Policy

### Intent
Allow booking only when client and slot are eligible.

### Inputs
- Tenant status
- Slot state/capacity
- Client membership/visit eligibility
- Booking policy constraints

### Decision Rules
- deny if tenant suspended
- deny if slot closed/cancelled
- deny if capacity exceeded (or waitlist path)
- deny if membership/visit entitlement invalid
- allow otherwise

### Typical Error Codes
- `tenant.suspended`
- `booking.class_is_full`
- `membership.expired`
- `booking.membership_invalid`

---

## 2. Booking Cancellation Policy

### Intent
Control when booking cancellation is allowed and how outcomes propagate.

### Decision Rules
- allow cancellation within configured window
- deny cancellation past cutoff unless privileged override policy applies; DEC-274 item 2 (#7474): the participant's own cancellation past the cutoff is allowed until the class begins, without a refund
- on successful cancellation: release slot capacity and evaluate waitlist promotion

### Typical Error Code
- `booking.cancellation_window_expired`

---

## 3. Waitlist Promotion Policy

### Intent
Promote waitlisted clients consistently and fairly when capacity frees.

### Decision Rules
- deterministic priority (time-based or configured priority)
- verify eligibility again at promotion time
- if candidate invalid, skip and continue

### Notes
- promotion must be idempotent and auditable

---

## 4. Attendance Consumption Policy

### Intent
Consume entitlement only for valid attendance outcomes.

### Decision Rules
- consume visit on `AttendanceMarked` (present)
- do not consume on `NoShow` unless tenant rule explicitly enables penalties
- reverse consumption only through explicit correction flow

### Which membership is drawn from
A client may legitimately hold several memberships at one studio at the same time — the
`(TenantId, ClientId)` index is deliberately not unique. The selection is therefore a policy, not an
implementation detail, and is decided in one place: `GetUsableMembershipQuery`.

- **Expires soonest first** (owner ruling, 2026-07-20) — so the person loses the least. Spending a
  longer-dated membership first would let a paid-for one burn unused.
- **Tie-break: earliest acquired first** (`PurchasedAt`, #3744). "Expires soonest" compares *dates*, so
  two memberships ending on the same day were previously not ordered at all — the winner fell through to
  a raw Guid comparison, which is arbitrary and cannot be explained to the person whose visit it spends.
- Only a membership that is valid on the studio's *today* is a candidate; an unlimited membership is
  always a candidate despite holding `RemainingVisits = 0` by construction.
- The membership is chosen **at booking time** and recorded on the booking; consumption at seal replays
  that recorded id rather than re-selecting (#3106/#3120).

Memberships created before #3744 carry a `PurchasedAt` backfilled from `ValidFrom` — a proxy, not a
measurement, since the real acquisition moment is unrecoverable. A back-dated membership will therefore
sort as though acquired earlier than one genuinely bought before it.

### Typical Error Codes
- `membership.visits_exhausted`
- `attendance.invalid_state_transition`

---

## 5. Membership Activation Policy

### Intent
Activate membership only after valid financial/operational preconditions.

### Decision Rules
- activate after successful payment for paid plans
- activate immediately for zero-cost/promo plans when authorized
- keep activation idempotent for duplicate payment events

### Typical Error Codes
- `payment.not_confirmed`
- `membership.invalid_state_transition`

---

## 6. Payment Reconciliation Policy

### Intent
Ensure payment status convergence between internal and provider state.

### Decision Rules
- webhook signature must validate before transitions
- duplicate callbacks must be safe
- out-of-order callbacks must not corrupt final state
- uncertain states trigger reconciliation workflow

### Typical Error Codes
- `integration.liqpay.signature_invalid`
- `payment.invalid_transition`
- `payment.already_processed`

---

## 7. Refund Impact Policy

### Intent
Define downstream impact when payment is refunded.

### Decision Rules
- membership/order impact follows explicit product policy
- all refund-linked entitlement reversals require auditable transitions
- partial and full refunds handled distinctly

### Open Decision Area
- whether automatic entitlement rollback is allowed by default

---

## 8. Notification Trigger Policy

### Intent
Send relevant communications for key business events without spam/duplication.

### Decision Rules
- business events produce notification intents via event-driven mapping
- dedupe by event + recipient + channel + template key
- respect tenant settings and user preferences
- retries are bounded and tracked

### Typical Error Codes
- `notification.channel_not_configured`
- `notification.duplicate_request`

---

## 9. Localization Delivery Policy

### Intent
Deliver user-facing communication/errors in correct language context.

### Decision Rules
- language priority: tenant default -> user preference -> `uk-UA` -> `en`
- domain emits stable codes only, not localized text
- missing localization key is operationally visible

---

## 10. Gamification Reward Policy

### Intent
Grant rewards only from valid achievement/challenge facts.

### Decision Rules
- achievement unlock uniqueness enforced per client-achievement key
- reward grant idempotent per qualifying fact
- challenge completion can trigger reward or recognition based on config

### Typical Error Codes
- `gamification.achievement_already_unlocked`
- `gamification.reward_already_granted`

---

## 11. Internal Credits Policy

### Intent
Use internal value unit safely without mixing with external money states.

### Decision Rules
- internal credits accounting is separated from payment provider lifecycle
- credit grant/spend/reversal flows are auditable
- credit actions must remain tenant-scoped

### Typical Error Codes
- `credits.insufficient_balance`
- `credits.domain_separation_violation`

---

## 12. Tenant Isolation Policy

### Intent
Prevent cross-tenant data and action leakage.

### Decision Rules
- all tenant-owned queries and mutations require tenant scope
- events for tenant-owned facts include `TenantId`
- jobs/workflows execute with explicit tenant context
- privileged cross-tenant actions require elevated path and audit

### Typical Error Codes
- `tenant.isolation_violation`
- `auth.forbidden`

---

## 13. Privileged Action Audit Policy

### Intent
Guarantee traceability for sensitive operations.

### Decision Rules
- role changes, payment/refund changes, integration config changes, tenant status changes must be audited
- audit records include actor/action/tenant/timestamp/correlation and before/after when applicable

### Typical Error Code
- `audit.required_event_missing`

---

## 14. Automation Guardrail Policy

### Intent
Allow automation scale without breaking core invariants.

### Decision Rules
- automation can orchestrate; core transactional truth stays in domain modules
- workflow retries preserve idempotency and correlation context
- failed automations produce operationally visible outcomes

### Typical Error Codes
- `automation.execution_invalid_state`
- `automation.retry_idempotency_violation`

---

## Governance Notes

- Policy changes that alter business outcomes should be tracked via ADR when high-impact.
- Policies should map directly to invariant IDs and automated tests.
