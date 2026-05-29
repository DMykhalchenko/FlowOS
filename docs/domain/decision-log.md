# Decision Log

## Purpose

Track high-impact domain and architecture decisions that are open, pending, or finalized.

Use this log to prevent implicit decisions and silent drift.

## Status Values

- `Open`
- `Proposed`
- `Decided`
- `Deprecated`

## Priority Values

- `P0` critical
- `P1` high
- `P2` medium

## Decision Format

- ID
- Title
- Status
- Priority
- Owner
- Decision Deadline
- Context
- Options
- Current Direction
- Impacted Docs
- Risks if Delayed
- Next Action

---

## DEC-001
- Title: Booking capacity final authority
- Status: Open
- Priority: P0
- Owner: Domain Lead (Scheduling + Booking)
- Decision Deadline: 2026-06-12
- Context: capacity checked in scheduling vs booking confirmation boundary
- Options:
  - A: scheduling authoritative capacity service
  - B: booking authoritative final check
- Current Direction: B (booking final authority, scheduling advisory)
- Impacted Docs: `domain/aggregates.md`, `domain/invariants.md`, `domain/policies.md`
- Risks if Delayed: oversubscription edge cases
- Next Action: finalize invariant/test ownership

## DEC-002
- Title: Waitlist promotion rule
- Status: Proposed
- Priority: P1
- Owner: Product + Booking owner
- Decision Deadline: 2026-06-19
- Context: fairness and operational predictability
- Options:
  - A: strict FIFO
  - B: priority tiers + FIFO in tier
- Current Direction: A (FIFO) for MVP
- Impacted Docs: `domain/workflows.md`, `domain/policies.md`
- Risks if Delayed: inconsistent promotion behavior
- Next Action: approve tenant configurability scope

## DEC-003
- Title: Membership freeze and refund coupling
- Status: Open
- Priority: P0
- Owner: Product + Payments + Memberships
- Decision Deadline: 2026-06-20
- Context: entitlement state vs financial rollback
- Options:
  - A: freeze independent from refunds
  - B: refund may trigger entitlement rollback
- Current Direction: A for MVP, B later with explicit policy
- Impacted Docs: `domain/workflows.md`, `architecture/payments-patterns` (conceptually), `domain/policies.md`
- Risks if Delayed: conflicting support decisions
- Next Action: define explicit refund impact matrix

## DEC-004
- Title: Gift certificate partial redemption behavior
- Status: Proposed
- Priority: P1
- Owner: Commerce owner
- Decision Deadline: 2026-06-26
- Context: remaining balance semantics and idempotency
- Options:
  - A: single-use certificate
  - B: multi-use with remaining balance
- Current Direction: B (multi-use), with strict versioned balance updates
- Impacted Docs: `domain/aggregates.md`, `domain/invariants.md`, `domain/workflows.md`
- Risks if Delayed: redemption ambiguity and accounting issues
- Next Action: define rounding and expiry-after-partial rules

## DEC-005
- Title: Notification quiet-hours default policy
- Status: Open
- Priority: P1
- Owner: Notifications owner + Product
- Decision Deadline: 2026-06-18
- Context: user experience and compliance expectations
- Options:
  - A: no global quiet-hours, tenant configurable
  - B: default quiet-hours with tenant override
- Current Direction: B
- Impacted Docs: `architecture/notification-architecture.md`, `domain/policies.md`
- Risks if Delayed: inconsistent user messaging behavior
- Next Action: define per-channel exceptions

## DEC-006
- Title: Event contract versioning strategy
- Status: Open
- Priority: P0
- Owner: Architecture owner
- Decision Deadline: 2026-06-14
- Context: long-term backward compatibility
- Options:
  - A: explicit version field in event envelope
  - B: versioned event names/contracts
- Current Direction: A
- Impacted Docs: `architecture/eventing.md`, `domain/events.md`
- Risks if Delayed: brittle integration evolution
- Next Action: ADR draft with migration examples

## DEC-007
- Title: Outbox/inbox reliability baseline
- Status: Proposed
- Priority: P0
- Owner: Architecture owner
- Decision Deadline: 2026-06-16
- Context: guaranteed event publication/consumption safety
- Options:
  - A: outbox only (publisher side)
  - B: outbox + inbox/idempotency store
- Current Direction: B for critical flows
- Impacted Docs: `architecture/eventing.md`, `architecture/testing-strategy.md`
- Risks if Delayed: duplicate/missed event side effects
- Next Action: ADR with critical-flow scope

## DEC-008
- Title: Trial plan conversion policy
- Status: Open
- Priority: P2
- Owner: Product
- Decision Deadline: 2026-07-01
- Context: monetization and onboarding strategy
- Options:
  - A: fixed-duration trial
  - B: usage-limited trial
  - C: hybrid
- Current Direction: C
- Impacted Docs: `product/licensing-and-monetization.md`, `planning/development-roadmap.md`
- Risks if Delayed: GTM ambiguity
- Next Action: finalize conversion triggers and grace period

## DEC-009
- Title: Instructor access granularity
- Status: Proposed
- Priority: P1
- Owner: Identity & Access owner
- Decision Deadline: 2026-06-17
- Context: own-classes-only policy details
- Options:
  - A: strict own-slot scope
  - B: own-slot + delegated temporary scope
- Current Direction: A in MVP
- Impacted Docs: `architecture/authorization-model.md`, `domain/context-map.md`
- Risks if Delayed: authorization inconsistency
- Next Action: define temporary delegation roadmap item

## DEC-010
- Title: Internal credits expiration policy
- Status: Open
- Priority: P1
- Owner: Product + Payments + Gamification
- Decision Deadline: 2026-06-24
- Context: credits lifecycle and liability handling
- Options:
  - A: no expiry
  - B: fixed expiry
  - C: configurable expiry per tenant plan
- Current Direction: C (post-MVP), A in MVP
- Impacted Docs: `domain/policies.md`, `domain/invariants.md`, `product/licensing-and-monetization.md`
- Risks if Delayed: inconsistent commercial behavior
- Next Action: define accounting and user-notification implications

---

## Operating Rules

- Review decision log weekly during planning/triage.
- Escalate `P0` decisions blocking active milestone work.
- Convert `Decided` items into ADRs when architectural impact is high.
- Update impacted docs in same change when decision status changes.
