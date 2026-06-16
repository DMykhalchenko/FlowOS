# ADR-0012: Act & Proof-of-Participation (Occurrence Proof + Nature-Matched Edges)

- Status: Accepted
- Date: 2026-06-16
- Trace ID: TRC-ADR-0012
- Related: TRC-ACT-PRESENCE-001 (blueprint), DEC-039..044, GAP-3 + RES-005 / EDGE-001 / K5 (trust-mechanism-spec), TRC-TRUST-LEDGER-001 (M6 ledger, ADR-0010 sibling), ADR-0001 (modular monolith), ADR-0002 (shared Postgres + TenantId)

## Context

M7 (epic #1079) requires that trust signals be **valid by construction**: an act is
recorded only when a real gathering occurred (GAP-3 / RES-005), trust moves only
along nature-matched edges (EDGE-001 / K5), and occurrence is proven without the
system becoming a judge (trust-economy invariant 3 / DEC-023). This is the act/
occurrence half deferred from the sibling relationship design (TRC-TEACHER-STUDENT-REL-001,
ADR-0010) to Epic #452.

Two decisions cross the "high architectural impact" threshold and need an ADR rather
than decision-log entries alone: (1) *where* the act/presence model is owned and how
it reaches the platform M6 ledger across the tenant→platform seam; (2) the
**no student↔student edge** anti-gaming rule, which is the load-bearing market-thesis
defense and must be enforced structurally, not by convention.

## Decision

**1. Own the act in the tenant-scoped `Attendance` context, extended — no new module
(DEC-039).** The `ActOccurrence` aggregate (`ITenantOwned`) and the `IPresenceProof`
domain port are the constitutional successor of `AttendanceRecord`. The
`ScheduleSlot` stays in `Scheduling` (DEC-031); "slot = pre-signed contract" is a
reading of the existing slot, not a new aggregate (DEC-040 — slot/booking model
untouched; `AttendanceMarked` preserved via republish on seal).

**2. `IPresenceProof` is a domain port; first impl = mutual human confirmation +
independent Host-anchor (DEC-043).** The port answers one question — did the
required, distinct-subject parts assemble? It never asserts quality and never emits a
trust delta (OPEN-K1 held). It survives the dead-phone and combined-roles tests.
Crypto is a deferred optional impl of the **same** port: identity-preserving
signature aggregation, **never Shamir** (proof-of-participation is not secret-sharing;
threshold shares are anonymous/forwardable — the opposite of what trust between named
people requires).

**3. Trust moves only along nature-matched edges; no student↔student (DEC-042).**
Eligible edges: student↔teacher (knowledge), student↔host and teacher↔host (space);
teacher↔host eligibility is **exactly one per occurrence** regardless of N students.
The student↔student edge is forbidden and enforced at **two** points (defense in
depth): the edge-eligibility computation at `Seal()`, and the M6 append contract,
which rejects any signal whose signaller and subject are both students of the same
occurrence.

**4. Occurrence ≠ trust-movement (DEC-044).** Sealing records a binary occurrence
fact (`OccurrenceSealed`); a trust signal (`TrustSignalIssued`) is a separate,
optional, per-participant, per-edge act. Presence-key ≠ quality verdict.

**5. Per-role distinction is a read-side projection over one ledger (DEC-041).** The
M6 `TrustLedgerEntry` gains a forward-only additive role/edge-kind attribute, decided
in the neutral phase before any real entry; the single ledger is **not** split.
Trust-as-teacher ≠ trust-as-student is `GetTrustByRoleQuery`, self-only.

Cross-context rules (binding):
- Occurrence (tenant) reaches the M6 ledger (platform) **only** via
  `TrustSignalIssued` carrying opaque `TrustSubjectRef` + edge-kind + correlation id —
  **no `TenantId`, no person-joinable key**. The tenant and platform `DbContext`s are
  never ORM-joined.
- The occurrence reads `Relationships` edge-eligibility for routing only; it never
  creates relationship edges. Edge ≠ occurrence ≠ ledger — three independent stores;
  severing/anonymising never rewrites occurrence or ledger history.
- Every `TrustSignalIssued` is participant-initiated; no background job emits a delta.

## Considered Options

- **Extend `Attendance` to own the act (selected)** — co-located with the
  attendance fact it hardens; no near-empty module (mirrors DEC-033).
- Dedicated `Acts` platform context (rejected — the act is a tenant-scoped physical
  event tied to Host income accounting; splits one fact across two stores). Revisit
  only if trust-clarity demands an explicit context (blueprint Open question §12.1).
- Presence proof as device check-in codes (rejected — fails the dead-phone test;
  conflates a device with a person).
- Shamir secret-sharing for crypto proof (rejected — anonymous, forwardable shares;
  trust moves between named people).
- A second per-role ledger (rejected — violates one-person-one-ledger; per-role is a
  lens, not a store).

## Consequences

Positive:
- Trust signals valid by construction: occurrence-gated, nature-matched, anti-gaming
  enforced structurally and at the seam.
- Anti-capture preserved: the act is tenant-scoped, but the portable trust it can
  generate lives on the platform ledger and follows the person across studios.
- Additive only — extends `Attendance` and the M6 entry (neutral phase); no migration
  rebuild; the slot/booking model and `AttendanceMarked` consumers are untouched.

Trade-offs:
- `IPresenceProof` adds an indirection to attendance marking; justified by K3
  swappability (crypto later without re-modelling).
- The DEC-041 entry attribute is a forward-only commitment that must be coordinated
  with the aura discipline-tag (DEC-037) to avoid two breaking immutable-entry
  migrations (blueprint Open question §12.4).
- New `Attendance` aggregates must be registered in `MigrationSmokeTests` (known
  fresh-migrate gap).
- Several integration points (M6 caller readiness, `AttendanceRecord` disposition,
  seal authority) remain open questions to resolve before the first implementing PR.
