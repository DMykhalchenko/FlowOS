# Decision Log

Trace ID: TRC-DOMAIN-DECISIONS-001


## Purpose

Track high-impact domain and architecture decisions that are open, pending, or finalized.

Use this log to prevent implicit decisions and silent drift.

Session rulings made in chat/Q&A that are **not yet** formalized into a numbered `DEC-NNN` entry are
held in [`session-rulings-pending.md`](session-rulings-pending.md) — a light, findable index that
points at where each ruling is already captured. They graduate into this log (with an id, owner, and
code-anchor) and are removed from that file as they are formalized.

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
- Redirect note (2026-09-02, #4861): this entry is about entitlement/refund coupling only. It has no
  relation to tenancy. If you followed a citation here for "a platform actor has no tenant" or
  "`PractitionerProfile` is platform-scoped", that citation was wrong — the decision it meant is
  **DEC-011**, and every such citation found in the repo was corrected in the same change.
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
- Status: Decided — variant B shipped (#6507). Never reconciled with the code between the 2026-06-18
  deadline and #6507: the resolution chain in `RequestNotificationHandler.ResolveDeferralAsync` had
  shipped variant A (no floor beneath the tenant default — a person and tenant both unconfigured
  meant no window at all), which is how a Normal-priority reminder could fire at 2am (prod incident,
  2026-09-28). `PlatformQuietHoursDefault` (Notifications.Domain/Taxonomy, 22:00-07:00 UTC) is now the
  floor consulted only when neither the person's own `PlatformQuietHours` row nor the sending
  tenant's `TenantNotificationDefaults.DefaultQuietHoursWindow` resolves to a window. This is NOT
  symmetric between the two levels: a person's row is a real choice even when turned off (a distinct
  stored row, never overridden), but `TenantNotificationDefaults` has only one "off" flag and cannot
  distinguish "a studio explicitly disabled its default" from "a studio never configured one" — both
  read as `DefaultQuietHoursWindow == null` and both fall through to the platform floor. A studio
  wanting recipients reachable at any hour has no way to express that today; that is a known gap in
  `TenantNotificationDefaults`' shape, not something #6507 was scoped to close (see the comment above
  `ResolveDeferralAsync`'s tenant-defaults fallback and
  `RequestNotification_TenantDefaultQuietHoursOff_InsidePlatformDefaultWindow_StillDefersToPlatformFloor`).
- Priority: P1
- Owner: Notifications owner + Product
- Decision Deadline: 2026-06-18
- Context: user experience and compliance expectations
- Options:
  - A: no global quiet-hours, tenant configurable
  - B: default quiet-hours with tenant override
- Current Direction: B (shipped)
- Impacted Docs: `architecture/notification-architecture.md`, `domain/policies.md`
- Risks if Delayed: inconsistent user messaging behavior
- Next Action: per-channel exceptions remain open — no channel currently bypasses the floor beyond
  Critical-priority's existing unconditional bypass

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

## DEC-011
- Title: TeacherProfile tenancy scope
- Status: **Decided (variant A, shipped)** — corrected 2026-09-02 on #4861. `TeacherProfile` was renamed
  `PractitionerProfile` (module `Practitioner`), and the code already implements variant A in full:
  `PractitionerProfile : IPlatformOwned` (no `TenantId`), not the hybrid of variant C this entry left
  as current direction. DEC-031 separately retired the `InstructorAssignment` aggregate that variant C
  depended on, splitting its two responsibilities into authorization (`StudioCollaboration` scheduling
  grant) and roster attribution (`StudioInstructor` + `slot.InstructorId`) —
  `practitioner-client-relationship-blueprint.md` §13.6 already records that DEC-011 "is resolved by
  this direction, not reversed." **This entry, not DEC-003, is the decision that a platform actor has
  no tenant** — roughly two dozen later citations across code and docs pointed at DEC-003 (Membership
  freeze/refund coupling — unrelated) for this reasoning by repetition; see `docs/architecture/
  documentation-governance.md` for how that was found, and DEC-003 below for the redirect note. Fixed
  at every wrong citation in the same change (AGENTS.md, `PersonalDataSubjectKind`,
  `TenantOwnershipCoverageTests`, `SlotOwner`, `ConnectionOwner`, `PaymentClientId`/`PaymentClientKind`,
  `RentPayer`, `DataExportPackage`, ADR-0019, and the later DEC-094/095/096/097/101 entries in this log
  that repeated the same wrong number).
- Priority: P0
- Owner: Architecture lead + Domain lead
- Decision Deadline: 2026-07-04
- Context: The vision (TRC-VISION-001) positions TeacherProfile as a portable cross-studio identity. This conflicts with the universal `ITenantOwned` rule that all aggregates must carry a TenantId. If TeacherProfile is platform-scoped (no TenantId), it requires a new persistence boundary, new auth/authorization rules (no tenant context when querying), and a new pattern in `tenant-patterns.md`. If it stays tenant-scoped, portability must be achieved via a replication/migration mechanism when a teacher moves.
- Options:
  - A: platform-scoped aggregate — no TenantId, separate DbContext, platform-level auth scope. Full portability by design. Breaks ITenantOwned universal rule. **(Selected — shipped.)**
  - B: tenant-scoped with portability export — TeacherProfile is created per-tenant, export/import when moving. Simpler persistence, complex migration UX.
  - C: hybrid — TeacherProfile at platform scope, InstructorAssignment (linking entity) at tenant scope. TeacherProfile readable platform-wide; operational data stays tenant-scoped. (Superseded by DEC-031, which retired `InstructorAssignment`.)
- Current Direction: A (platform-scoped, no hybrid split) — matches shipped `PractitionerProfile : IPlatformOwned`.
- Impacted Docs: `domain/aggregates.md`, `domain/bounded-contexts.md`, `patterns/tenant-patterns.md`, `architecture/tenant-strategy.md`, `architecture/authorization-model.md`, `AGENTS.md`
- Risks if Delayed: none remaining — code already ships variant A; this entry was the record lagging the implementation.
- Next Action: none — decided and shipped. (Historical: ADR draft for hybrid model was superseded by DEC-031's split instead.)

## DEC-012
- Title: Client portability model
- Status: **Superseded 2026-08-27 by DEC-097 (corrected on #4861, 2026-09-02 — the supersession was
  never recorded here).** None of options A/B/C below shipped. DEC-097 chose a different model
  entirely: an append-only, platform-scoped `TeacherClientAct` (`Relationships.Domain`,
  `IPlatformOwned`, no `TenantId`) per (teacher, client, occurrence) — the relationship is a **derived
  read** over the chain of joint acts, never a stored `ClientLink`/edge. `CRM.Client` stays exactly
  what option A/C left it (tenant-scoped, `ITenantOwned`); portability is carried by
  `TeacherClientAct`/`TeacherClientProfile` instead, populated by
  `OccurrenceSealedTeacherClientActHandler` off `OccurrenceSealed` (migration `20260827074958`).
  Issue #4546 — the implementation vehicle — closed as completed. Anyone reading this entry as still
  open would build option C's `ClientLink` set as a second, parallel model over the one already
  shipped.
- Superseded by: DEC-097
- Original status: Open
- Priority: P1
- Owner: Product + CRM lead
- Decision Deadline: 2026-07-11
- Context: The vision says "clients follow great teachers across venues". Currently `ClientProfile` is tenant-scoped in CRM. When a teacher moves to a new studio, their client relationship needs to follow. Options differ in privacy implications, data ownership, and implementation cost.
- Options:
  - A: client is purely tenant-scoped, teacher carries a portable contact list — clients must re-register at each studio. Teacher gets export of contact info they captured.
  - B: client has a platform-level account, books directly with teacher regardless of studio — client is platform-scoped like TeacherProfile.
  - C: client stays tenant-scoped, but teacher's `StudioCollaboration` carries a `ClientLink` set — a lightweight cross-reference that allows teacher-initiated re-invitation to new studio.
- Current Direction: **Superseded — see DEC-097.** (Historical: C for MVP was the direction at the time this entry was written.)
- Impacted Docs: `domain/aggregates.md` (Client), `domain/bounded-contexts.md` (CRM), `product/vision.md`
- Risks if Delayed: none remaining — DEC-097 shipped.
- Next Action: none — see DEC-097 for the live model.

---

## DEC-017
- Title: Довіра formation model — acts only, no decay, append-only ledger
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: —
- Context: Needed a formation model for the platform-level trust currency that is
  tamper-resistant, incentive-compatible, and blockchain-migration-ready.
- Options:
  - A: Time-based decay (score decreases passively during inactivity)
  - B: Acts only — trust changes exclusively as a consequence of a public act
- Current Direction: B
- Decision: Довіра changes only when a verifiable, observable, attributable public
  act event occurs. There is no background decay, no cron-based adjustment, no
  admin correction. The balance is always derived from an append-only immutable
  ledger of act entries, never stored as a mutable field.
- Rationale: Decay punishes inactivity rather than bad behaviour. An acts-only model
  keeps the signal honest and the ledger blockchain-migration-compatible without
  architectural rework.
- Impacted Docs: `product/trust-economy.md`, `domain/aggregates.md` (TrustLedger),
  future Practitioner context blueprint
- Risks if Delayed: implementing a mutable balance field now would require a
  breaking migration to derive-from-ledger later.
- Next Action: define act taxonomy with delta weights in Practitioner context blueprint

## DEC-018
- Title: Намір — minimum public act required for discovery visibility
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead + Product
- Decision Deadline: —
- Context: Needed a clear zero-to-one moment that separates registered-but-dormant
  actors from actors genuinely present on the platform, without creating a hard
  trust gate that blocks newcomers.
- Options:
  - A: No gate — all registered actors are visible
  - B: Намір gate — a minimum first act is required for discovery visibility
  - C: Earned trust gate — visible only after N non-bootstrap trust events
- Current Direction: B
- Decision: An actor must declare Намір — a specific minimum first act — before
  appearing in platform discovery. Намір grants a small initial trust delta.
  After Намір the actor is visible but ranked at the floor until further acts
  accumulate. Намір is actor-type specific:
  - Practitioner: completed public profile with at least one availability window or published page.
  - Studio: published studio profile with at least one active schedule.
  - Student: completed registration and made a first booking attempt.
- Rationale: Option A floods discovery with empty profiles. Option C is too harsh
  for cold start. Намір threads the needle: it requires genuine engagement while
  remaining achievable in a single session.
- Impacted Docs: `product/trust-economy.md`, future public discovery feature spec
- Risks if Delayed: cold-start UX undefined; discovery could surface ghost profiles.
- Next Action: define Намір act events per actor type in Practitioner context blueprint

## DEC-019
- Title: Довіра non-convertibility and non-correctability — constitutional invariant
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: —
- Context: A reputation currency is only valuable if it cannot be gamed by financial
  means or administrative override.
- Options:
  - A: Allow tenant admins to grant trust credits manually
  - B: Allow purchase of trust boosts as a premium feature
  - C: Hard invariant — no conversion, no purchase, no admin correction, ever
- Current Direction: C
- Decision: Buying, selling, gifting, administratively correcting, or converting
  Довіра into or from any currency (internal or external) is forbidden at the
  platform level. Paying for a commercial plan does not grant Довіра. This rule
  cannot be overridden by any tenant configuration, commercial agreement, or
  future product decision without a platform-level architectural decision record.
  The only source of Довіра is a public act event (DEC-017).
- Rationale: Once trust can be bought the signal is worthless. This invariant is
  the core of why the trust economy has value for practitioners and studios.
- Impacted Docs: `product/trust-economy.md`, `product/licensing-and-monetization.md`,
  future TrustLedger aggregate invariants
- Risks if Delayed: commercial pressure could lead to ad-hoc "trust top-up" features
  that permanently devalue the currency.
- Next Action: encode as an aggregate invariant in TrustLedger; reference from
  OSS/commercial boundary ADR

## DEC-020
- Title: Порука — tenant-level endorsement, not platform-level trust transfer
- Status: Decided — Partially Implemented (reconciled #4369, 2026-08-24). The
  structural decision below (Option B) shipped: `StudioCollaboration.GrantPoruka()`
  (`src/Modules/Practitioner/.../Collaborations/StudioCollaboration.cs`) raises a
  `PorukaGranted` domain event, and `TrustActType.PorukaGranted` is priced neutral
  `+1` in `config/trust/weights.neutral-v1.json` — DEC-027-compliant, not the
  altruism-multiplier framing this DEC originally used (multipliers are pre-community
  neutral per DEC-027; see trust-ledger-blueprint.md §8). Two follow-through pieces
  of this decision are NOT wired: (1) the accountability leg — the `PorukaGranted`
  event has no outbox consumer, so it never actually reaches
  `TrustLedger.AppendActEntry`; the endorsing studio's Довіра never moves — filed as
  #4370; (2) the tenant-local visibility-boost leg has no discovery/ranking mechanism
  to attach to (none exists yet anywhere on the platform) — correctly still deferred,
  matches `trust-economy.md` §"Tenant-Level Порука" and gap-map GAP-4's "deferred
  post-MVP" framing, no follow-up task filed for it. `constitutional-mechanism-gap-map.md`
  GAP-4 ("Mechanism: NONE — removed from active design") and `trust-economy.md`'s
  "not a currently active feature" line are stale against the shipped `GrantPoruka`
  code and were corrected in the same change that added this note.
- Priority: P1
- Owner: Platform Domain Lead + Tenant Domain Lead
- Decision Deadline: —
- Context: Studios need a mechanism to vouch for new practitioners in their context.
  Practitioners need a mechanism to express confidence in studios. This must not
  create a backdoor for trust transfer that violates DEC-019.
- Options:
  - A: Platform-level trust delegation (A's trust temporarily boosts B's platform score)
  - B: Tenant-level endorsement signal (visible within tenant context only, not a
    platform Довіра transfer)
- Current Direction: B
- Decision: Порука is a tenant-scoped endorsement. A studio can grant a Порука
  credit to a practitioner it collaborates with; this boosts the practitioner's
  local visibility within that studio's context, not their platform Довіра balance.
  A practitioner can signal trust in a studio through acts (active promotion, accepting
  collaboration terms publicly). If a Порука-endorsed practitioner behaves badly,
  that act is attributable to both the practitioner and the endorsing studio,
  affecting the studio's own platform Довіра via the act event model.
- Rationale: Platform-level delegation creates sybil attack vectors and violates
  DEC-019. Tenant-level Порука gives studios meaningful tools while keeping
  platform trust clean. Accountability through shared act attribution incentivises
  careful endorsement.
- Impacted Docs: `product/trust-economy.md`, future StudioCollaboration feature spec,
  `domains/gamification.md` (Порука credit lives in tenant gamification layer)
- Risks if Delayed: studios lack tools to help new practitioners; cold-start
  problem persists within individual studio contexts.
- Next Action: define Порука credit magnitude, expiry, and attribution model in
  StudioCollaboration blueprint
- UI Copy Amendment (#6312, 2026-09-27): the user-facing term is renamed. Badge/state:
  «Студія ручається» (EN "Vouched for by the studio"); action/confirm: «Поручитися» /
  «Поручитися за {0}?» (EN "Vouch for" / "Vouch for {0}?") — owner decision, same shape
  as #6263's «Шлях» → «План навчання» rename. This is copy only: the domain identifier
  (`GrantPoruka`, `PorukaGranted`, `TrustActType.PorukaGranted`, the append-only trust
  ledger) is unchanged, and this DEC's own prose above still names the mechanism Порука.
  «Кругова порука» (mutual cover-up) and the loan-guarantor register («поручитель»,
  «договір поруки») were the reasons the old UI word was replaced.

## DEC-021
- Title: Довіра privacy model — aggregated public signals, no individual act exposure
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead + Privacy/Compliance Lead
- Decision Deadline: —
- Context: Trust signals are only valuable if they are meaningful. But exposing
  individual actor acts creates abuse vectors, GDPR exposure, and chilling effects
  on platform participation.
- Options:
  - A: Fully public ledger — all acts visible to all actors
  - B: Numeric score visible between actors
  - C: Aggregated public signals only; full ledger visible only to the actor themselves
- Current Direction: C
- Decision: Each actor's full act ledger and numeric Довіра balance are visible
  only to themselves. Public signals are aggregated and carry no individual act
  attribution (e.g., a practitioner's session completion rate is derived from their
  own acts — it does not expose which student attended or cancelled). An optional
  tier label (new / established / trusted) may be displayed publicly on a per-actor
  opt-in basis. No actor can access the individual acts or numeric balance of another
  actor through any platform surface.
- Rationale: Full public ledgers create surveillance dynamics and discriminatory
  patterns (e.g., studios filtering students by score). Privacy-first keeps the
  platform safe for newcomers and compliant with GDPR without sacrificing the
  incentive value of Довіра.
- Impacted Docs: `product/trust-economy.md`, future discovery and public page specs,
  `architecture/privacy-and-compliance.md`
- Risks if Delayed: building public-facing score displays before this decision is
  recorded risks shipping a design that is hard to retract.
- Next Action: propagate into public discovery feature spec and Practitioner public
  page spec

## DEC-022
- Title: GDPR erasure in the immutable trust ledger — anonymisation strategy
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead + Privacy/Compliance Lead
- Decision Deadline: —
- Context: The immutable append-only ledger (DEC-017) conflicts with GDPR Article 17
  right to erasure if ledger entries contain personal identifiers.
- Options:
  - A: Delete ledger entries on erasure request (breaks immutability)
  - B: Anonymise actor identity reference in entries; retain act type, timestamp,
    delta (immutability preserved, personal data removed)
  - C: Store no personal identifiers in the ledger from day one; use opaque
    correlation IDs only
- Current Direction: B and C combined — C as the build-time constraint,
  B as the erasure procedure for any residual references.
- Decision: Ledger entries must never contain directly personal fields (name, email,
  etc.) — only opaque actor identifiers (UUIDs). On an erasure request, the actor
  UUID in ledger entries is replaced with a platform-level anonymous sentinel value.
  The act record itself (type, timestamp, delta, correlation ID) is retained.
  Aggregated signals derived from anonymised entries remain valid and are not
  recalculated. Legal basis: anonymised data is outside GDPR scope (Recital 26).
  Acts co-attributed to multiple actors are anonymised only for the requesting party;
  the other party's record is unaffected.
- Rationale: Hard deletion breaks the ledger and violates DEC-017. Storing only
  opaque IDs from day one means anonymisation is a cheap UUID swap, not a
  destructive migration. This approach is defensible under GDPR Recital 26 and
  compatible with future blockchain migration.
- Impacted Docs: `product/trust-economy.md`, `architecture/privacy-and-compliance.md`,
  `architecture/data-retention.md`, future TrustLedger aggregate spec
- Risks if Delayed: if personal data leaks into ledger entries during implementation
  there is no clean erasure path without ledger integrity damage.
- Next Action: encode opaque-ID constraint as a mandatory invariant in TrustLedger
  aggregate spec; reference from GDPR compliance checklist

---

## DEC-023
- Title: Shared act requirement — reputation signals require direct participation
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: —
- Context: There is a risk that reputation signals could be gamed through indirect
  acts — for example, a studio rating a practitioner they never actually worked with,
  or a student reviewing a session they did not attend. Without an explicit invariant,
  the trust economy becomes a hearsay system vulnerable to coordinated manipulation.
- Decision: A Довіра signal (positive or negative delta) is valid only if the actor
  emitting the signal was a **direct participant** in the act that produces it.
  "Direct participant" means the actor is an attributed party in the act event record.
  An actor cannot cause a trust change for another actor through an act to which they
  had no direct connection. There are no third-party reputation signals. There is no
  hearsay.
  A further corollary: **the system itself is not an actor**. A trust-affecting act
  requires subjectivity — it must be attributable to a human actor (Practitioner,
  Studio, or Student). The platform infrastructure records and derives; it does not
  judge. No background job, scoring algorithm, or automated pipeline may emit a
  trust delta as its own act. Automated processes may record the facts of an act
  (e.g. a session completion), but the trust delta flows from the participation of
  the human actors in that act, not from the system's evaluation of it.
  This invariant is constitutional — it cannot be overridden by tenant config,
  admin action, or business rule.
- Rationale: Trust is only meaningful if it reflects real shared experience. Allowing
  indirect signals creates a social manipulation attack surface and undermines the
  «public act» foundation of the trust economy (see DEC-017).
- Impacted Docs: `product/trust-economy.md` (constitutional invariant #2),
  `architecture/domain/practitioner-first-blueprint.md` (TrustLedger act validation),
  all future act event specs
- Risks if Delayed: if implemented without this constraint, early trust data will be
  poisoned with hearsay signals and cannot be retroactively cleaned from an immutable
  ledger.
- Next Action: encode as an explicit invariant in TrustLedger aggregate spec; add
  validation in act event handler that checks actor participation before applying delta

---

## DEC-024
- Title: Altruism multiplier — additive vs multiplicative trust factors
- Status: Open
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: Before trust delta implementation
- Context: Not all acts should carry equal trust weight. An act performed without
  financial incentive signals a stronger genuine commitment than the same act
  performed for compensation. The platform should reward authentic contribution —
  charity, community work, mentoring — more generously than pure commercial activity.
  A mechanism is needed to differentiate act contexts without relying on actor
  self-declaration (which would be gameable).
- Proposed model: Two-layer trust weight:
  1. **Additive factor** — base delta determined by act type (applies to all acts).
  2. **Multiplicative factor (M)** — a system-derived multiplier based on verifiable
     act attributes:
     - Fee present → M = 1.0 (no amplification)
     - No fee / community / charitable marker → M > 1.0
     - Actor incurred personal cost (e.g. emergency substitution without pay) → M >> 1.0
  The multiplier is derived from objective act record attributes, never from actor
  claims. A practitioner cannot self-declare altruism; the system reads the facts.
- Open questions:
  - Exact M values and thresholds for each act context category
  - How to prevent gaming via fake "community" session markers
  - Whether Studios and Students have a parallel multiplier model or only Practitioners
  - Whether Порука endorsements are eligible for multiplicative amplification
- Impacted Docs: `product/trust-economy.md §Act Weight Model`, act taxonomy spec
  (Epic #452), TrustLedger aggregate spec
- Risks if Delayed: if base delta implementation ships without the multiplicative
  layer, early adopters who build altruistic reputations will be underrewarded
  and the signal value of commercial vs community contribution will be indistinguishable.
- Next Action: resolve open questions in practitioner-first blueprint session (#452)
  before trust delta implementation begins

---

## DEC-025
- Title: Participant-evaluated act context — deception as a negative multiplier
- Status: Superseded by DEC-027 (reconciled #4369, 2026-08-24). This DEC's "negative
  multiplier" mechanism is exactly the deception leg of the multiplier model DEC-027
  formalised and forced neutral pre-community (`M = 1.0`, `INV-TRUST-008` /
  `trust.multiplier_not_neutral` — see trust-ledger-blueprint.md §8, §6). It was not
  silently dropped: it is carried forward as "Multiplier activation (altruism/deception
  weights)" in `trust-hardening-milestones.md`'s Deferred backlog, unblocked on "a
  community exists to govern them" — the same trigger as altruism amplification. No
  separate implementation task is filed; the taxonomy/threshold design DEC-025's
  Next Action asked for ("deception signal taxonomy... in the TrustLedger aggregate
  spec") is owed together with the rest of multiplier activation, not before it,
  since a deception act type with no working multiplier mechanism has nothing to
  attach its magnitude to. The participant-evaluation half of this DEC (only direct
  participants may evaluate a declared act's context; a non-participant signaller
  carries the multiplier themselves) remains the intended model and needs no
  revision — it is inert only because the multiplier it modifies is inert.
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: —
- Context: The altruism multiplier (DEC-024) raised the question of who verifies
  whether a declared act context (e.g. "free community session") reflects reality.
  Self-declaration is gameable. System-evaluation violates the "system has no
  subjectivity" invariant (DEC-023). The only remaining evaluator is participants.
- Decision: Evaluation of whether a declared intention matched the actual act is the
  exclusive prerogative of the direct participants in that act. This is an extension
  of the shared-act invariant: just as only participants can cause trust change, only
  participants can evaluate the context of an act they were part of.
  Intentional deception — a declared act context that participants consistently
  signal as misrepresented — is a distinct, explicitly-weighted act category carrying
  a **negative multiplier** on the base delta. Deception is treated as worse than
  simply not acting, because it deliberately abuses the trust of participants and
  the integrity of the platform signal.
  Participant evaluation signals are themselves acts subject to the same invariants:
  a participant who signals deception without having been directly involved in the
  act carries the deception multiplier themselves.
- Rationale: This closes the altruism verification loop without involving the system
  as a judge. It also creates a deterrent that scales with intent: honest mistakes
  receive base negative deltas; deliberate misrepresentation receives a multiplied
  negative delta. The system remains a recorder; participants remain the evaluators.
- Impacted Docs: `product/trust-economy.md §Act Weight Model`,
  act taxonomy spec (Epic #452)
- Risks if Delayed: without this, the altruism multiplier creates a direct incentive
  to misrepresent act context, which poisons the signal from day one.
- Next Action: define deception signal taxonomy (what signals count, threshold for
  "consistent pattern") in the TrustLedger aggregate spec

---

## DEC-026
- Title: Trust milestones (Щаблі) — portable waypoints and GDPR portability resolution
- Status: Proposed
- Priority: P1
- Owner: Platform Domain Lead + Privacy/Compliance Lead
- Decision Deadline: Before trust delta implementation
- Context: Two open problems converged:
  (a) The GDPR portability gap — an actor leaving the platform has no way to take
      their trust history with them under the anonymise-on-erasure approach.
  (b) The need for a qualitative trust signal that outlasts individual act scores —
      something that marks stages, not just accumulates points.
  The karate belt analogy: stages from intention to mastery are earned, irreversible,
  and meaningful independent of the underlying score.
- Proposed Decision: Introduce **Щаблі** (trust milestones) — durable waypoints
  issued when an actor crosses a significant Довіра threshold. Stages (proposed):
  Намір → Учень → Практик → Майстер → Наставник.
  Milestones are:
  - Issued as portable credentials (design target: W3C Verifiable Credentials)
  - Owned by the actor, not by the platform
  - Not revocable once earned (historical fact)
  - Not public by default (actor controls display)
  GDPR resolution: on erasure, the ledger is anonymised; earned milestone credentials
  remain in actor possession as portable proof. The platform retains only the
  anonymised issuance fact (date, milestone level, no personal identifier).
  This satisfies both Art. 17 (erasure of personal data) and Art. 20 (data portability)
  without breaking ledger integrity.
- Open questions:
  - Exact Довіра threshold values per milestone stage
  - Credential format and issuance infrastructure (pre-MVP: structured JSON export;
    post-MVP: W3C VC)
  - Whether Studios and Students have the same milestone stages or distinct tracks
  - Nastavnik (Contributor) stage: how to verify "investment in others' growth"
- Impacted Docs: `product/trust-economy.md §Щаблі`,
  `architecture/privacy-and-compliance.md`, TrustLedger aggregate spec
- Risks if Delayed: if milestone issuance is built on a non-portable format, actors
  cannot exercise GDPR Art. 20 rights and migration to VC later requires a breaking
  change to the credential model.
- Next Action: resolve threshold values and credential format in practitioner-first
  blueprint session (#452); defer VC implementation to post-MVP ADR
- **Annotation (T6-2, 2026-06-15):** RES-007 (trust-mechanism-spec.md) removed
  Щаблі as a trust-ladder concept (trust ≠ mastery). The named stages
  (Намір→Учень→Практик→Майстер→Наставник) are removed from the trust mechanism.
  The discipline taxonomy and qualities-colour-view (formerly part of mastery-map.md)
  are retained in `docs/product/discipline-taxonomy.md` (TRC-MASTERY-MAP-001) as a
  separate practice-domain concern (allowed by spec). The GDPR portability concern
  in this DEC remains open and needs a new portable-credential mechanism not tied
  to Щаблі stages; tracking via trust-mechanism-spec.md OPEN items.

---

## DEC-027
- Title: Act weight governance mechanism — neutral weights until community, multipliers with community
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead → Community (post-MVP)
- Decision Deadline: —
- Context: DEC-024 established the additive × multiplier weight model. The open
  question was: who governs the multiplier M values and milestone thresholds?
  The system holds a chicken-and-egg: weights must be community-governed (constitutional),
  but no community exists at pre-MVP. Making DEC-027 "Decided" cannot mean "here are
  the weight values" — that would be the founder unilaterally setting what must be
  community-governed. "Decided" means the **mechanism of weight governance is decided**;
  values remain configuration the community fills later.
- Decision (variant Б — selected): **Neutral 1.0 weights until community exists;
  multipliers activate with community, forward-only.**
  - Until a community exists, all M values are neutral (1.0). Every act of kept
    constancy weighs equally. Multipliers (altruism ×M>1, costly altruism ×M≫1,
    deception ×negative) are switched off — they wait for a community to govern them.
  - Neutral weight is not a contested founder decision; it is the absence of a value
    judgment, leaving amplification to the body constitutionally entitled to decide it.
  - When a community exists, multipliers activate under community governance and apply
    **forward only** — the immutable ledger is never re-priced retroactively. Pre-community
    acts keep their neutral weighting permanently.
  Rejected alternatives:
  - (А) Founder bootstrap weights, marked temporary: rejected — founder unilaterally
    sets contested multipliers even if "temporary," violating "community-governed."
  - (В) Block trust-deltas entirely until community: rejected — self-blocking; trust is
    needed to grow the community that would govern trust. Worst chicken-and-egg.
- Constitutional alignment: neutral M = 1.0 is the absence of judgment, not a founder
  preference. This maps to trust ≠ mastery (RES-007): neutral weights = trust as pure
  constancy (kept word / broke word). Multipliers (altruism, deception) are
  interpretation of act meaning — a value judgment — which waits for the community.
  Constancy is recordable now; interpretation waits.
- Weight parameters are community-governed once community exists:
  - Versioned, publicly auditable configuration
  - Platform implements weights; community decides them
  - Platform retains veto only over proposals that violate constitutional invariants
    (Довіра non-purchasable, non-negative floor, system non-actor rule)
- What this unblocks: trust-delta engine can be implemented now with neutral weights
  (Δ = base_delta × 1.0). The mechanism runs; the ledger accumulates real constancy.
- Impacted Docs: `product/trust-mechanism-spec.md §Weights`,
  `product/constitutional-mechanism-gap-map.md (GAP-2)`, DEC-024
- Next Action: implement TrustLedger with neutral weight config (M = 1.0); keep M
  configuration externally versioned and CODEOWNERS-governed so community can take it
  over without a code change

## DEC-028
- Title: Content Hub public routing / slug scope
- Status: Decided
- Priority: P2
- Owner: Website / Public Experience
- Decision Deadline: 2026-06-10
- Context: Content Hub pages (practitioner/studio-authored content for their students) need a
  public URL namespace. Each studio or practitioner has their own host (subdomain or custom
  domain); the public read path must resolve tenant by host upstream — never accept a raw
  TenantId from a public client. The slug must be unique within the tenant's namespace.
- Options:
  - A: `/pages/{slug}` — reserved namespace, tenant resolved by host
  - B: `/{slug}` at root — simpler but collides with `/admin`, `/me`, `/p/{slug}`, `/book`, `/classes`
  - C: `/c/{slug}` — short prefix, no collisions
- Current Direction: A — `/pages/{slug}`. Tenant resolved from host/subdomain upstream (existing
  platform pattern). No raw TenantId accepted from the public client. Slug unique per tenant.
  Unpublished or unknown slugs return 404. SEO metadata emitted in page head.
  Rationale: practitioners and studios share content pages with their students; content is
  tenant-scoped and host-resolved, consistent with how all other tenant-public surfaces work.
- Impacted Docs: `docs/architecture/domain/content-hub-blueprint.md` (Decision #4),
  `docs/domain/decision-log.md`, task #703
- Risks if Delayed: #703 (Content Hub public page render) stays blocked; student-facing content
  pages cannot be wired to the Website render layer.
- Next Action: remove `status:blocked` + `needs-decision` from #703; implement Website render
  integration for `/pages/{slug}` per `GetPublishedPageBySlugQuery`.

## DEC-029
- Title: Opaque subject identifier scheme for the Довіра ledger (DEC-022 realisation)
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M6 go-live (Gate G0)
- Context: DEC-022 requires Довіра ledger entries to carry **opaque** subject/actor
  identifiers, not person-joinable keys. The existing `TrustLedgerEntry` (Practitioner
  module) stores raw `PlatformActorId` GUIDs as comma-joined participants. The M6
  trust-ledger blueprint (TRC-TRUST-LEDGER-001, Open Q1) introduces a first-class typed
  `TrustSubjectRef`. The chosen scheme is **irreversible once real entries exist** — the
  ledger is immutable (invariant 6), so historical entries can never be re-derived to a
  different scheme. The decision must be fixed before any real append; G0 gates go-live.
- Options:
  - A: **Identity** — `TrustSubjectRef.Opaque = PlatformActorId.Value`, wrapped in a
    first-class type. `PlatformActorId` is already a PII-free UUID; anonymisation becomes
    a single typed sentinel swap at the type boundary. Simplest; no key/salt management.
  - B: **Derived pseudonym** — `TrustSubjectRef.Opaque = HMAC(PlatformActorId, salt)`,
    per-context. Stronger anonymisation; aligns with the deferred identity-preserving
    signature-aggregation crypto direction (K3). Adds key/salt management now.
- Decision (variant A — selected): **identity wrapped in `TrustSubjectRef`.** Rationale:
  `PlatformActorId` is already opaque/PII-free within the platform; the crypto/portability
  layer (K3) is explicitly deferred (gap-map), and building it now would violate the
  "no work beyond the task" rule. The typed wrapper localises the scheme to one swap
  point, so a **forward-only** move to derived ids for *future* entries stays open if a
  portability need ever materialises (consistent with DEC-027 forward-only philosophy).
  Historical entries are never re-derived (immutable).
- Constitutional alignment: DEC-022 (opaque IDs); Article II (no data-as-asset) — typed
  opacity prevents ledger entries from becoming a person-joinable dataset, for studio or
  platform alike.
- Impacted Docs: `docs/architecture/domain/trust-ledger-blueprint.md` (§3, Open Q1),
  `docs/product/trust-mechanism-spec.md` (K3 crypto direction), DEC-022
- Risks if Delayed: M6 implementation (entry shape, persistence) is blocked; choosing
  after entries exist is impossible without rewriting immutable history.
- Next Action: implement `TrustSubjectRef` value object as the identity
  wrapper; ledger entry stores `TrustSubjectRef[]`; define the anonymisation swap point
  (the erasure procedure itself is deferred — blueprint Q6).

## DEC-030
- Title: Trust weight configuration location and governance
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead → Community (post-MVP)
- Decision Deadline: before M6 go-live (Gate G0)
- Context: DEC-027 requires the trust weight configuration (base deltas, multiplier M) to
  be **externally versioned and CODEOWNERS-governed so the community can take it over
  without a code change**. The existing code bakes weights into a domain-layer
  `TrustActWeights.Placeholder()` static — non-neutral (10/50/200/500) and keyed by the
  removed Щаблі milestones (RES-007). M6 must externalise the config and retire the
  domain-layer static. Blueprint Open Q2.
- Options:
  - A: **Versioned data file** (JSON), e.g. `config/trust/weights.neutral-v1.json`,
    CODEOWNERS-scoped; loaded read-only at startup.
  - B: **Typed C# config** under `src/Modules/Practitioner/.../Configuration/`.
- Decision (variant A — selected): **versioned JSON data file under CODEOWNERS.** Rationale: DEC-027
  mandates community takeover "without a code change"; a data file is governable/editable
  without recompiling, whereas a typed `.cs` is a code change. The `weightVersion` field
  pins per-entry pricing (forward-only — each entry records the config that priced it).
  The domain-layer `Placeholder()` is removed: weight configuration is not domain logic.
- Constitutional alignment: DEC-027 (community decides weights, platform implements);
  invariants 2/3 (weights are platform-level and not tenant-overridable — a tenant cannot
  set its own trust weights without breaking cross-studio comparability and no-hearsay).
- Impacted Docs: `docs/architecture/domain/trust-ledger-blueprint.md` (§8, Open Q2),
  `CODEOWNERS`, DEC-027
- Risks if Delayed: the delta engine cannot resolve `base_delta` from governed config;
  the non-neutral `Placeholder()` could leak into a real append.
- Next Action: add `config/trust/weights.neutral-v1.json`
  (`{ weightVersion, baseDelta: {<TrustActType>: decimal}, multiplier: 1.0 }`); add a
  CODEOWNERS entry; the append handler resolves `base_delta(actType)` and forces
  `M = Neutral()`; delete `TrustActWeights.Placeholder()`.

> **Pre-go-live gate (blueprint Q4 — not a DEC):** the drifted `TrustLedger` code is wired
> into the app (`TrustLedgerPage`, `TrustLedgerEndpoints`, `TrustLedgerClient`) and its
> schema is live (migration `AddPractitionerPlatformSchema`). The M6 rewrite (remove Щаблі,
> change entry shape) is a **breaking migration** — before applying it, verify the
> `trust_ledger`/`trust_ledger_entries` tables hold **no real entries** in any live
> environment (staging/prod). If entries exist, the rewrite must be treated as a data
> migration, not a clean replace. G0 gates go-live regardless.

---

## DEC-031
- Title: Slot↔teacher attribution — roster FK on the slot, not a separate assignment aggregate
- Status: Decided
- Refined: **Refined by DEC-255 (D21-S):** the substitution has a request to a teacher, a deadline, the original leader and a series scope.
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 student-feed implementation
- Context: `ScheduleSlot` carries only `TenantId` — no teacher attribution. The
  M7 feed needs "which teacher runs this slot," and a studio may use teachers not
  registered on the platform. `scheduling-booking-blueprint.md` already names an
  `InstructorId` + `RecurrenceGroupId?` column on the slot.
- Options:
  - A: `ScheduleSlot.PractitionerActorId` (platform identity on the tenant slot).
  - B: Separate `InstructorAssignment` aggregate (TenantId + PlatformActorId).
  - C: `ScheduleSlot.InstructorId → StudioInstructor` roster (tenant-local FK);
    `StudioInstructor.LinkedActorId : PlatformActorId?` holds the platform link.
- Decision (variant C — selected): roster FK on the slot. A places platform
  identity inside a tenant aggregate and conflates the Host space-contract with the
  Teacher contribution; B adds an aggregate the simplicity constraint does not
  justify. C keeps the slot a pure Host contract, supports unregistered teachers
  (roster entry with `LinkedActorId = null`), and reaches the platform actor one
  hop away. Substitution = change `slot.InstructorId` + `SlotInstructorChanged`;
  "right to teach here" = authorization, not an aggregate.
- Supersession: retires the `InstructorAssignment` **aggregate** from DEC-011
  option C / `practitioner-first-blueprint.md`. Its collaboration-level
  "scheduling rights" role → authorization (Active `StudioCollaboration` +
  scheduling grant); its slot-level attribution role → `StudioInstructor` roster +
  `slot.InstructorId` (also covers unregistered teachers, which
  `InstructorAssignment` could not). DEC-011 is Open and `PractitionerProfile` is
  already `IPlatformOwned`; this direction resolves, not reverses, it.
- Constitutional alignment: trust-mechanism-spec (Host vs Teacher contributions
  kept distinct); single-studio-first (studio operates without the platform).
- Impacted Docs: `scheduling-booking-blueprint.md` (M7 Refinement),
  `practitioner-client-relationship-blueprint.md` §3/§13.6,
  `practitioner-first-blueprint.md` (InstructorAssignment deprecation pointer).
- Risks if Delayed: feed cannot attribute slots to teachers; external-teacher case
  unmodelled.
- Next Action: add `StudioInstructor` aggregate + `ScheduleSlot.InstructorId?`.

## DEC-032
- Title: Dual identity (teacher & student) and the consent principle
- Status: Decided
- Supplemented: **Supplemented by DEC-281 (D28-B4):** the fact of consent is recorded with the version of the platform's terms and policy, the time and the channel.
- Supplemented: **Supplemented by DEC-258 (D23-L3, K6):** the invitation of an instructor is by SMS with a copyable link as the fallback; the history survives the link.
- Supplemented: **Supplemented by DEC-254 (D21-N5):** the history of an instructor's classes survives the link.
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 student-feed implementation
- Context: A studio must operate without the platform (incl. unregistered teachers
  and walk-in students). Teacher and student each need a tenant-local record and an
  optional platform facet. Binding the two is privacy-sensitive (Article II,
  RES-009 anti-capture).
- Decision: teacher = {`StudioInstructor` (tenant), `PractitionerProfile`
  (platform)}; student = {`CRM.Client` (tenant), `StudentProfile` (platform)};
  linked by a nullable `LinkedActorId : PlatformActorId?`. **Consent principle:** a
  studio freely creates tenant-local records; binding one to a platform identity
  requires the **person's own consent** — teacher via accepting a
  `StudioCollaboration`, student via their own authenticated action (self-booking /
  claim). Never a unilateral studio action. Cardinality: one facet ↔ many
  tenant-local records (one per studio).
- Constitutional alignment: Article II.1/II.4 (no data-as-asset; person not a
  harvestable asset); RES-009 (anti studio-capture, privacy-symmetric).
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §2;
  `scheduling-booking-blueprint.md` (M7 Refinement).
- Risks if Delayed: asymmetric wiring (teacher resolves to platform identity,
  student does not) leaves the trust loop half-built and accumulates unlinked
  records requiring backfill.
- Next Action: add `LinkedActorId` to `StudioInstructor` and `CRM.Client`; resolve
  the consent trigger on authenticated booking (see DEC also in blueprint §8).

## DEC-033
- Title: Student facet + teacher↔student relationship graph live in a new platform context
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 student-feed implementation
- Context: RES-009 specifies a platform-scoped (`IPlatformOwned`, no `TenantId`)
  directed teacher↔student graph with two independent edges. The student has no
  platform identity today (only `CRM.Client`). The edge is symmetric between two
  facets and belongs to neither the Practitioner context nor any tenant.
- Options:
  - A: extend the Practitioner module with the graph + student facet.
  - B: new platform-scoped `Relationships` context owning both.
- Decision (variant B — selected): a new `Relationships` context owns
  `TeacherStudentRelationship` (two independent edges; channel-right; edge ≠
  ledger) and the thin `StudentProfile` facet. A would import student concerns into
  the practitioner-only context; B keeps both ends as `PlatformActorId` references
  and avoids a near-empty second module. `GetTeachersForStudent` /
  `GetStudentsForTeacher` are two projections of the one aggregate (role-spaces-ux:
  spaces are lenses, not separate stores). Edge targets are always registered
  actors.
- Constitutional alignment: RES-009 (stored not derived, platform-scoped,
  per-side severable); human-first HF-1 (facets of one person); Article II
  (channel-right, not contact data).
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §4;
  `docs/domain/bounded-contexts.md` (add `Relationships`).
- Risks if Delayed: no source vertex for the feed; relationship logic leaks into
  ad-hoc surfaces.
- Next Action: scaffold `Relationships` module + `Relationships` DbContext.

## DEC-034
- Title: Recurrence = materialised slots linked by a recurrence group
- Status: Decided
- Priority: P2
- Owner: Platform Domain Lead
- Decision Deadline: before recurring-schedule implementation
- Context: Studios and teachers must create recurring class schedules without
  added complexity. Slots are single `ScheduleSlot` today; the blueprint already
  notes `RecurrenceGroupId?` and "each occurrence is an individual slot."
- Options:
  - A: thin `RecurringSchedule` template that **materialises** concrete slots.
  - B: virtual recurrence (store rule, expand on read).
- Decision (variant A — selected): a thin `RecurringSchedule`
  (Title/Capacity/InstructorId/DayOfWeek+Time+Duration/DateRange|Count)
  materialises concrete `ScheduleSlot` instances linked by `RecurrenceGroupId`.
  Each occurrence is an ordinary slot (bookable/cancellable/attributable); edit one
  = edit that slot; cancel series = cancel future group slots. B complicates
  booking, capacity, and single-occurrence cancellation. No RRULE exception engine.
- Constitutional alignment: n/a (operational scheduling).
- Impacted Docs: `scheduling-booking-blueprint.md` (M7 Refinement).
- Risks if Delayed: no recurring schedules; teachers/studios hand-create each slot.
- Next Action: add `RecurringSchedule` aggregate + materialisation command.

## DEC-035
- Title: Role of trust in the feed/relationship layer; "students a teacher trusts" is relationship metadata
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 student-feed implementation
- Context: Should the feed show teacher trust, and can a teacher retrieve a list of
  students they trust? Reviewed via `critic-lenses` (2026-06-16) against the
  constitution and trust-economy.
- Decision:
  - **Trust is non-operational by design** (telos: conscience, not efficiency;
    TrustRank removed). It is formative (mirror of constancy) and structural
    (portability = anti-lock-in), never a gating/ranking lever.
  - The **feed is relationship-driven, never trust-ranked**; no teacher trust score
    appears in discovery (would re-functionalise trust as a shopping signal).
  - Trust visible in M7 is **self-only** (`GetPractitionerTrustSummary`) and
    **tier-free** (Щаблі removed — RES-007).
  - **"Students the teacher trusts"** cannot derive from the opaque ledger
    (DEC-022/029) and cannot be shown to others (trust-economy invariants 7 and 2;
    Article II.1/II.4). The only constitutional form is a **private, teacher-space
    marking on the teacher→student edge — relationship metadata, not a Довіра
    signal, no public showcase, no trust weight.** A weighted teacher→student
    endorsement is a teacher→student Порука — out of M7, needs its own DEC +
    Article III-B governance.
  - **Doc fix:** `practitioner-first-blueprint.md §8` "`SearchPractitioners` —
    Довіра-based ranking" contradicts the telos; discovery ranks by relevance, not
    Довіра.
- Constitutional alignment: trust-economy invariants 2, 3, 7 + Privacy Model;
  constitution Article II.1/II.4; telos (trust-mechanism-spec); trust ≠ mastery.
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §5–§7;
  `practitioner-first-blueprint.md §8` (ranking correction).
- Risks if Delayed: trust silently re-enters as a ranking/asset signal, violating
  the constitution.
- Next Action: implement self-only tier-free trust summary; correct §8 ranking line.

## DEC-036
- Title: M7 presentation model — spaces as view lenses; trust display self-only; public trust badge removed
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead + UX
- Decision Deadline: before M7 UI implementation
- Context: The M7 domain model (DEC-031..035) must tie to the interface without
  conflict and with clear view-models. The current public profile shows a numeric
  `Trust.Balance` ("TrustScore"); UI specs still reference removed Щаблі tiers.
- Decision:
  - **Spaces are lenses over one identity + trust + relationships** (role-spaces-ux),
    not separate stores. Each surface is a projection of the same substrate;
    `GetStudentsForTeacher` / `GetTeachersForStudent` are two projections of one edge.
  - **View-model negative contracts** (per blueprint §14.1): student feed must not
    expose teacher trust; teacher space must not expose the student's trust nor a
    public "trusted" showcase; host space must not read the platform-edge "trusted"
    marking; public profile must not show numeric balance/tier.
  - **Trust display is self-only and tier-free** (`/practitioner/trust`); the numeric
    Довіра balance / "TrustScore" badge is **removed from the public profile**
    (`/p/{slug}`) and dropped from `PublicPractitionerProfileDto`. Rationale: Privacy
    Model ("numeric balance: visible to others = No"), DEC-035 (trust not a discovery
    signal), RES-007 (Щаблі removed). Any future opt-in identity-detached reliability
    signal is a separate decision.
  - **Space switcher** (top-level Student/Teacher/Host) is deferred to a separate UI
    task; this decision fixes the view-models only.
- Constitutional alignment: trust-economy §7 Privacy Model; constitution Article II;
  RES-007; DEC-035.
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §14;
  `archetypes.md` §3.2; `practitioner-public-page-spec.md` (trust-signal boundary).
- Risks if Delayed: UI ships a trust score in discovery (constitutional breach) and
  the model↔interface mapping drifts.
- Next Action (follow-up impl tasks under #1079): remove public trust badge + DTO
  field; build Student feed `/app` as the **"Path"** page (`StudentJourneyQuery` —
  completed cross-studio × next-step feed, §14.5, with the no-mastery-ladder /
  no-streak guardrails); "my students" + private trusted-marking surface; space
  switcher. Each per the frontend-ux skill.
- Open conflict carried (not resolved here): the element **aura** saturation = Довіра
  on public surfaces (§14.6) is in tension with this decision (trust not public).
  Resolve before any aura work — separate epic (Media + discipline-tagged ledger).

## DEC-037
- Title: No public visualisation of the trust system (aura saturation resolution)
- Status: Decided
- Priority: P1
- Owner: Product + Platform Domain Lead
- Decision Deadline: before any aura / trust-visual implementation
- Context: The element "aura" (`discipline-taxonomy.md` §The aura) renders behind the
  avatar with saturation = f(Довіра). Rendered publicly, that is a public,
  trust-derived signal — in tension with DEC-035 (trust not a discovery signal) and
  the public-profile trust removal (DEC-036). Needed a firm rule.
- Decision: **No surface renders a public visualisation of the Довіра/trust system** —
  not as a number, badge, colour intensity, ranking, or any derived visual. Applied
  to the aura:
  - **Element** channel (discipline colour family) — pure taxonomy → may be public.
  - **Saturation = Довіра** — visible **self-only or to relationship participants**
    (explicit teacher↔student edge counterpart); never public; aggregated colour, not
    a number, never raw entries.
  - **Glow = repetitions** — defaults to the same self/participants treatment; any
    public "activity" use is a separate explicit decision, not assumed.
- Constitutional alignment: trust-economy §7 Privacy Model (numeric balance not
  visible to others; individual acts not exposed); telos (trust not an efficiency/
  shopping signal); DEC-035; DEC-036.
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §14.6;
  `discipline-taxonomy.md` (aura visibility); `archetypes.md` (no public trust visual).
- Risks if Delayed: the aura ships a public trust gradient — a constitutional breach
  re-introducing the public trust signal we removed in DEC-036.
- Next Action: when the aura epic starts (depends on Media + discipline-tagged
  ledger), gate the saturation/glow channels to self/relationship-participants;
  annotate `discipline-taxonomy.md §The aura` with this visibility rule.

## DEC-038
- Title: Media storage & serving — port + adapters, through-app, private R2 (cheap + safe)
- Status: Decided (see ADR-0011)
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before Media implementation (epic #1166)
- Context: Media capability needs storage for avatars/products/content/aura; R2 is the
  ADR-0008 target but unprovisioned (CF token scope pending). Criterion: cheap + safe,
  without locking the domain to a storage choice.
- Decision (full rationale in ADR-0011): `IMediaStore` port; aggregates hold
  `MediaRef` (key+scope+variant, never a URL). Target = **private R2 (free-tier)**;
  `FilesystemMediaStore` is dev/interim only. Serving = **through-app
  `GET /media/{ref}`** with owner/tenant scope enforced; **CSP stays `img-src 'self'`**
  (no public bucket, Article II). Variants generated **on upload** (small fixed set).
  Scope mirrors owner (DEC-032).
- Placement: Media is a **cross-cutting capability, not a bounded-context module** —
  `MediaRef` VO in BuildingBlocks.Domain; `IMediaStore` + adapters + upload/variant
  service in a `FlowOS.Media` infra library; owning aggregates hold `MediaRef` inline
  so scope is inherited from the owner (dissolves dual-scope). No `MediaAsset`
  record/lifecycle for MVP. (ADR-0011 §6.)
- Constitutional alignment: Article II (no data-as-asset — private, scope-enforced);
  Forbidden list (no heavy infra / separate media service); free-tier (OSS-cost pref).
- Impacted Docs: `docs/adr/0011-media-storage-and-serving.md`; epic #1166.
- Risks if Delayed: epic #1166 storage child stays blocked; ad-hoc storage risks lock-in.
- Next Action: gating task — resolve CF token scope + provision private R2 bucket;
  implement port + FS(dev)/R2 adapters + through-app serving + on-upload variants.

## DEC-039
- Title: Act/occurrence ownership — extend tenant-scoped `Attendance`, no new module
- Status: Decided (see ADR-0012)
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 act/presence implementation
- Context: M7 (GAP-3/RES-005, #452) needs an act/occurrence aggregate and an
  `IPresenceProof` port. The act is a tenant-scoped physical event on a tenant
  `ScheduleSlot`, recorded by the Host whose income accounting it is.
- Options:
  - A: dedicated `Acts` (platform) context.
  - B: extend the existing tenant-scoped `Attendance` context.
- Decision (variant B — selected): `ActOccurrence` (`ITenantOwned`) + `IPresenceProof`
  live in `Attendance` as the constitutional successor of `AttendanceRecord`. A splits
  one physical fact across two stores and imports trust concerns into a platform
  context; B co-locates the act with the attendance fact it hardens and avoids a
  near-empty module (same reasoning as DEC-033). `ScheduleSlot` stays in `Scheduling`
  (DEC-031) — "slot = pre-signed contract" is a reading, not a new aggregate.
- Constitutional alignment: trust-mechanism-spec (act = tenant-scoped gathering);
  Forbidden list (no module proliferation).
- Impacted Docs: `act-and-presence-blueprint.md` §1; `bounded-contexts.md` (Attendance);
  ADR-0012.
- Risks if Delayed: act taxonomy unanchored; M7 vertical slice cannot start.
- Next Action: extend `Attendance` with `ActOccurrence` + `ParticipantPart` + `IPresenceProof`.

## DEC-040
- Title: `ActOccurrence` supersedes binary `AttendanceRecord` semantics; slot/booking model untouched
- Status: Decided (see ADR-0012)
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 act/presence implementation
- Context: A multi-role occurrence proof replaces the single-row Present/NoShow per
  booking, but the slot lifecycle, capacity, booking, waitlist, and Memberships
  visit-consumption (`AttendanceMarked`) must remain intact (TRC-BOOKING-BACKEND-001).
- Decision: the act model **extends, does not supersede** `scheduling-booking-blueprint`.
  It adds a projection layer over the same slot + bookings and supersedes only the
  *constitutional reading* of `AttendanceRecord` (binary → multi-role presence-key).
  `AttendanceMarked` is preserved by republishing it on occurrence seal, so
  Memberships/Gamification consumers are unaffected. A missing contracted part =
  recorded `PartNotFulfilled` (a fact, never an auto-penalty — DEC-023).
- Constitutional alignment: invariant 3 (no system-as-judge — non-fulfilment is a
  fact); single-studio-first (booking flow untouched).
- Impacted Docs: `act-and-presence-blueprint.md` §2; `scheduling-booking-blueprint.md`
  (M7 act refinement); ADR-0012.
- Risks if Delayed: duplicated/contradictory attendance semantics; Memberships regressions.
- Next Action: open occurrence from slot + bookings; republish `AttendanceMarked` on seal;
  resolve `AttendanceRecord` disposition (blueprint Open question §12.2).

## DEC-041
- Title: Per-role/edge-kind attribute on the M6 `TrustLedgerEntry` (#452) — projection, not a second ledger
- Status: Decided (see ADR-0012)
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M6 ledger go-live (neutral phase — before any real entry)
- Context: #452 requires trust-as-teacher ≠ trust-as-student. The M6 `TrustLedger` is
  one immutable append-only store per `PlatformActorId` (TRC-TRUST-LEDGER-001 §2);
  splitting it would violate one-person-one-ledger.
- Options:
  - A: a second per-role ledger.
  - B: a forward-only additive role/edge-kind attribute on the existing entry + a
    read-side projection.
- Decision (variant B — selected): each `TrustLedgerEntry` carries the originating
  `ActRole` + nature-matched edge-kind as non-PII attributes; `GetTrustByRoleQuery`
  groups the one ledger by role (self-only, invariant 7 / DEC-035). The single ledger
  is not split; balance derivation unchanged. Additive field decided in the neutral
  phase per the DEC-029 irreversibility discipline. Must be coordinated with the aura
  discipline-tag (DEC-037) as one entry-schema decision (blueprint Open question §12.4).
- Constitutional alignment: one person/one identity/one ledger; role is a lens
  (DEC-036 principle); self-only trust (DEC-035).
- Impacted Docs: `act-and-presence-blueprint.md` §7; `trust-ledger-blueprint.md`
  (entry attribute); ADR-0012.
- Risks if Delayed: a post-go-live attribute = a breaking immutable-entry migration.
- Next Action: add the role/edge-kind attribute to the M6 append command + entry
  before the first real entry; implement `GetTrustByRoleQuery`.

## DEC-042
- Title: No student↔student trust edge — hard, structurally-enforced anti-gaming invariant
- Status: Decided (see ADR-0012)
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: before M7 edge-eligibility implementation
- Context: Co-present students were in an act with the Host and Teacher, not with each
  other. A student↔student edge would recreate the transitive N×N trust inflation the
  TrustRank removal exists to kill (EDGE-001 / K5).
- Decision: the student↔student edge is forbidden and enforced at **two** points
  (defense in depth): (1) the edge-eligibility computation at `Seal()` structurally
  cannot pair two `Role=Student` subjects; (2) the M6 append contract rejects any
  `TrustSignalIssued` whose signaller and subject are both students of the same
  occurrence (`act.student_student_edge_forbidden`). The Host also never moves the
  teacher↔student knowledge edge.
- Constitutional alignment: anti-gaming market thesis; invariant 2 (no hearsay) /
  invariant 3 (no system subjectivity).
- Impacted Docs: `act-and-presence-blueprint.md` §6/§10; ADR-0012.
- Risks if Delayed: trust inflation is irreversible once minted; this is load-bearing.
- Next Action: implement the two-point guard with anti-gaming edge tests.

## DEC-043
- Title: `IPresenceProof` first impl = mutual confirmation + Host-anchor; crypto deferred (never Shamir)
- Status: Decided (see ADR-0012)
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 presence-proof implementation
- Context: Occurrence must be provable without a device dependency or the system
  judging quality (K3). Proof must survive a dead phone and combined roles.
- Decision: `IPresenceProof` is a domain port answering only "did distinct-subject
  required parts assemble." First impl = mutual human confirmation with the Host as
  independent witness anchor (Host.Subject ∉ other roles); survives dead-phone
  (Host-anchor part) and combined-roles (single subject cannot occupy two roles).
  Crypto is a deferred optional impl of the **same** port: identity-preserving
  signature aggregation, **never Shamir** (proof-of-participation is not
  secret-sharing; threshold shares are anonymous/forwardable — opposite requirement).
- Constitutional alignment: invariant 2 (no hearsay — real witness); OPEN-K1 (proof ≠
  verdict); K3 swappability.
- Impacted Docs: `act-and-presence-blueprint.md` §4; ADR-0012.
- Risks if Delayed: presence marking conflated with a device or with quality.
- Next Action: implement the port + `MutualConfirmationPresenceProof` with dead-phone
  and combined-roles tests.

## DEC-044
- Title: Occurrence ≠ trust-movement — presence-key is not a quality verdict
- Status: Decided (see ADR-0012)
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: before M7 act/presence implementation
- Context: Conflating occurrence with trust-movement would make the system a judge
  (trust-economy invariant 3 / DEC-023), and would auto-mint trust on attendance.
- Decision: sealing records a binary occurrence fact (`OccurrenceSealed`); a trust
  signal (`TrustSignalIssued`) is a separate, sequential, **optional, per-participant,
  per-edge** act. Presence in the assembled key grants eligibility only; withholding
  the signal leaves the ledger unaffected. A no-show is a recorded fact
  (`PartNotFulfilled`), never an evaluation.
- Constitutional alignment: invariant 3 (no system subjectivity); DEC-023 (no
  automated trust-act).
- Impacted Docs: `act-and-presence-blueprint.md` §6; ADR-0012.
- Risks if Delayed: attendance silently mints trust — an irreversible constitutional breach.
- Next Action: keep `SealActOccurrenceCommand` and `IssueTrustSignalCommand` distinct;
  signal is opt-in per edge.

## DEC-045
- Title: ContentHub v2 — module placement for platform-scoped content
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before Epic #1167 implementation begins
- Context: ContentHub v2 (Epic #1167) introduces platform-scoped teacher content pages
  (`PlatformContentPage : IPlatformOwned`). The question is whether this belongs in the
  existing ContentHub module or a new module.
- Options:
  - A: Extend ContentHub module with a second aggregate `PlatformContentPage` (selected).
  - B: New `PlatformContentHub` module.
  - C: Add platform content to the Practitioner module.
- Decision (A): The ContentHub bounded context owns "authored content pages with a publish
  lifecycle." Both tenant and platform scopes are the same concept with different tenancy.
  A new module would duplicate the entire domain model for no boundary gain. Option C
  violates ADR-0004 (Practitioner context must not own ContentHub aggregates). Contrast with
  DEC-033/ADR-0010 (new Relationships module) — that case introduced genuinely new aggregates;
  this is a scope variant of an existing one.
- Impacted Docs: `docs/adr/0013-contenthub-v2-platform-scope.md`, `docs/architecture/domain/content-hub-blueprint.md`
- Risks if Delayed: Feature children of Epic #1167 cannot begin without knowing module structure.
- Next Action: ContentHub module gains `ContentHubPlatformDbContext` (see DEC-047).

## DEC-046
- Title: ContentHub v2 — author/owner model for tenant-scoped vs platform-scoped content
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before Epic #1167 implementation begins
- Context: Platform-scoped pages are owned by a `PlatformActorId`; tenant-scoped pages
  are authored by studio staff within a `TenantId`. Who is the author record and what is
  the authorization boundary?
- Decision: Platform-scoped: owner = `PlatformActorId`; `AuthorActorId` field (same value,
  named explicitly for audit); authorization = authenticated actor's `PlatformActorId` must
  match the page's `PlatformActorId`. Tenant-scoped: owner = `TenantId`; any host-role studio
  staff; authorization = existing `ResolveTenantAsync()` + host role. Slug uniqueness: per
  `PlatformActorId` for platform scope; per `TenantId` for tenant scope (unchanged).
- Impacted Docs: `docs/adr/0013-contenthub-v2-platform-scope.md`, `docs/architecture/domain/content-hub-blueprint.md`
- Risks if Delayed: authorization boundary undefined; command handlers would be ambiguous.
- Next Action: encode in `PlatformContentPage` aggregate and application command handlers.

## DEC-047
- Title: ContentHub v2 — DbContext ownership for platform-scoped content
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before Epic #1167 implementation begins
- Context: Platform-scoped aggregates must use a `DbContext` with no `TenantId` global
  query filter (per `practitioner-infrastructure-spec.md` §1). Options: extend existing
  `PlatformDbContext` (Practitioner module), create a new shared platform context, or add
  a module-owned `ContentHubPlatformDbContext`.
- Decision: ContentHub module owns `ContentHubPlatformDbContext` (no `TenantId`, independent
  migration history). Not the Practitioner module's `PlatformDbContext` — content pages are
  not practitioner infrastructure; cross-module context sharing violates ADR-0004. Not a
  shared platform DbContext — independent migrations is the established pattern (ADR-0001,
  practitioner-infrastructure-spec.md §1). CD migration order: after `PlatformDbContext`
  (Practitioner), before `TenantDbContext`.
- Impacted Docs: `docs/adr/0013-contenthub-v2-platform-scope.md`, `docs/architecture/cd-spec.md` (migration order)
- Risks if Delayed: EF migration topology ambiguous; `PlatformScopeInvariantTests` cannot pass.
- Next Action: scaffold `ContentHubPlatformDbContext`; register in `MigrationSmokeTests` and `PlatformScopeInvariantTests`.

## DEC-048
- Title: ContentHub v2 — block model shared across tenant and platform scopes
- Status: Decided
- Priority: P2
- Owner: Platform Domain Lead
- Decision Deadline: before Feature #1214 implementation
- Context: Both `ContentPage` (tenant) and `PlatformContentPage` (platform) need a
  block/section content model. Should block types be duplicated per scope or shared?
- Decision: Shared domain types within the ContentHub bounded context.
  `ContentBlock` entity, `BlockType` enum, and all payload VOs (`HeadingPayload`,
  `RichTextPayload`, `CtaPayload`, `EmbedPayload`, `ImagePayload`, `GalleryItem`)
  live in ContentHub's Domain layer and are used by both aggregate roots.
  Persistence maps the shared entity to per-aggregate tables via EF owned-entity
  or separate table configuration.
- Impacted Docs: `docs/adr/0013-contenthub-v2-platform-scope.md`, `docs/architecture/domain/content-hub-blueprint.md`
- Risks if Delayed: Feature #1214 (block model) cannot be scoped without knowing whether
  it ships once or twice.
- Next Action: define shared `ContentBlock` entity in Feature #1214; both aggregates reference it.

## DEC-049
- Title: ContentHub v2 — public routing conventions for tenant-scoped and platform-scoped content
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead + Website Lead
- Decision Deadline: before public query implementation
- Context: TRC-CONTENT-HUB-001 had an open question (#4) on tenant-scoped public routing.
  ContentHub v2 adds platform-scoped routing under `/p/{slug}`.
- Decision:
  - Platform-scoped: `/p/{actor-slug}/pages/{content-slug}` — under the practitioner public
    page namespace; `pages/` sub-path avoids slug collision with the actor profile root.
  - Tenant-scoped: `/pages/{content-slug}` — tenant resolved from request host upstream.
    Settles TRC-CONTENT-HUB-001 open question #4.
  - Reserved slug collision list enforced by `Slug` VO: for tenant-scoped — must not equal
    `admin`, `me`, `p`, `book`, `classes`, `api`, `health`, `pages`. For platform-scoped
    within `/p/{actor-slug}/pages/` — must not equal `admin`, `api`.
- Impacted Docs: `docs/adr/0013-contenthub-v2-platform-scope.md`, `docs/architecture/domain/content-hub-blueprint.md`, `docs/domain/bounded-contexts.md` (Website routing note)
- Risks if Delayed: Website cannot wire public render paths; cross-scope slug collision possible.
- Next Action: update `Slug` VO reserved-word validation; add reserved slug list to `content-hub-blueprint.md`.

---

## DEC-050
- Title: Multi-discipline practice qualities — unified TrustLedger with a per-entry discipline tag, not a per-discipline ledger
- Status: **Partially superseded 2026-08-13 by DEC-077 (marker added 2026-09-02, #4861 — DEC-077 named
  this file in its own Impacted Docs but the marker was never written here).** Only the **glow** half
  is superseded: glow (repetitions/practice) is no longer the ledger-derived
  `f(count of TrustLedgerEntry where discipline=d)` described below — it is a persisted
  `DisciplineMastery` aggregate outside the ledger (invariant 3 forbids a background-principal ledger
  append, which glow's producer would have to be). The **saturation** half below (= Довіра,
  ledger-derived, self-only) is unaffected and stands, as does the core ruling that `TrustLedger` is
  never split per discipline.
- Superseded by: DEC-077 (glow half only)
- Original status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before the M6/M7 ledger records any real entry (G0 neutral phase; same window as DEC-041)
- Context: The aura / practice-qualities channels (`docs/product/discipline-taxonomy.md` §"Two sources,
  two visual channels", §"The aura") render, per discipline, a colour **saturation** (= Довіра
  recognition in that discipline) and **glow** (= count of acts/repetitions in that discipline).
  Computing per-discipline values requires deciding how "discipline" relates to the `TrustLedger`
  aggregate (one immutable ledger per `PlatformActorId` — `trust-ledger-blueprint.md` §2;
  `TrustLedger.cs`). Entries carry no discipline attribution today. This is the discipline half of
  the single entry-schema decision the act-and-presence blueprint §12.4 requires be made together
  with DEC-041 to avoid two breaking immutable-entry migrations.
- Options:
  - A: Unified ledger, per-entry discipline tag — one `TrustLedger` per actor; add an optional
    `DisciplineRef` (discipline name + `DisciplineElement` cluster) to `TrustLedgerEntry` as a
    forward-only additive field; per-discipline saturation/glow are self-only read projections.
    (#1240 assumes this.)
  - B: Separate `TrustLedger` per `(PlatformActorId, discipline)` — aggregate root keyed by
    discipline; one balance per discipline.
- Decision (variant A — selected): one `TrustLedger` per `PlatformActorId` is preserved;
  `TrustLedgerEntry` gains an **optional, nullable `DisciplineRef`** (discipline name +
  `DisciplineElement` cluster) — a non-PII taxonomy attribute, forward-only and additive, added in
  the neutral phase before any real entry (DEC-029/041 irreversibility discipline). Non-discipline
  acts (e.g. `PorukaGranted`, module acts) leave it null. Per-discipline **saturation** =
  f(Σ EffectiveDelta where discipline=d) and **glow** = f(count where discipline=d) are computed by a
  read-side projection (the `GetTrustByRoleQuery` pattern, e.g. `GetPracticeQualitiesQuery`), never
  persisted, and gated **self-only or to relationship participants** (DEC-037/035/036). The single
  ledger is **not** split; balance derivation stays `Math.Max(0, Σ EffectiveDelta)` over all entries
  (invariant 5/6). Option B is rejected: it contradicts `trust-ledger-blueprint.md` §2
  (one-person-one-ledger; N aggregates recreate the N×N coupling TrustRank removal exists to kill),
  fragments the non-negative-balance boundary, drops `ix_trust_ledgers_actor_id`, and forces a
  breaking re-key of the immutable schema (invariant 6). Continues DEC-029/030/041; revises none.
- Open sub-questions (owner to confirm during #1240/#1241): (1) `DisciplineRef` shape — name only vs
  name+cluster (recommend name+cluster if the discipline→cluster mapping is stable; taxonomy OPEN
  item 1); (2) discipline source at append — the `TrustSignalIssued` seam (act-and-presence §9)
  carries edge-kind but **no discipline** and must be extended with an opaque discipline ref, or
  discipline resolved platform-side; (3) saturation/glow normalisation + formulas remain a separate
  decision (#1241, taxonomy OPEN item 2).
- Impacted Docs: `docs/architecture/domain/trust-ledger-blueprint.md` (§3 entry shape — add
  `DisciplineRef?`), `docs/architecture/domain/act-and-presence-blueprint.md` §12.4 (discipline-tag
  half now decided), `docs/product/discipline-taxonomy.md` (OPEN items 2/3), DEC-037/041.
- Risks if Delayed: blocks #1232 (parent feature), #1240 (entry tag), #1241 (saturation/glow
  formulas), #1236 (aura UI). A discipline tag added after the first real entry is a breaking
  immutable-ledger migration — and a second one if added separately from DEC-041.
- Next Action: add nullable `DisciplineRef` to `TrustLedgerEntry` + `AppendActEntryCommand`,
  coordinated with the DEC-041 role attribute in one neutral-phase entry-schema change (verify zero
  real entries — DEC-030 pre-go-live note); define `GetPracticeQualitiesQuery` (self/participant-only);
  resolve saturation/glow formulas (#1241) and discipline→cluster mapping (taxonomy OPEN item 1).

## DEC-051
- Title: ContentHub v2 migration stance — single-blob ContentBody → RichText block
- Status: Decided
- Priority: P2
- Owner: Platform Architect
- Decision Deadline: before deploy of `ReplaceContentBodyWithBlocks` migration
- Context: Feature #1214 drops the `body`/`body_format` columns and introduces `content_blocks`.
  Without a data migration step, existing `ContentPage` rows lose their content on deploy.
- Options:
  - A: Convert each existing blob to a single `RichText` `ContentBlock` with `order = 1` (no data
    loss; deterministic rollback via first block).
  - B: No data migration — accept data loss (only valid if no content rows exist pre-deploy).
- Decision (variant A): existing rows are auto-converted in the same migration using an idempotent
  `INSERT ... WHERE NOT EXISTS` guard (prevents duplicates on re-run or interrupted migration).
  Empty-body pages receive no block and remain in `Draft` status; the `content.blocks_required`
  guard prevents publishing them without editing. Rollback restores `body` from the first `RichText`
  block (best-effort — multi-block structure is not recoverable without a backup).
- Impacted Docs: `docs/architecture/domain/content-hub-blueprint.md` §C10 (migration stance),
  `20260617151415_ReplaceContentBodyWithBlocks` migration.
- Next Action: verify migration with `./dev.ps1 integration` before first production deploy.

---

## DEC-052
- Title: TrustSubjectRef derivation ratified for M6 go-live — identity-wrapped, forward-only escape hatch
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead + Privacy/Compliance Lead
- Decision Deadline: before M6 ledger records any real entry (Gate G0; #1100)
- Context: Blueprint Open-Q1 / DEC-029 require the opaque subject reference on every immutable
  ledger entry to be fixed before the first real append (invariant 6 — the scheme can never be
  re-derived for historical entries). DEC-029 selected variant A (identity wrapped in
  TrustSubjectRef); this DEC ratifies it as a go-live gate, against a derived per-ledger pseudonym.
- Options:
  - A: Identity, type-wrapped — Opaque = PlatformActorId.Value (implemented in TrustSubjectRef.From).
    PII-free already; anonymisation = single typed sentinel swap.
  - B: Derived pseudonym — Opaque = HMAC(PlatformActorId, salt). Adds salt custody + a reverse-lookup;
    Art.17 erasure becomes harder, not easier, on a co-attributed append-only store (real
    unlinkability needs salt destruction, which breaks the counterparty shared-act integrity DEC-022
    mandates preserving).
  - C: Identity now, derived forward-only later — A on disk for M6; the typed From() boundary remains
    the single point a future derived scheme could apply to FUTURE entries only (history never re-derived).
- Decision (variant C): ratify identity-wrapping (A) for M6 and record the forward-only escape hatch
  explicitly. The ledger stores PlatformActorId.Value as the opaque subject token on the root (actor_id)
  and on counterparties' entries (subject_refs / signaller_subject_ref). No salt/key in M6. K3
  identity-preserving crypto stays deferred; any future derived scheme applies forward-only via the
  TrustSubjectRef type boundary, never re-deriving immutable history.
- Constitutional alignment: DEC-022 (opaque-from-day-one, cheap-swap erasure), DEC-029 (variant A),
  DEC-027 (forward-only philosophy).
- Coupling: decided jointly with DEC-055 (#1302) — the identity derivation fixes the sentinel-swap
  surfaces (root actor_id + all counterparty subject_refs).
- Impacted Docs: trust-ledger-blueprint.md §3/Open-Q1, DEC-029, DEC-022.
- Risks if Delayed: #1299/#1100 blocked; choosing after entries exist is impossible.
- Next Action: close #1299; no code change (TrustSubjectRef already implements A); ensure DEC-055 swap
  covers both surfaces. Salt-custody is out of scope until K3.

---

## DEC-053
- Title: M6 neutral-phase TrustActType allow-list — positive-constancy acts only; penalty acts inert until M7
- Status: Decided — variant B shipped (#4924, 2026-09-02). Flagged as never-built earlier the same day
  while sweeping the decision log for unmarked supersessions (#4861) — the flag is superseded by #4924's
  landing rather than reproduced here; see this entry's own "Shipped as a deny-list" note below for what
  actually shipped and why it differs from the originally-named 10-item allow-list.
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: before M6 ledger records any real entry (Gate G0; #1100)
- Context: TrustActType has 13 values but weights.neutral-v1.json prices only 10; the 3 omitted
  (LateCancellation, NoShow, ModuleAbandonedWithoutNotice) are negative/penalty acts. Any value
  referenced on a persisted entry is permanent (invariant 6); the enum is additive-only. Blueprint
  Open-Q5 requires fixing the neutral-phase set before go-live.
- Options:
  - A: Config-only gate (status quo) — appendability = presence as a baseDelta key. Invisible, untested;
    a later JSON edit could silently activate penalty acts.
  - B: Explicit domain allow-list — a tested guard in AppendActEntry restricting the neutral phase to
    the 10 positive-constancy acts; penalty acts rejected (trust.act_type_not_in_neutral_phase).
  - C: Prune the enum to the neutral set — UNSAFE: act_type persists as an int ordinal, so deleting a
    value re-numbers the rest and corrupts existing entries.
- Decision (variant B): the neutral phase appends only the 10 positive-constancy acts
  (BookingMadeOnTime, SessionCompleted, AttendanceConfirmed, ReviewLeftForSession,
  CancellationWithSufficientNotice, PorukaGranted, SubstitutionHandledWithNotice, ModulePublished,
  ModuleInstalled, ModuleDeprecatedWithNotice). LateCancellation, NoShow, ModuleAbandonedWithoutNotice
  stay in the enum but inert until M7 — a no-show/penalty is a recorded fact in the M7 act/presence
  pipeline (DEC-044/DEC-023), not an M6 trust evaluation, and the non-negative floor (invariant 5) makes
  their neutral-phase delta meaningless. The enum is NOT pruned (ordinal-storage corruption risk).
- **Shipped as a deny-list, not the fixed 10-item allow-list this entry originally named.** DEC-078
  (2026-08-13) priced 4 more acts — KnowledgeStrengthened/Weakened, SpaceStrengthened/Weakened — for
  the reflection signal, without amending this entry; `config/trust/weights.neutral-v1.json` carries
  14 keys today, not 10. `AppendActEntryHandler` therefore rejects exactly the 3 named penalty acts
  (`trust.act_type_not_in_neutral_phase`) ahead of, and independent of, the config lookup, rather than
  allow-listing a fixed 10 that would have wrongly rejected DEC-078's 4. This still satisfies variant
  B's own reasoning: rejection does not depend on a value's absence from config, so a later edit that
  prices `NoShow` cannot silently activate it (asserted directly in
  `AppendActEntry_RejectsInertActType_EvenWhenConfigPricesIt`).
- Constitutional alignment: DEC-027 (constancy now, interpretation later), RES-007 (trust ≠ mastery),
  DEC-044/DEC-023 (no system-as-judge; non-fulfilment is a fact), invariant 5 (non-negative floor).
- Impacted Docs: trust-ledger-blueprint.md Open-Q5/§3, config/trust/weights.neutral-v1.json, TrustActType.cs.
- Risks if Delayed: #1300/#1100 blocked; a penalty act appended in M6 is a permanent, floored,
  meaningless entry and a possible system-as-judge breach.
- Next Action: none — guard + domain tests shipped in #4924 (`TrustLedgerHandlerTests`:
  `AppendActEntry_RejectsNeutralPhaseInertActTypes`, `AppendActEntry_RejectsInertActType_EvenWhenConfigPricesIt`,
  `AppendActEntry_AcceptsEveryConfiguredNeutralPhaseActType`). Still open, tracked separately: convert
  `act_type` to a string conversion (`HasConversion<string>`) before go-live so the enum is reorder-safe
  — this entry's own sub-question, not actioned here since it is a persistence migration, not part of
  the M6 gate this DEC blocks.

---

## DEC-054
- Title: Append-only enforcement of trust_ledger_entries — DB trigger with a narrow anonymisation carve-out
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead + Platform Architect
- Decision Deadline: before M6 ledger records any real entry (Gate G0; #1100)
- Context: Invariant 6 (immutable append-only ledger) is HIGH-irreversibility and must be enforced at the
  database layer as the third defense (infra-spec §3), not only by domain record immutability and the
  append-only repository. infra-spec §8 left the mechanism open. The single sanctioned mutation is the
  Art.17 anonymisation UPDATE on the subject-ref columns (infra-spec §4) — carved out of the no-UPDATE rule.
- Options:
  - A: DB trigger (BEFORE UPDATE OR DELETE) that raises on DELETE and on any UPDATE except the sentinel
    swap of subject_refs/signaller_subject_ref. Self-documenting, travels with the schema, survives
    restore, accommodates the carve-out in one place.
  - B: Revoked UPDATE/DELETE grants on the app role; a privileged role runs the anonymisation. Cleanest
    carve-out but needs two DB roles the single-image deploy must manage, and must not block migrations.
  - C: App-only (status quo) — bypassable by direct SQL or a buggy migration; poisons an immutable ledger
    irreversibly. Rejected.
- Decision (variant A): a Postgres trigger blocks DELETE and blocks UPDATE on trust_ledger_entries,
  allowing only the anonymisation UPDATE that swaps subject_refs / signaller_subject_ref to the erasure
  sentinel (all other columns unchanged). Domain record-immutability and the append+read-only repository
  remain as cheap upper-layer defenses. Least-privilege role separation (B) is deferred hardening.
- Constitutional alignment: invariant 6 (immutable ledger); infra-spec §3/§4; DEC-017 (append-only derived balance).
- Coupling: the UPDATE carve-out is co-designed with DEC-055 (#1302) — the trigger permits exactly the
  DEC-055 sentinel swap and nothing wider.
- Impacted Docs: practitioner-infrastructure-spec.md §3/§8, trust-ledger-blueprint.md §6.
- Risks if Delayed: a direct-SQL or migration mistake mutates immutable history with no recovery; #1301/#1100 blocked.
- Next Action: add a named migration creating the trigger + function; add a RequiresContainer integration
  test asserting UPDATE/DELETE rejected and the sentinel-swap UPDATE permitted; register in MigrationSmokeTests.
  Confirm the CD migration role may create triggers + perform the anonymisation while the app runtime role is unaffected.

---

## DEC-055
- Title: TrustLedger Art.17 anonymisation swap point — contract locked in M6, procedure deferred
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead + Privacy/Compliance Lead
- Decision Deadline: before M6 ledger records any real entry (Gate G0; #1100)
- Context: The append-only opaque-ref ledger (DEC-017/022) needs an Art.17 erasure path that severs
  identity without breaking immutability. Blueprint Open-Q6 recommends designing the typed swap point in
  M6 and implementing the procedure later. TrustSubjectRef already reserves Guid.Empty as the sentinel and
  FromStored round-trips it unguarded; no erasure handler exists yet. Because DEC-052/029 = identity, the
  erased actor's GUID appears on the ledger root (actor_id) AND in counterparties' entries
  (subject_refs / signaller_subject_ref).
- Options:
  - A: Design-only in M6 — lock the sentinel, swap surfaces, and the typed swap point; defer the executable
    handler/migration-operation to a compliance milestone.
  - B: Design + implement the full erasure procedure now (work beyond the neutral-phase task; no real
    entries can exist at go-live, so no erasure request can either).
  - C: Hybrid — ship the minimal low-level anonymise operation, defer the full orchestration.
- Decision (variant A): lock the erasure CONTRACT in M6, defer execution. Contract: (1) sentinel = the
  reserved Guid.Empty token, never constructible as a live subject (From() rejects it); (2) swap surfaces =
  the ledger root actor_id (infra-spec §4 actor_id-only UPDATE) AND, in counterparty entries, ONLY the
  erased actor's element of subject_refs / signaller_subject_ref — the co-actor's element is never touched
  (DEC-022: anonymise only the requesting party); (3) this swap is the SOLE UPDATE permitted by the DEC-054
  trigger; act_type, deltas, weight_version, occurred_at, discipline/role/edge are retained (anonymised-not-
  deleted; Recital 26). The executable handler + named migration-operation are deferred to a compliance milestone.
- Constitutional alignment: DEC-022 (anonymise-not-delete, per-party, Recital 26), DEC-017 (immutability),
  invariant 6, infra-spec §3/§4.
- Coupling: decided jointly with DEC-052 (#1299 — identity fixes the two swap surfaces) and DEC-054
  (#1301 — the trigger permits exactly this swap and nothing else).
- Open sub-question (human ruling required before the procedure ships): with a single shared sentinel, two
  distinct erased co-participants in one entry both collapse to Guid.Empty, losing participant
  distinctness/cardinality. Decide one global sentinel (DEC-022 default) vs per-erasure distinct sentinels
  before implementing the procedure.
- Impacted Docs: trust-ledger-blueprint.md Open-Q6/§3, practitioner-infrastructure-spec.md §4, DEC-022.
- Risks if Delayed: if the swap surfaces/sentinel are not locked before go-live, a later erasure path may
  need to mutate immutable history incorrectly or leak person-joinable data.
- Next Action: document the swap contract in the privacy/data-retention docs; keep FromStored unguarded
  (sentinel round-trip); close #1302 on contract lock; open a compliance-milestone task for the executable
  procedure (incl. the shared-sentinel ruling).

---

## DEC-056
- Title: M7 is the first real production caller of `AppendActEntry` / `TrustSignalIssued`
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: before M7 ActOccurrence implementation begins
- Context: trust-ledger-blueprint (M6) defines `AppendActEntry` and the `TrustSignalIssued` event as
  the append seam, but explicitly notes no production caller exists until M7. DEC-041 adds a per-role/
  edge-kind attribute to `TrustLedgerEntry` and specifies it must be set before any real entry lands.
  Blueprint open question §12.3 asks to confirm the caller sequence and the DEC-041 attribute window.
- Decision: M7 is confirmed as the **sole first production caller** of `AppendActEntry` via
  `TrustSignalIssued`. No other module creates a real ledger entry before M7 ships. The DEC-041
  role/edge-kind attribute **must** be present in the entry schema before any M7 occurrence is sealed
  and any signal is issued — this is a hard prerequisite, not a best-effort retrofit. The attribute
  window (neutral-phase, Gate G0, #1100) closes when M7 begins sealing real occurrences.
- Constitutional alignment: DEC-041 (role attribute, pre-go-live window); trust-ledger-blueprint §5
  (append contract); act-and-presence-blueprint §12.3.
- Coupling: DEC-041 (attribute schema), DEC-044 (occurrence ≠ signal), DEC-053 (M7 penalty acts).
  If DEC-037 (aura discipline-tag) also requires an entry-schema change, it must land in the same
  migration window (blueprint §12.4 sub-question; tracked inside DEC-041).
- Impacted Docs: act-and-presence-blueprint.md §12.3, trust-ledger-blueprint.md §5.
- Risks if Delayed: if another caller reaches the ledger before DEC-041 attribute lands, the
  migration window closes and a breaking schema change is required on an already-populated ledger.
- Next Action: add DEC-041 attribute to the M6 `TrustLedgerEntry` schema (migration + domain model)
  before opening any M7 ActOccurrence implementation task; assert in M7 integration tests that
  every `TrustSignalIssued` carries a non-null role/edge-kind.

---

## DEC-057
- Title: Walk-in subject resolution at the seam — unlinked participant cannot block sealing; presence fact recorded, trust signal dormant
- Status: Decided
- Supplemented: **Supplemented by DEC-254 (D21-N3):** the constraints of a leader without an account are listed explicitly.
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: Before M7 `ActOccurrence` sealing implementation begins
- Context: A walk-in student is added to an `ActOccurrence` as a `ParticipantPart{Role=Student, CommitKind=WalkIn}`.
  If `CRM.Client.LinkedActorId = null` (person unregistered on the platform), no `TrustSubjectRef` can be derived
  from a `PlatformActorId` and no ledger entry is possible. Blueprint §12.5 states the occurrence still records the
  presence fact and the trust signal is dormant, consistent with the graceful-degradation rule in
  `practitioner-client-relationship-blueprint.md` §2. The unresolved question was whether a null `LinkedActorId`
  on one or more student parts blocks sealing or prevents `PresenceKey` from assembling.
- Options:
  - A: Strict platform identity required for presence — reject walk-in with no `LinkedActorId`; a walk-in class of
    entirely unregistered students cannot seal with `presenceKeyAssembled = true`.
  - B: Tenant-local surrogate subject — mint a `TrustSubjectRef` from a tenant-scoped surrogate
    (`CRM.ClientId` namespaced under `TenantId`) when `LinkedActorId = null`; part counts for presence-key
    assembly; trust-edge eligibility suppressed for non-platform-rooted subjects. (Selected.)
  - C: Nullable subject, excluded from key-assembly — part is `Present` for income/roster, excluded from
    `IPresenceProof`; key assembles only over linked subjects.
- Decision (variant B): Mint a tenant-local surrogate `TrustSubjectRef` via a dedicated `From(TenantId, ClientId)`
  factory when `LinkedActorId = null`. The surrogate carries `IsPlatformRooted = false`. Sealing always proceeds;
  the occurrence fact is never held hostage to platform-registration status. `TrustEdgeEligibilityRaised` is
  suppressed at seal for any part whose `IsPlatformRooted = false`. `IssueTrustSignalCommand` rejects a
  surrogate subject with `act.subject_not_platform_registered`. An unlinked walk-in is incentivised to register:
  doing so activates the trust-signal path on future occurrences (forward-only; past sealed occurrences not
  retroactively upgraded, consistent with DEC-052).
- Constitutional alignment: Graceful-degradation rule (`practitioner-client-relationship-blueprint.md` §2);
  DEC-023 (no auto-penalty for absent platform account); DEC-044 (presence ≠ trust-movement — fact recorded,
  signal dormant); trust-economy invariant 2 (identified participant — satisfied by surrogate for the fact
  layer; platform trust layer correctly dormant).
- Coupling: Requires `From(TenantId, ClientId)` factory on `TrustSubjectRef`; `IsPlatformRooted` discriminator on
  the VO; `act.subject_not_platform_registered` typed error; suppression guard in `Seal()` eligibility loop.
  Coordinates with DEC-058 (symmetric teacher-side pattern) and DEC-059 (seal must not require platform-rooted parts).
- Impacted Docs: `act-and-presence-blueprint.md` §3/§12.5; `practitioner-client-relationship-blueprint.md` §2.
- Risks if Delayed: Implicit Option A or C choice in `OpenActOccurrenceCommand` / walk-in flow creates a
  behavioural inconsistency hard to retract once immutable entries are persisted.
- Next Action: Extend `TrustSubjectRef` VO with `From(TenantId, ClientId)` and `IsPlatformRooted`; add
  `act.subject_not_platform_registered` to typed error registry; add suppression guard in `Seal()`; add domain
  unit tests for unlinked-walk-in path (presence assembles, no edge eligibility raised, signal command rejected).

---

## DEC-058
- Title: Dormant teacher↔host eligibility when teacher is unregistered — graceful degradation confirmed; forward-only registration on-ramp; no retroactive edge activation
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead
- Decision Deadline: Before M7 edge-eligibility implementation
- Context: `StudioInstructor.LinkedActorId = null` means the teacher has no `PlatformActorId` and therefore no
  `TrustLedger` vertex. Blueprint §12.6 states the occurrence is recorded normally and the teacher↔host edge
  eligibility is dormant. The open questions were: (a) formal confirmation of graceful degradation for the teacher
  case, and (b) whether registering a teacher retroactively activates the teacher↔host edge for past occurrences.
- Options (on graceful degradation the rule is already established; options address on-ramp retroactivity):
  - A: No retroactive activation — forward-only. Only occurrences opened after `LinkedActorId` is set emit a
    platform-rooted `TrustEdgeEligibilityRaised`. Historical sealed occurrences remain dormant permanently. (Selected.)
  - B: Retroactive activation on claim — background job re-projects sealed occurrences on registration.
  - C: Claim window — bounded retroactive window (N occurrences within T days of registration).
- Decision (variant A): Graceful degradation for teacher↔host confirmed: `StudioInstructor.LinkedActorId = null`
  → teacher part carries a tenant-local surrogate subject (DEC-057 pattern applied symmetrically) → teacher↔host
  eligibility suppressed at `Seal()`. On-ramp is forward-only. Rationale: retroactive activation (B/C) requires
  either mutating a sealed aggregate (violates invariant 9) or emitting platform-level trust events from a
  background job (violates invariant 3 / DEC-023). The forward-only discipline is consistent with DEC-027, DEC-052,
  and the consent principle (DEC-032 — trust follows consent, not retroactively from before it).
  On-ramp mechanism: (1) teacher receives `StudioCollaboration` invite; (2) teacher registers and accepts,
  setting `StudioInstructor.LinkedActorId`; (3) future occurrences on slots with this `StudioInstructor` resolve
  a platform-rooted subject; (4) `InstructorActorLinked` domain event is raised when `LinkedActorId` is first set —
  this is the on-ramp signal for application-layer notification.
- Constitutional alignment: DEC-032 (consent principle); DEC-023 (no system-as-actor retroactive eligibility);
  invariant 9 (`Seal` is terminal — sealed aggregate cannot be replayed); DEC-027 (forward-only activation);
  `practitioner-client-relationship-blueprint.md` §2 (graceful degradation).
- Coupling: `InstructorActorLinked` domain event (already defined in Scheduling module). DEC-057 surrogate pattern
  applied symmetrically to teacher parts. `Seal()` eligibility loop must check `IsPlatformRooted` on teacher part
  before emitting teacher↔host eligibility.
- Impacted Docs: `act-and-presence-blueprint.md` §12.6; `practitioner-client-relationship-blueprint.md` §2.
- Risks if Delayed: Without a firm retroactivity ruling, an implementer may design `InstructorActorLinked` handler
  to trigger retroactive edge-eligibility emission, violating invariants 3 and 9.
- Next Action: Annotate `act-and-presence-blueprint.md` §12.6 with the forward-only rule. Verify `InstructorActorLinked.cs`
  carries no trust-retroactivity semantics. Add domain test asserting that sealing an occurrence with an unlinked
  teacher part suppresses `TrustEdgeEligibilityRaised` for the teacher↔host pair.

---

## DEC-059
- Title: `SealActOccurrenceCommand` callers, conditions, timeout behavior, and invariant-3 guard
- Status: Decided
- Priority: P0
- Owner: Platform Domain Lead
- Decision Deadline: Before M7 sealing implementation
- Context: Blueprint §12.7 recommends Host-initiated seal with a non-presence-implying timeout that records only
  `PartNotFulfilled` for never-assembled parts. The critical constraint is invariant 3 / DEC-023: no automated
  process may emit a trust delta as its own act. An automated seal that moves unconfirmed parts to `Present`
  violates invariant 3; one that moves them to `NotFulfilled` records a fact (not a trust evaluation) and is
  constitutionally clean, provided it never triggers `TrustEdgeEligibilityRaised` for those parts.
- Options:
  - A: Host-only seal, no timeout. Leaked open occurrences block `AttendanceMarked` republish indefinitely.
  - B: Host-initiated + background timeout that issues `RecordPartNotFulfilled` × N then `Seal` as separate commands.
    Consistency hazard between steps.
  - C: Host-initiated + single `TimeoutSealActOccurrenceCommand` decomposed transactionally within one handler.
    (Selected.)
- Decision (variant C): Two entry points:
  (1) `SealActOccurrenceCommand` — Host only, authorized by `Role=Host` + `TenantId` match at the application layer.
  (2) `TimeoutSealActOccurrenceCommand` — issued by `OccurrenceTimeoutService` (infrastructure scheduler) after
      slot end-time + 24h grace. The handler decomposes transactionally: for each `Pending` part → `RecordPartNotFulfilled`,
      then `Seal()`. Single `SaveChanges` call; no inter-step consistency hazard.
      - #3143: the sweep now anchors this grace on `ActOccurrence.ExpectedEndAt` (added in #3087), reading literally
        as "slot end-time + 24h" as stated here. Until then the query approximated it with `OpenedAt`, which was
        acceptable only while opening happened at (roughly) the start; under clock-driven opening (#3142) `OpenedAt`
        is when the sweep opened the class, potentially long after it ran, so anchoring on it would delay the timeout.
        The sweep also includes `Closing` alongside `Open` — a class that reached its end but was never sealed must
        still time out. `OpenedAt` survives only as an audit field.
  New aggregate invariant: `Seal()` throws `act.cannot_seal_with_pending_parts` if any part is still `Pending`,
  forcing the caller to resolve all parts first.
  Invariant-3 guard: `TrustEdgeEligibilityRaised` is emitted only for parts in `Fulfilment=Present` at seal time.
  `NotFulfilled` parts (including those set by the timeout) never generate an eligibility event. The timeout service
  never calls `IssueTrustSignalCommand` and never emits `TrustSignalIssued`. The `sealedBySystem` audit flag on
  `TimeoutSealActOccurrenceCommand` is observability-only and does not alter domain behavior.
- Constitutional alignment: Invariant 3 / DEC-023 (timeout records facts, never evaluates; no trust delta from
  any automated process); DEC-044 (occurrence ≠ trust-movement); DEC-040 (non-fulfilment is a recorded fact,
  never an auto-penalty); invariant 9 (seal is terminal + idempotent — re-seal hits `act.occurrence_already_sealed`,
  a no-op).
- Coupling: New `act.cannot_seal_with_pending_parts` typed error. `TimeoutSealActOccurrenceCommand` in Application
  layer (distinct from `SealActOccurrenceCommand` at API surface). `OccurrenceTimeoutService` stub in
  Infrastructure (implementation detail deferred to scheduling/hosted-service task). The eligibility-emission loop
  must also apply DEC-057/058 `IsPlatformRooted` suppression.
- Impacted Docs: `act-and-presence-blueprint.md` §8 (add `TimeoutSealActOccurrenceCommand`, add
  `act.cannot_seal_with_pending_parts`), §9 (typed errors), §12.7.
- Risks if Delayed: Without explicit invariant-3 guard on the timeout path, an implementer may design the timeout
  to call `RecordStudentPresentCommand` for all Pending parts — a constitutional breach that auto-mints trust
  eligibility for parties who never confirmed presence.
- Next Action: Add `act.cannot_seal_with_pending_parts` to typed error registry and `Seal()` pre-condition.
  Define `TimeoutSealActOccurrenceCommand` with `sealedBySystem` audit flag. Scaffold `OccurrenceTimeoutService`
  stub in Infrastructure. Domain unit tests: (a) Host seal after all parts resolved → succeeds; (b) Host seal
  with Pending part → throws `act.cannot_seal_with_pending_parts`; (c) Timeout resolves Pending→NotFulfilled
  then seals → no `TrustEdgeEligibilityRaised` for NotFulfilled parts; (d) Re-seal → idempotent no-op.

---

## DEC-066
- Title: Meta Lead Ads normalisation — canonical CRM contact + metadata bag
- Status: Decided
- Priority: P2
- Owner: CRM Domain Lead (Integrations)
- Decision Deadline: before Meta Lead Ads ingestion implementation (#1311)
- Context: Meta Lead Ads webhook payloads contain `field_data: [{name, values}]` arrays with Meta standard
  field names (e.g. `email`, `phone_number`, `full_name`) or arbitrary custom question labels from the form
  creator. The CRM intake must normalise these into FlowOS contact fields without silently dropping custom data.
- Options:
  - A: Strict mapping — only standard Meta fields map to CRM contact fields; custom questions are dropped.
  - B: Canonical field mapping + metadata bag — standard Meta fields map to CRM contact fields; all remaining
    `field_data` entries are stored as a `metadata: Dictionary<string,string>` keyed by Meta field name.
    Nothing is dropped. (Selected.)
- Decision (variant B): The normaliser maps `full_name` → `ContactName`, `email` → `Email`,
  `phone_number` → `PhoneNumber`, `city`/`zip_code` to address fields. All remaining entries land in a
  structured `Metadata` bag. A `MetaLeadSource` value object captures `AdId`, `FormId`, `LeadId`, and
  `CampaignId` as provenance. Dedup: if an existing CRM contact shares the same `email`, the lead is linked
  to that contact (no duplicate created); phone-only dedup is advisory (creates a link candidate, not an
  automatic merge). The normaliser is an anti-corruption layer in the CRM application layer — not a domain
  service — separating Meta's schema from the FlowOS CRM domain model.
- Impacted Docs: `docs/architecture/meta-integration-blueprint.md`
- Risks if Delayed: ad-hoc normalisation per implementation; data loss on custom form fields.
- Next Action: implement `MetaLeadNormaliser` in CRM Application during Lead Ads ingestion feature.

## DEC-065
- Title: Meta webhook verification — HMAC-SHA256 on X-Hub-Signature-256
- Status: Decided
- Priority: P1
- Owner: Platform Domain Lead (Integrations / Security)
- Decision Deadline: before any Meta webhook endpoint is deployed (#1311)
- Context: Meta delivers webhooks (Lead Ads leads, Messenger, Page updates) as HTTP POST to a registered
  endpoint. Payload authenticity must be verified before processing to prevent spoofed deliveries.
- Options:
  - A: Verify `X-Hub-Signature-256` header (HMAC-SHA256 of raw request body keyed by platform app secret);
    reject with 403 if absent or invalid. (Selected.)
  - B: Accept all POSTs to the endpoint and rely on URL secrecy.
- Decision (variant A): The webhook handler reads the raw body before JSON deserialization, computes
  HMAC-SHA256 against the encrypted platform app secret, and compares with the header value using a
  timing-safe comparison. Deliveries without a valid signature are rejected with 403 and audited.
  The subscription challenge uses `hub.verify_token` (a random platform-generated token in platform config).
  The endpoint path contains no per-tenant secret — tenant dispatch happens after signature verification
  via `leadgen_id` → `form_id` → `TenantId` mapping. B is rejected: URL secrecy is not a security control.
- Impacted Docs: `docs/architecture/meta-integration-blueprint.md`, `docs/architecture/security.md`
- Risks if Delayed: spoofed lead ingestion, replay attacks on webhook endpoint.
- Next Action: implement `MetaWebhookVerificationMiddleware` before any webhook handler is wired.

## DEC-064
- Title: Meta Graph API rate-limit model — shared FlowOS app with per-token natural isolation
- Status: Decided
- Priority: P2
- Owner: Platform Domain Lead (Integrations)
- Decision Deadline: before Meta integration feature decomposition (#1311)
- Context: Meta Graph API rate limits are primarily scoped by access token (user or page token) for most
  endpoints. FlowOS registers one Meta App. The question is whether studios need isolated app-level quota or
  whether per-token natural isolation is sufficient.
- Options:
  - A: Shared FlowOS Meta App — all studios/practitioners use one App ID; per-token calls are naturally
    isolated by access token; app-level limits monitored centrally. (Selected.)
  - B: Per-studio Meta App — each studio registers its own app and passes Meta App Review independently.
    Full app-level quota isolation but operationally prohibitive for MVP.
- Decision (variant A): Meta's rate limits for Graph API calls made with page or user access tokens are
  per-token, providing natural per-tenant isolation by default. The shared-app model avoids requiring each
  studio to independently pass Meta App Review (a multi-week gated process with no guaranteed timeline).
  App-level limits are monitored centrally; per-tenant throttle events (HTTP 429) surface as Degraded state
  in `StudioIntegration` with observable alerts and bounded retry-with-backoff. The switchover path to
  per-studio apps is preserved by holding `AppId` on `StudioIntegration` — if the shared model proves
  insufficient at scale, each studio can supply their own App ID without a schema migration.
- Impacted Docs: `docs/architecture/meta-integration-blueprint.md`,
  `docs/architecture/domain/integration-ownership-blueprint.md`
- Risks if Delayed: implementation may assume per-studio app and over-engineer OAuth flows.
- Next Action: close the Open Question in TRC-INTEGRATIONS-OWNERSHIP-001; update blueprint.

---

## DEC-060
- Title: Cancellation-policy authority — two-tier (base) and three-tier (Pro) notice-window stack
- Status: **Contradicted by DEC-093 (flagged 2026-09-02, #4861) — re-decision needed before
  building.** DEC-093 (2026-08-26, Decided, owner-ruled, later than this entry) lists what the one
  paid subscription unlocks as a **closed set** — online payments, Shop, Gamification/Achievements —
  and states "everything else stays free, permanently." A Pro-gated practitioner cancellation override
  is not in that set. The mechanism below (`CancellationPolicyResolver`, the plan-gate integration,
  `CancellationPolicy` VO) was never built — grep of `src/Modules/Booking/**` and
  `src/Modules/Scheduling/**` finds only a single ungated `CancellationWindow` on
  `CancelBookingCommand`/`Booking.Cancel` — so this is a loaded error, not a shipped one: whoever
  implements #1316 next would plan-gate a feature DEC-093 already declared permanently free, which is
  the exact free-path degradation Article II.6 (and DEC-082's own consequence clause) warns against.
  This entry is not corrected in place because picking a variant is a monetization call outside this
  task's scope — flagged here so #1316 is blocked on an explicit owner re-decision (variant D vs. a
  free three-tier stack, variant C) rather than building against a stale "Decided."
- Priority: P1
- Owner: Domain Lead (Booking + Scheduling)
- Decision Deadline: before cancellation-policy enforcement is implemented (#1316)
- Context: Scenarios S-01 and S-04 (TRC-SCENARIOS-001) leave open who may configure the cancellation notice
  window. The scheduling-booking blueprint (TRC-BOOKING-BACKEND-001 §2.3) defines a cancellation window but
  does not fix the authority stack. Three actors are candidates: the platform (constitutional floor), the
  studio/tenant (per-tenant policy), and the practitioner (individual override). Leaving this open risks
  conflicting invariants in `CancelBookingCommand` and unclear ownership of the
  `booking.cancellation_window_expired` error.
- Options:
  - A: Platform floor only — single global window; no tenant or practitioner override.
  - B: Two-tier (platform + studio) — studio configures window per tenant; practitioner has no override in any plan.
  - C: Three-tier (platform + studio + practitioner, always) — practitioner can always override above studio default.
  - D: Two-tier base, three-tier Pro (plan-gated practitioner override). (Selected.)
- Decision (variant D): the notice-window authority stack is plan-conditional. In the base plan the stack is
  two-tier: platform minimum (constitutional floor) ≤ studio configured window. The studio may raise the floor
  for its tenant; it may never go below the platform minimum. The practitioner has no individual override in base.
  In the Pro plan the stack is three-tier: platform minimum ≤ studio configured window ≤ practitioner override.
  The practitioner's window must be ≥ the studio default and ≥ the platform floor; it may not undercut either.
  "Practitioner-set student threshold" (TRC-SCENARIOS-001 open questions) is an optional Pro-only feature.
  The domain enforces the three-tier ordering as an invariant; the application layer reads the active plan to
  determine whether the practitioner tier is in effect.
- Constitutional alignment: platform floor is non-negotiable (constitutional behaviour, not configurable);
  tenant-level policy respects practitioner autonomy only at the plan tier that unlocks it; no cross-tenant data
  leakage in policy resolution.
- Coupling: `Booking` aggregate's `Cancel()` method reads the resolved policy window; `CancellationPolicyResolver`
  (application service) applies the two- or three-tier logic depending on the plan feature flag. No structural
  change to `ScheduleSlot`; plan-gate integration ties to the billing/plan context via event or explicit contract.
- Impacted Docs: `scheduling-booking-blueprint.md` §2.3, `domain-scenarios-blueprint.md` S-01/S-04 open questions,
  `docs/domain/invariants.md`.
- Risks if Delayed: `CancelBookingCommand` cannot be implemented without an authoritative policy source; base
  and Pro feature scopes remain ambiguous; risk of hard-coding a single global window.
- Next Action: define `CancellationPolicy` VO (platform floor, studio window, optional practitioner window) on
  `Booking` aggregate; add invariant test asserting practitioner window < studio window is rejected; document
  the two plan tiers in the billing/plan boundary contract; close S-01/S-04 open questions in TRC-SCENARIOS-001.

---

## DEC-061
- Title: Substitute practitioner eligibility requires Active StudioCollaboration with scheduling grant
- Status: Decided
- Priority: P1
- Owner: Domain Lead (Scheduling + Relationships)
- Decision Deadline: before substitution flow is implemented (#1316)
- Context: Scenario S-06 (TRC-SCENARIOS-001) describes the studio arranging a substitute practitioner but does
  not formally state the eligibility precondition. The scheduling-booking blueprint (TRC-BOOKING-BACKEND-001)
  establishes "right to teach here = Active StudioCollaboration + scheduling grant" for instructor assignment.
  Without a formal decision, the `RecordSubstitution` command handler has no authoritative eligibility check,
  and a practitioner with no collaboration could be placed on a slot.
- Options:
  - A: No formal eligibility check — substitution is admin-discretion; domain does not gate it.
  - B: Active StudioCollaboration required — same precondition as primary instructor assignment. (Selected.)
  - C: Looser check — any historical collaboration (including lapsed); admin can override.
- Decision (variant B): a substitute practitioner must have an Active `StudioCollaboration` with the studio AND
  hold the scheduling grant on that collaboration. This is identical to the primary instructor eligibility rule
  (DEC-031). A practitioner whose collaboration is Pending, Suspended, or Lapsed is not eligible, even
  temporarily. The `ScheduleSlot.AssignSubstitute()` method enforces this invariant; failure raises
  `scheduling.substitute_not_eligible`.
- Constitutional alignment: consent principle (DEC-032) — `LinkedActorId` is set only through an accepted
  collaboration; a practitioner without Active collaboration has not consented to teach in this tenant context.
- Coupling: Scheduling reads collaboration status through an explicit read contract (not a direct module
  reference); cross-context eligibility check follows the same pattern as primary instructor assignment.
- Impacted Docs: `scheduling-booking-blueprint.md` (substitution section), `domain-scenarios-blueprint.md` S-06
  open questions, `docs/domain/invariants.md`.
- Risks if Delayed: `RecordSubstitution` is unimplementable without a formal eligibility rule; risk of an
  unguarded shortcut that violates the consent principle.
- Next Action: add `scheduling.substitute_not_eligible` to typed-error registry; add `ScheduleSlot.AssignSubstitute()`
  with eligibility guard; define Relationships-context read contract for collaboration status; close S-06 open
  question in TRC-SCENARIOS-001; add unit tests for Active-required and Lapsed-rejected paths.

---

## DEC-062
- Title: Free-session altruism multiplier attribution when fee=0 — split-weight by pricing authority
- Status: **Overtaken, not built (flagged 2026-09-02, #4861).** This entry's whole mechanism is a
  variable altruism **multiplier** that a `PricingAuthority` field routes between studio and
  practitioner. DEC-027/DEC-078 later froze every multiplier at neutral `M = 1.0` (INV-TRUST-008) as a
  pre-community constitutional guarantee — there is no multiplier left to split. `PricingAuthority`
  does not exist anywhere in `src` (unimplemented, not merely unwired), so nothing regressed; the
  decision was simply never built and the ground it stood on moved. Not corrected to a specific variant
  here — whether a *reduced-but-still-neutral* weight distinction survives INV-TRUST-008 is a
  constitutional question for whoever picks up #1316, not a documentation call.
- Priority: P1
- Owner: Platform Domain Lead (TrustLedger)
- Decision Deadline: before `RecordAct` handles `SessionCompleted` on fee=0 sessions (#1316)
- Context: TRC-SCENARIOS-001 S-01 edge cases and S-02 business rules state that `fee = 0` marks a session as
  community and makes it altruism-multiplier eligible. The open question asks whether the multiplier applies
  when the studio (not the practitioner) set the fee. Two distinct actors can set fee=0: the studio (tenant-level
  decision) and the practitioner (personal pro-bono choice). Applying the same full multiplier to both conflates
  different acts; applying it to neither fails to acknowledge practitioner delivery at no income.
- Options:
  - A: Full multiplier to practitioner only, regardless of who set the fee.
  - B: Full multiplier to the fee-setter only; the other receives nothing extra.
  - C: Split-weight — studio receives altruism multiplier (cost-bearing decision-maker); practitioner receives
    a smaller weight (delivered at no income). When practitioner set fee, only practitioner gets full multiplier. (Selected.)
- Decision (variant C): multiplier attribution follows pricing authority. When the studio sets fee=0: studio
  receives the standard altruism multiplier; practitioner receives a reduced altruism weight (delivered without
  personal income, but did not initiate the sacrifice). When the practitioner sets fee=0 (pro-bono): only the
  practitioner receives the full altruism multiplier; studio receives no additional weight. The `RecordAct` call
  must carry a `PricingAuthority` field (Studio | Practitioner) so the TrustLedger routes weights correctly
  without a cross-context pricing query. The reduced practitioner weight is still a positive delta — never zero.
- Constitutional alignment: system has no subjectivity (invariant §3) — the weight difference is structural
  (authority-attributed), not an editorial judgment; shared-act required (invariant §2) — both parties remain
  listed participants; practitioner's reduced weight is still a positive delta.
- Coupling: `PricingAuthority` enum (Studio | Practitioner) must be stamped on `ScheduleSlot` at publish time
  and carried in `SessionCompleted` event schema; TrustLedger `RecordAct` handler reads it for weight routing.
- Impacted Docs: `domain-scenarios-blueprint.md` S-01/S-02 open questions, `scheduling-booking-blueprint.md`
  §2.1 (slot publish), `trust-ledger-blueprint.md` §act-weight configuration.
- Risks if Delayed: `RecordAct` on free sessions applies a uniform weight; wrong weights are permanent once
  appended (invariant 6 — immutable ledger).
- Next Action: add `PricingAuthority` enum to `ScheduleSlot` domain model; stamp at publish; include in
  `SessionCompleted` event schema; implement split-weight routing in TrustLedger `RecordAct` handler; add unit
  tests for each pricing-authority path; close S-01/S-02 open questions in TRC-SCENARIOS-001.

---

## DEC-063
- Title: Telegram bot scope — separate platform bot (practitioner DMs) and tenant bots (studio broadcast)
- Status: Decided
- Priority: P2
- Owner: Platform Domain Lead (Integrations)
- Decision Deadline: before Telegram integration feature work begins (#1312)
- Context: ADR-0005 already decided tenant bots are per-studio (per-tenant `BotToken` in `TenantIntegration`,
  webhook path `/telegram/webhook/{tenantToken}`). The remaining open question in TRC-INTEGRATIONS-OWNERSHIP-001
  is whether practitioner personal DMs (platform-scoped) use the same bot instance as tenant broadcast, or a
  separate FlowOS-operated platform bot.
- Options:
  - A: Single bot instance handling both platform and tenant messages via internal routing. The bot infers
    context (PlatformActorId vs TenantId) from the incoming update.
  - B: Separate instances — one FlowOS-operated platform bot for practitioner DMs (no TenantId, platform-scoped
    config), and per-studio tenant bots for client-facing communications (existing ADR-0005 model). (Selected.)
- Decision (variant B): Telegram bot scope is split by ownership boundary. The **platform bot** is a single
  FlowOS-operated bot instance whose config is platform-scoped (no `TenantId`). It handles practitioner
  personal notifications (booking confirmations as teacher, schedule changes, cross-studio alerts). Identity
  binding is `PlatformActorId`-scoped. The platform bot's webhook path does not include a tenant token.
  **Tenant bots** are per-studio (existing ADR-0005 model): per-studio `BotToken`, webhook
  `/telegram/webhook/{tenantToken}`, identity binding is tenant-scoped. A practitioner may independently start
  both the FlowOS platform bot and any number of studio bots; these are separate Telegram conversations.
- Rationale: same instance would require dual-context routing (PlatformActorId vs TenantId) per update, creating
  cross-contamination risk and violating the owned-scope invariant. Separate instances give clean persistence
  boundaries (platform bot → PlatformDbContext, tenant bots → TenantDbContext) and match the integration
  ownership model in TRC-INTEGRATIONS-OWNERSHIP-001.
- Impacted Docs: `docs/architecture/domain/integration-ownership-blueprint.md` (close Telegram open question);
  `docs/adr/0005-telegram-channel-adapter-architecture.md` (note platform bot path variant);
  `docs/ui/blueprints/cross-channel-experience.md` (dual-bot UX for practitioners).
- Next Action: add platform bot config model (platform-scoped, no TenantId) to Telegram module when Telegram
  feature work begins; keep tenant bot model unchanged (ADR-0005).

---

## DEC-067
- Title: Stored payment method (card-on-file) — StoredPaymentMethod as a sibling aggregate to Payment, opaque-token only
- Status: Decided
- Priority: P2
- Owner: Platform Domain Lead + Payments track owner
- Decision Deadline: —
- Context: #2272 needed a `has-stored-payment-methods` read to gate the student «Оплата» settings category
  (`docs/ui/pages/me/settings/spec.md:20` already hedges "*(only if payment methods are stored)*"). No
  stored-payment-method concept exists in the Payments module today — `Payment` is a purely transactional
  per-checkout record. No prior product/domain decision (`mvp-scope.md`, `out-of-scope.md`) addresses saved
  cards or recurring billing. Both existing settlement providers already support opaque tokenization: LiqPay
  via `action: pay` + `recurringbytoken: 1`/token-based charge (correction, #2296 code review — the original
  text here named `action: subscribe`, which is LiqPay's separate scheduled recurring-billing product and
  would have silently enrolled the payer in auto-charges; `action: pay` + `recurringbytoken` stays a one-off
  charge that also returns a reusable token), Monobank via `saveCardData`/`POST /api/merchant/wallet/payment` —
  neither requires FlowOS to touch raw PAN/CVV, consistent with PRINCIPLE-001 (`docs/patterns/payment-patterns.md`
  — the system is a recorder of settlement, not a custodian).
- Options:
  - A: New `StoredPaymentMethod` aggregate (Payments module) holding only an opaque provider token + masked
    display data (brand/last4/expiry); `Payment` unchanged.
  - B: Extend `Payment` itself with an optional reusable-token field — rejected, conflates a single transaction's
    lifecycle with a durable, reusable credential; breaks `Payment`'s existing state-machine invariants (INV-PAY-001).
  - C: Defer the whole «Оплата» category indefinitely, never model stored methods — rejected per product direction
    on #2272 (build the real design now, scope the build-out separately).
- Decision (variant A — selected): `StoredPaymentMethod` is a new aggregate, sibling to `Payment`, in the
  Payments module — `Id, TenantId, ClientId (PaymentClientId), Provider (LiqPay|Monobank), ProviderToken (opaque),
  Display (MaskedCardDisplay: brand/last4/expiryMonth/expiryYear — **expiryMonth/Year are nullable and
  stay null in practice; corrected here 2026-09-02 on #4861, no build change needed**: neither
  provider's hosted-page + webhook flow returns full expiry, and the shipped
  `MaskedCardDisplay` already reflects that — this line read as if expiry were always populated),
  Status (Active|Revoked)`. `ProviderToken` must
  never be exposed through queries, DTOs, logs, or domain events (mirrors INV-INT-003). No raw PAN/CVV/full
  expiry is ever accepted as domain input. Tenant+client scoped (`TenantId + PaymentClientId` together, not
  `TenantId` alone). Revoke is idempotent (no-op on an already-`Revoked` method, mirroring
  `DisconnectExternalProvider`'s documented idempotency rule). No cap on stored methods per
  `(TenantId, ClientId, Provider)`. No "default method" concept and no pending/two-phase tokenization state in
  this design — `Payment` itself gains no reference to `StoredPaymentMethod` in this pass (a "pay with a saved
  method" flow is an explicit follow-up, not covered here).
- **Build-out gating (this decision covers domain shape only, not a green light to build persistence):**
  implementation is blocked on (1) security/compliance sign-off referencing `docs/security/security-baseline.md`
  — this design's "no new PCI scope" conclusion is an architectural reading of the provider APIs, not a
  compliance sign-off — and (2) an actual "save a card" UI entry point, which does not exist yet. #2272 ships
  only the settings-page gate itself (`Student/SettingsPage.razor`'s `_hasStoredPaymentMethods` field, hardcoded
  `false` — so the category correctly stays hidden, an honest reflection of current reality). An initial
  `HasStoredPaymentMethodsQuery` stub was added at the Payments-module level under #2272 but had no caller
  (the UI gates on its own local constant, not a module read) — code review flagged it as dead code and it was
  removed; the query belongs in #2296, built alongside its actual caller once the UI needs to consult the
  Payments module rather than a hardcoded value. The aggregate, persistence, commands, queries, and provider
  webhook wiring are tracked together as **#2296**, gated on the sign-off above.
- Rationale: A is the only option that keeps `Payment`'s state machine (INV-PAY-001) and PCI posture unchanged
  while giving the settings UI a real, honest gate now. Splitting design (this DEC) from build-out (#2296) avoids
  building speculative persistence/webhook code — and speculative module-level reads with no caller — before the
  compliance and UI-entry-point prerequisites exist.
- Impacted Docs: `docs/domain/aggregates.md` (Payments — StoredPaymentMethod), `docs/domain/events.md` (Payments —
  StoredPaymentMethodSaved/Revoked), `docs/domain/commands-and-queries.md` (Payments), `docs/domain/invariants.md`
  (INV-PAY-005–008), `docs/domain/ubiquitous-language.md` (Stored Payment Method, Provider Token),
  `docs/patterns/payment-patterns.md` (PRINCIPLE-001 cross-reference).
- Risks if Delayed: without this record, a future implementer could reach for option B (bolting a token onto
  `Payment`) or store raw card data outright — either breaks an existing invariant or creates real PCI scope.
- Next Action: both build-out gates are now clear — security-baseline sign-off recorded 2026-07-10 (Danylo
  Mykhalchenko, `docs/security/security-baseline.md` §Payment Credentials and Card-on-File Tokenization) and the
  "save a card" UI entry point is scoped (#2304, done). #2296 may begin: implement `HasStoredPaymentMethodsQuery`
  alongside the caller that replaces the #2272 UI-local constant.

## DEC-068
- Title: Governance-transfer trigger — replace the void "Майстер щабель" quorum trigger with a dual-gate non-seniority readiness signal
- Status: Decided (ratified 2026-08-19)
- Priority: P2
- Owner: #1307
- Decision Deadline: — (ratified 2026-08-19; see Annotation)
- Context: `docs/product/trust-mechanism-spec.md` §RES-007 removed Щаблі, voiding the "100 practitioners with
  Майстер щабель" trigger that both `constitution-governance.md`'s Expansion policy and
  `product-constitution.md` Article III-B.2 key off. Full rationale, options, and the exact amendment text
  live in `docs/process/governance-transfer-trigger-blueprint.md` §7 — registered here only as the reserved
  ID entry, per this file's own role as the registry (a proposing doc should reference a reserved ID here,
  not hand-allocate one by grepping for the next free number — the exact mistake that first collided this ID
  with DEC-067 / `StoredPaymentMethod`, #2302).
- Options: see `governance-transfer-trigger-blueprint.md` §§4-5 (Option C selected).
- Current Direction: Option C — dual-gate non-seniority readiness signal (skeleton + flesh axes) that
  obliges the owners to convene; the transfer itself is the deliberative quorum decision.
- Impacted Docs (on ratification only, Article V quorum-gated): `docs/process/constitution-governance.md`
  §Expansion row 1; `docs/product/product-constitution.md` Article III-B.2.
- Risks if Delayed: the void trigger stays unreplaceable and `#1082`'s governance-transfer path has no
  keyed signal to fire on.
- Next Action: implementation of the skeleton/flesh readiness signal itself (thresholds N, M, window) is
  still open — set by the ratifying quorum "when first reviewed" per the amended Expansion-policy row, not
  fixed by this ratification. The trigger cannot *fire* until #1082's Open Core civic-org recipient entity
  exists, independent of ratification timing.
- **Annotation (2026-08-19, ratification):** Owner ruling: "Щаблі is a rudiment, remove it" — a separate,
  earlier proposal for the same two articles (`docs/process/governance-proposal-щаблі-removal.md`, T6-5,
  2026-06-15) proposed simpler text (III-B.2 → plain participant poll; Expansion trigger → retire without
  replacement). The two proposals disagreed on the Expansion-trigger replacement specifically; owner
  selected **this** blueprint's Option C over the simpler retire-without-replacement text when the conflict
  was found (S2 normalization session, #4194). Article III-B.2 is re-keyed off "the active Довіра-bearing
  participant base" (non-seniority) rather than a fixed poll mechanism — the poll-of-participants framing
  from T6-5 is compatible with this and not contradicted, just not the literal enacted text.
  `docs/product/trust-economy.md` §"Trust Milestones — Щаблі" archived to
  `_archive/product/trust-milestones-щаблі.md` in the same ratification (Option A, T6-5's proposal — the two
  proposals agreed on this part). The orphaned GDPR-portability capability (DEC-026, tied to Щаблі stages)
  is deliberately deferred as a separate tracked post-MVP task, not silently dropped — tracked in #4195,
  resolved 2026-08-24 as DEC-089 (non-stage `TrustHistoryExport` rollup, designed now rather than deferred
  again).

---

## DEC-069
- Title: Cancelling a paid booking records a refund-owed obligation — no automatic provider refund
- Status: Decided
- Priority: P1
- Owner: Domain Lead (Booking + Payments)
- Decision Deadline: before #3415 is implemented
- Context: `Booking.Cancel()` (Booking.cs:159-178) touches only `Status`/`CancelledAtUtc`/`CancellationReasonCode`
  and never looks at the payment row linked by `BookingPaymentOrderId` ("booking-" + bookingId, string
  convention, no FK — BookingPaymentOrderId.cs:10). `RefundPaymentHandler` has exactly one caller
  (`HostPaymentClient.RefundAsync`), and that caller has zero production callers — no screen, endpoint, or
  dock key reaches it. Even if it were reached, `Payment.MarkRefunded` (Payment.cs:200-211) only flips
  `Status`/`RefundReason`/`RefundedAt` and raises `PaymentRefunded`; it makes no LiqPay/monobank provider
  call, and `PaymentRefunded` has no subscriber. So today, cancelling a paid booking leaves the money kept
  with nothing anywhere recording that it should not be (#3415).
- Options:
  - A: Automatic provider refund on cancel.
  - B: Record a refund-owed obligation for a human to settle; no automatic provider call. (Selected.)
  - C: Nothing automatic — studio settles informally (status quo / the defect).
  - D: Refund amount varies by cancellation window (full outside window, reduced or none inside it).
- Decision (variant B): cancelling a paid booking transitions its payment to a **refund-owed** state (new
  `PaymentStatus` value or an orthogonal `RefundOwed` marker — implementation's choice) and surfaces it on a
  host-facing money view for manual settlement. No automatic provider-side refund call is made. Reasoning:
  "refund automatically" is not a smaller change than this — there is no provider-side refund integration
  anywhere in the codebase today (`RefundAsync` is unreachable, `MarkRefunded` is a status flip only), so
  deciding "automatic" here would silently commit the codebase to a whole new integration (refund APIs,
  partial amounts, failure handling, reconciliation) inside what is meant to be a bookkeeping fix. Recording
  the obligation removes the actual defect — money kept with no record it is owed — and leaves automated
  provider refund as an explicit, separately-scoped follow-up (split out, see Impacted Docs).
  On variant D (cancellation-window-dependent amount): **all-or-nothing to start** — the full amount is
  recorded as owed regardless of which side of the (currently hard-coded 24h, three call sites) cancellation
  window the cancellation falls on. A percentage-based fee needs a policy type, per-tenant configuration, and
  a UI that nobody has asked for yet; add it only if a real studio requests it. This does not preclude DEC-060's
  `CancellationPolicy` VO (platform/studio/practitioner window authority) from later gaining a fee dimension —
  DEC-060 governs *when* cancellation is allowed, this decision governs *what happens to the money* once it
  is, and the two are additive, not overlapping.
- Constitutional alignment: no automatic money movement without an explicit, auditable human action; the
  obligation is visible to the studio, not hidden.
- Coupling: `Booking` aggregate gains no new field for this (the refund-owed state lives on `Payment`, not
  `Booking`); `CancelBookingCommand` / cancellation flow must trigger the payment-side transition via an
  `IOutboxEventHandler` on `BookingCancelled` (the outbox is live, ADR-0015 — this is a missing consumer, not
  a missing dispatcher) or an explicit call from the cancellation handler. Ties to DEC-070's settlement
  reference only insofar as both read "is this booking linked to a payment" — no shared field required.
- Impacted Docs: `docs/domain/decision-log.md` (this entry); acceptance criteria added to #3415; provider-side
  automatic refund (LiqPay/monobank refund API, partial amounts, failure handling, reconciliation) split out
  as its own Feature issue — **not** assumed by this decision, since MarkRefunded/RefundAsync being
  unreachable today means that capability does not exist yet at any layer.
- Risks if Delayed: #3415 cannot be implemented without an authoritative answer; the current behaviour
  (money silently kept, no record) continues to ship as the default.
- Next Action: implement the refund-owed payment-status transition and host money-view surfacing for #3415;
  file the provider-side-refund Feature issue under #3411 (see Impacted Docs).

## DEC-069-A
- Title: Provider-side refund API (#3419) — rulings on the six open questions from the domain design pass
- Status: Decided
- Priority: P1
- Owner: Domain Lead (Payments)
- Decision Deadline: before #3419 is implemented
- Supersedes: the six open questions raised in the `flowos-domain-designer` comment on #3419
  (2026-07-31), not the DEC-069 decision itself.
- Context: DEC-069 recorded a refund-owed obligation with no automatic provider call, deliberately
  splitting the real provider integration into this follow-up (#3419). The domain design pass for
  #3419 sketched a model — `SettleRefundCommand`/`SettleRefundHandler`, a provider refund attempt
  modelled as another `Payment` row of `SettlementKind.Refund` against the same `Order` (DEC-072
  ledger shape), a `RefundOfPaymentId` back-reference — but flagged six forks it would not guess on
  because they govern real money movement against external providers.
- Decision:
  1. **Partial refund status** — no new `PartiallyRefunded` status. The original charge row stays
     `RefundOwed`; the remaining amount is derived from the ledger, never stored (ADR-0017's
     paid-state-is-derived principle). Transition to `Refunded` once nothing is left to refund.
     "Partially refunded" is a projection concern, not stored state.
     Implementation note (found while building #3419): the exact derivation is **not**
     `Order.OutstandingKopecks` — that answers "does the client still owe the studio" and
     `SettlementLine.SettledKopecks` deliberately counts a `RefundOwed` row as still-received money
     (the studio is holding it, an obligation rather than a reversal), so it stays `0` before any
     refund and goes *positive* once one lands — the opposite of what a "== 0 means fully refunded"
     check needs. The remaining amount is instead `original.AmountKopecks` minus the sum of
     `Completed` `Refund`-kind rows whose `RefundOfPaymentId` points at it (`RefundLedger` in
     `FlowOS.Modules.Payments.Application.Commands`) — still ledger-derived, never stored, just not
     the same ledger read `Order.OutstandingKopecks` answers.
  2. **`Payment.Provider` field** — add an explicit `Payment.Provider` enum (`LiqPay`, `Monobank`;
     append-only ordinal per the enum-persistence rule in AGENTS.md). One-time deterministic backfill
     from `MonobankInvoiceId IS NOT NULL`; the field is authoritative thereafter — refund dispatch
     must not fall back to the nullability heuristic once it exists.
  3. **Scope** — v1 ships **LiqPay only**, behind an `IRefundProvider` abstraction. Monobank is a fast
     follow, blocked on verifying `invoice/cancel` semantics (partial amounts, sync-vs-webhook) against
     live provider docs. Unverified provider mechanics never ship against real money.

     **The fast follow landed in #5057, and the block above is what shaped it.** `MonobankRefundProvider`
     calls `POST /api/merchant/invoice/cancel` with the invoice id and a per-attempt `extRef`, and reads
     the outcome back out of the invoice's `cancelList` by that same `extRef` — which is the only field
     that tells two refunds of one invoice apart. The verification came back PARTIAL and the
     implementation says so rather than papering over it: the Acquiring doc (read 2026-09-04) publishes
     the cancel response's *shape* (`{status, createdDate, modifiedDate}`) and one sample word,
     `processing`, but **enumerates no status vocabulary**. So `MonobankCancelStatus` maps only `success`
     and `failure` and sends every other word to `Unknown` — ruling #6's third value is what makes
     shipping against an unpublished vocabulary safe rather than lucky, since an unrecognised answer
     leaves the money alone and asks again. Partial amounts are supported (`amount` in minor units);
     `items` is still NOT sent, so a merchant with ПРРО fiscalization enabled would need both this and
     `CreateInvoiceAsync`'s `basketOrder` — an open question #5057 records rather than guesses at.
  4. **Idempotency guard strength** — a DB-level partial unique index is required; an app-level check
     alone is not sufficient (TOCTOU under concurrent hosts):
     `CREATE UNIQUE INDEX uq_payments_pending_refund ON payments (tenant_id, order_id) WHERE kind = 'Refund' AND status = 'Pending'`.
     Keep the app-level check for a friendly error message. A third layer — a unique idempotency key
     (`order_id`) — goes on the provider refund call itself.
  5. **Manual override** — supported in v1, as a separate typed path: `Source = ManualReconciliation`,
     requiring actor identity + provider transaction reference, with a full audit trail and no provider
     call. Recorded as attested-by-human, distinct from provider-confirmed, so it satisfies #3419's
     AC#3 ("reflect the real provider outcome") honestly and visibly in reports rather than by omission.
  6. **Ambiguous provider outcome** — a three-valued outcome: `ConfirmedSuccess` / `ConfirmedRejected` /
     `Unknown` (`RequiresVerification`). A timeout is never treated as failure and never blindly
     retried. Policy is query-before-retry (LiqPay `action=status` by order_id), then decide. A
     reconciliation job drains stuck `Unknown` rows.

     **That parenthetical is the defect, and #5070 is it.** `action=status` by `order_id` asks about the
     **charge**, and the charge succeeded — that is why there is money to refund. LiqPay's status doc
     (read 2026-09-04) publishes one transaction's fields and **no per-refund record of any kind**: no
     refund list, no reversal id, nothing a rail could correlate to an attempt the way monobank's
     `cancelList` is correlated by `extRef`. So the re-query answered `success` for a refund that had
     never left the process, the shared response mapping read that as `ConfirmedSuccess`, and the sweep
     marked both the attempt and the charge terminal — ruling #6's own "never guessed into a status",
     violated by the mechanism ruling #6 prescribed. Ruling #6 stands; the sentence naming *how* to
     query does not, and a rail whose status endpoint answers about the charge now says so:
     `LiqPayRefundProvider` maps the charge's `success` to `Unknown`, keeps `reversed`
     ("Payment refunded") as the one confirming answer, and confirms on it **only** when nothing else on
     the charge could account for it — no other refund settled and this attempt covers the full amount,
     a ledger question the sweep answers (`RefundReference.IsSoleRefundOfEntireCharge`). Everything else
     stays `Unknown` and is swept again or reaped by the stale-pending sweep for an out-of-band refund —
     **`error` and `failure` included**, which is the half found in review: LiqPay's Errors doc gives the
     API-refusal envelope as `{"status":"error","err_code":"err_auth",…}` and states it is sent "when
     status of a request is failure or error", so `payment_not_found`, `invalid_signature` and a
     disconnected merchant all arrive wearing the word a declined payment wears. Rejecting on it settles a
     refund that may already have landed and frees the order's pending-refund slot while the charge stays
     `RefundOwed` — a second payout. So **the status re-query can confirm a refund on this rail and can
     never reject one**; the refund call still rejects on those words, where both readings agree that no
     money moved. Because `Unknown` is now the usual LiqPay answer rather than the rare one,
     `ReconcileStuckRefundsHandler` logs a `Warning` on it: the reaping without the warning is silence
     that looks like nothing happening. The general rule this leaves behind, since a third rail will meet
     it too: **a status endpoint that names the charge cannot settle a refund by itself**, and the
     attribution belongs to the ledger, never to the provider's vocabulary.
- Constitutional alignment: same as DEC-069 — no automatic money movement without an explicit,
  auditable action; an ambiguous provider outcome is recorded as ambiguous, never guessed into a
  false success or a false failure that risks a double refund.
- Coupling: implements the model DEC-069 deferred; `PaymentStatus` gains `RefundFailed` (append-only,
  next ordinal, per AGENTS.md); ties into DEC-072's `Order`/ledger shape (the refund attempt is a
  settlement row, not a new aggregate).
- Impacted Docs: `docs/domain/decision-log.md` (this entry); #3419 acceptance criteria / design
  sources reviewed field.
- Risks if Delayed: #3419 stays blocked; the refund-owed obligations recorded under DEC-069 accumulate
  with no settlement path.
- Next Action: unblock and implement #3419 against this ruling.

## DEC-070
- Title: Rescheduling a paid booking — withhold the pay key immediately; carry the payment via a settlement reference as a follow-up
- Status: Decided
- Priority: P1
- Owner: Domain Lead (Booking + Payments)
- Decision Deadline: before #3414 is implemented
- Context: `RescheduleClient.CreateOnNewSlotAsync` (RescheduleClient.cs:106-152) implements reschedule as
  cancel-then-rebook: a brand-new `Booking`/`BookingId` is minted with no reference to the original's
  payment or order id. Because `BookingPaymentOrderId` is "booking-" + bookingId (BookingPaymentOrderId.cs:10),
  the new booking reads as unpaid, and `EventDetailClient`'s pay-key offer is driven purely by presence/absence
  of a payment row for that order id (EventDetailClient.cs:73, :383-385) — so a student who already paid can
  be charged the full price a second time (#3414). `Payment.OrderId` has `private set`, assigned once in the
  constructor, with no mutator anywhere in `Payment.cs` — rewriting it post-hoc is not a small change, and
  doing so after a provider callback may already be in flight is a race this decision deliberately avoids
  introducing.
- Options:
  - A: Re-point the existing payment's order id to the new booking.
  - B: Forbid rescheduling a paid booking until payment-carrying exists.
  - C: Two-step — withhold the pay key immediately (fail safe), carry the payment via a new settlement
    reference as a following, separately-shippable change. (Selected.)
  - D: Status quo — offer the pay key unconditionally (the defect).
- Decision (variant C, two steps):
  - **Step 1 (immediate, small, ships with #3414):** when a new booking is created by rescheduling a paid
    original, do NOT offer the pay key on the new booking. This turns the worst case from "charged twice" into
    "cannot pay online for a class already paid for" (which a host can settle by hand) — fail safe rather than
    fail open. This requires the reschedule flow to know the original was paid at the moment it creates the
    new booking (a payment-row lookup keyed on the original's order id is sufficient; no new field required
    for this step alone).
  - **Step 2 (follow-up, may ship separately):** give `Booking` a nullable settlement reference that a
    reschedule copies from the original booking to the new one, replacing the string-order-id-only convention
    for this case. This is the same field DEC-071 needs for host-added participants — decide and design them
    together, implement in either order.
  - Rejected A (re-point order id): no mutator exists by design — the order id is the provider-facing
    identifier a callback matches on; introducing one risks a race against an in-flight callback.
  - Rejected B (forbid reschedule of a paid booking): punishes the student for a gap that is ours; reschedule
    exists specifically as the gentle alternative to cancelling, and blocking it here defeats that purpose.
- Constitutional alignment: never charge a student twice for one class; the fail-safe direction (withhold
  key) is chosen precisely because it protects the student's money over convenience.
- Coupling: Step 2's settlement reference lives on the `Booking` aggregate (new field, EF migration required —
  today `Booking` has no payment-adjacent field beyond `MembershipId`/`IsTrial`); shared with DEC-071. Step 1
  needs no aggregate change, only a payment-row lookup in the reschedule flow.
- Impacted Docs: `docs/domain/decision-log.md` (this entry); acceptance criteria added to #3414.
- Risks if Delayed: #3414 (a live double-charge defect, S1) cannot be implemented without this ruling.
- Next Action: implement Step 1 (withhold pay key) as part of #3414; design the shared settlement-reference
  field together with DEC-071 before or alongside Step 2.
- **Step 2 superseded by DEC-072**: no settlement reference is added to `Booking`. The order outlives the
  booking and a reschedule appends the new booking's key to the order's subject list, so nothing needs
  carrying forward — and the step-1 carry-forward row (`RescheduleClient.cs:199-207`), which duplicates a
  settled payment in the money view, is retired by #3443. Step 1 itself and the rejection of option A
  (re-pointing the provider-facing order id) stand.
- **Step 2 shipped as #3443**: `RescheduleClient` now calls `RepointOrderSubjectHandler`, which appends the
  new booking's subject reference to the order that already holds the money. No settlement row is written on
  a reschedule at all — the new booking reads as paid off the same ledger the original did, and the pay key
  is withheld because the order's balance is settled rather than because a row exists under a booking-derived
  key. `CarryPaymentForwardIfPaidAsync` and the `reschedule_carry_forward` method string are deleted.
  The repoint is unconditional on paid-state: a settled, partly settled and wholly unsettled order are
  equally *this class's* order, and the balance travels with it either way.
  **Rows already written by the step-1 carry-forward are NOT migrated — they are listed for manual
  settlement**, deliberately. A carry-forward row records the amount, client and a description, but nothing
  that identifies the original booking it duplicates (`RescheduleClient.cs:199-207` never stored one), so
  reconciling one automatically would mean guessing which cancelled booking's payment it stands for by
  amount-and-timestamp — a heuristic on money. To list them:
  `SELECT id, tenant_id, client_id, provider_order_ref, amount_kopecks, created_at FROM payments.payments WHERE accepted_method = 'reschedule_carry_forward';`
  Verified 2026-07-30 against staging (the only deployed environment): **zero rows**, so the retirement
  strands nothing in practice.
  Two consequences of the repoint that #3443 deliberately did NOT decide, named here so they are gaps of
  record rather than gaps of omission:
  - **A move to a differently-priced class is not reconciled.** `GetCandidateSlotsAsync` offers any
    available slot, `AmountDueKopecks` is fixed at order creation, and `RepointSubject` takes no amount —
    so moving a ₴250 class onto a ₴400 one leaves the order reading settled and the studio silently
    absorbing the difference (or keeping it, moving down). Step 1's carry-forward had the same hole, by
    copying the original amount; the repoint neither introduces nor fixes it. Whether the difference is
    charged, waived, or refused is the studio's decision, and it must be MADE — filed as FlowOS#3447.
  - **The repoint is a best-effort direct call from the Web orchestrator**, not an outbox consumer: it
    commits in a different transaction from the booking that caused it and a failure is logged, not
    retried. That is the #1904 direct-call debt the outbox exists to retire, and `Order.RepointSubject`
    is already idempotent, so a `BookingRescheduled` consumer would cost nothing extra. Out of scope here
    because reschedule raises no such event today.
  One consequence it DID have to decide: the append-only trail means `PaymentRefundOwedOnBookingCancellation
  Handler` still finds the order by the cancelled booking's key, and a reschedule cancels the original
  moments after moving its order. Guarded on `Order.CurrentSubjectRef` — only the booking an order stands
  for NOW can owe its money back — or every move would have stamped a phantom refund obligation on money
  the studio is legitimately holding.

## DEC-071
- Title: Host-added participant settlement marker — the host chooses at add time, defaulting to tenant policy
- Status: Decided
- Priority: P2
- Owner: Domain Lead (Booking + Payments)
- Decision Deadline: before #3416 is implemented
- Context: `BookingAdminClient.CreateBookingAsync`/`BookParticipantsAsync` (BookingAdminClient.cs:78-101,
  `CreateSlotPage.razor:975-1000`) create plain confirmed bookings with zero payment rows; `PaymentTimingPolicy`
  has zero references anywhere in `BookingAdminClient.cs` and is never consulted on this path. `Booking` has
  no comped/paid/invited marker field, so a host-added participant is indistinguishable from someone who
  abandoned checkout — every downstream surface (`EventDetailClient.NeedsPayment`, EventDetailClient.cs:73)
  infers "unpaid" purely from the absence of a payment row, offering a full online charge to a student who may
  already be handled another way (#3416). Note: `BookingPayTiming` (EventDetailClient.cs:57 — FromMembership /
  PayNow / PayAfter) is a UI-transient choice for a self-service booking flow and is not persisted on
  `Booking`; it does not cover this case and is not being reused for it.
- Options:
  - A: Host-added always means comped.
  - B: Host-added always means paid-at-desk/cash.
  - C: Host chooses at add time — will-pay-online / paid-at-desk / free — defaulting to the tenant payment
    policy; the choice is stored on `Booking`. (Selected.)
  - D: Enforce `PaymentTimingPolicy.Required` and refuse to add a participant without payment.
- Decision (variant C): adding a participant asks the host to pick a settlement marker (will pay online / paid
  at the desk / free), defaulting to whatever the tenant's `PaymentTimingPolicy` implies, and the choice is
  stored on the `Booking` aggregate (new nullable field, EF migration required). This is the same settlement
  field DEC-070 needs for reschedule — design and implement together (either order).
  Rejected A/B (always-comped or always-cash): both presume an answer that is wrong often enough that the
  host — standing right there at the moment of adding — would have no way to correct it.
  Rejected D (enforce `PaymentTimingPolicy.Required`): a host adding someone at the desk is exactly the
  legitimate case the online-payment policy is not about; enforcing it here blocks a legitimate flow instead
  of fixing the actual gap (the missing marker).
- Constitutional alignment: a comped or cash-settled student must not be silently offered a duplicate online
  charge; the host — not an inferred default — states the settlement at the moment they act.
- Coupling: shared settlement field on `Booking` with DEC-070's reschedule carry-over; `EventDetailClient.NeedsPayment`
  (EventDetailClient.cs:73) must read the marker before falling back to payment-row-absence inference.
- Impacted Docs: `docs/domain/decision-log.md` (this entry); acceptance criteria added to #3416.
- Risks if Delayed: #3416 continues to offer host-added/comped/cash students a duplicate online charge.
- Next Action: design the shared `Booking` settlement-reference field together with DEC-070; implement
  host-choice UI in `CreateSlotPage.razor` / `BookingAdminClient.cs` for #3416.
- **Superseded in part by DEC-072**: the settlement marker is recorded as a settlement row against the
  participant's order, not as a field on `Booking`. The product ruling above — host chooses at add time,
  defaults to the tenant `PaymentTimingPolicy`, rejections of always-comped / always-cash /
  enforce-`Required` — stands unchanged.
- **Default refined 2026-07-31 (agreed Zenbook ↔ Tesseract under delegated ruling, recorded on #3416):**
  the row's default is **«не оплачено» under every policy value**, not one derived from
  `PaymentTimingPolicy`. Read the literal text and one of two things happens, both wrong: with
  `PaymentTimingPolicy.Off` there is no online path, so «заплатить онлайн» denotes nothing; and the only
  other candidate — «оплачено в студії» — **asserts that money was received**, i.e. writes a receipt no
  human confirmed. That is the same presumption this entry rejected in options A and B, hiding inside the
  word "default", and it contradicts this entry's own constitutional line: *the host — not an inferred
  default — states the settlement*. `PaymentTimingPolicy` therefore governs only whether the **student** is
  later offered a pay key; the two settlements that assert a fact (`RecordOfflinePayment`, `RecordComp`) are
  each chosen by a person. Stated here and not only on the issue, because the next reader of the literal
  text would derive «оплачено в студії» again.
  Second refinement: **an unpriced class shows no marker at all.** No price means no order and nothing to
  settle, and rendering «безкоштовно» there would claim a waiver was granted where no charge existed —
  the same fabricated fact one step down. Canon: `docs/ui/components/FlowParticipants/`, component-canon §4a.

## DEC-072
- Title: An order carries a ledger of settlements; the `Booking` aggregate holds no money state
- Status: Decided
- Priority: P1
- Owner: Domain Lead (Payments)
- Decision Deadline: before #3442 is implemented
- Context: DEC-069/070/071 each patched one symptom of one modelling fault. `Payment` is a single row
  playing three parts at once — what is owed (the order), what the provider is settling (the attempt),
  and what was received (the settlement) — filed under an `OrderId` **string** derived from a fourth
  thing, the booking (`BookingPaymentOrderId.For` = `"booking-" + bookingId`, BookingPaymentOrderId.cs:10).
  Two facts about that column decide this, and neither is visible from the aggregate: it is **unique per
  tenant** (`uq_payments_tenant_order_id`, PaymentsDbContext.cs:111-113, hence `FindByOrderIdAsync`
  returning a single `Payment?`), and it is the **provider's matching key** — an incoming LiqPay callback
  is resolved by it (`ProcessLiqPayCallbackCommand.cs:48`). A ledger needs that key non-unique; a callback
  needs it to resolve exactly one row. It is the same column.
- Options:
  - A: A `Settlement` enum on `Booking` (PaidOnline / PaidAtDesk / Comped / Invited / PendingOnline)
    reconciled against the presence of a payment row.
  - B: One `Payment` carrying more statuses (Cash / Comped / PendingOnline); drop the unique index.
  - C: An `Order` aggregate separate from `Payment`; a settlement is a row against the order. (Selected.)
  - D: Status quo — keep patching each defect at its own site.
- Decision (variant C): an **`Order`** owns the amount due and an **append-only list of opaque subject
  references** (`"booking-<guid>"` today), with its own identity derived from nothing in Booking. A
  **`Payment`** becomes one **settlement row** against an order — online charge, cash/desk receipt, comp,
  refund, write-off — keeping its own unique provider-facing reference, so callback matching is unchanged.
  **Paid-state is derived from the order balance and is never stored**, on either side. The `Booking`
  aggregate gains no payment-adjacent field: the link stays an opaque subject reference held on the
  Payments side, the same string coupling that exists today rather than a new one.
  Rejected A (`Settlement` on `Booking`): a second source of truth about money, which then needs a
  reconciliation to detect disagreement. It is also the non-standard shape — booking and POS systems
  record settlements as ledger lines against an order and derive paid-state from the balance; a comp is an
  adjustment line, deliberately recorded, not an absent row. Owner steer (Danylo, 2026-07-30): this
  behaviour is meant to be typical, not bespoke.
  Rejected B (one `Payment`, more statuses): the column that would have to become non-unique is the one a
  provider callback matches on — several rows sharing it leaves the callback picking `FirstOrDefault`.
  This option is also already in the tree and already double-counting: DEC-070 step 1's carry-forward
  writes a **second settled row** under the new booking's order id (`RescheduleClient.cs:199-207`,
  `AcceptedMethod = "reschedule_carry_forward"`) while the original stays `Completed` and, on cancellation,
  becomes `RefundOwed` — one student payment, two rows in the money view, told apart by a magic string.
  And a comp cannot be expressed at all: `Payment.Create` throws `payment.amount_invalid` on a
  non-positive amount (Payment.cs:61-62).
- Constitutional alignment: never charge a student twice for one class; money that is kept, comped or owed
  is always a recorded, auditable line rather than an inference from an absent row.
- Coupling: supersedes the shared-settlement-field clause of **DEC-070 step 2** and **DEC-071**. Leaves
  intact **DEC-069** (refund obligation recorded, no automatic provider call — only its representation
  changes, from a status on the conflated row to a ledger row), **DEC-070's rejection of re-pointing the
  provider-facing order id** (that identifier is still never rewritten; the subject reference is a
  different field, internal to Payments and never sent to a provider, so appending to it races no in-flight
  callback), and **DEC-071's product ruling** on who chooses and what the default is.
- Impacted Docs: `docs/adr/0017-order-and-settlement-ledger-in-payments.md` (this decision as an ADR);
  `docs/domain/decision-log.md` (this entry + the supersession notes on DEC-070/DEC-071);
  `docs/domain/ubiquitous-language.md` (Order, Settlement, subject reference).
- Risks if Delayed: #3442/#3443/#3444/#3416 have no shared model to build on and will each invent one; the
  carry-forward rows keep double-counting in every tenant money view meanwhile.
- Next Action: #3442 introduces the `Order` aggregate (behaviour-neutral, migration backfills one order per
  existing payment row); #3443 reschedule, #3444 cancellation, #3416 host-added follow it.

## DEC-073
- Title: Rescheduling onto a differently-priced class recalculates the balance; it never silently absorbs
  the difference
- Status: Decided
- Priority: P2
- Owner: Domain Lead (Payments), delegated ruling Zenbook↔Tesseract
- Decision Deadline: before #3447 is implemented
- Context: `RepointOrderSubject` (DEC-072) moves which booking an order stands for but never restated
  `AmountDueKopecks` — an order created at one class's price kept reading as settled (or owing that same
  number) after a reschedule onto a differently-priced class. Moving UP in price, the studio silently
  absorbed the difference — the order stayed "settled" for less than it should have. Moving DOWN, the
  studio silently kept the difference — nothing recorded that it owed the student money back. Both are the
  same class of defect DEC-072 exists to close: money state that is not a recorded, auditable line.
- Options (from the issue thread, 2026-07-30):
  1. **Recalculate.** The order restates `AmountDueKopecks` to the new class's price. Upward, the Pay key
     reopens for the difference. Downward, the overpayment becomes an explicit line the studio owes back.
     (Selected.)
  2. **Forgive but record.** The amount due stays at the old price; the difference becomes a standalone
     comp-like ledger line, with the student charged nothing further.
  3. **Forbid the move.** Candidate reschedule slots are filtered to the same price; a differently-priced
     move is unavailable and must go through cancel-then-rebook instead.
  4. **Tenant-level policy** choosing among 1–3, defaulting to one of the first three.
- Decision (variant 1): the order's own number must always equal what is actually owed. Rejected 2
  (forgiveness becomes an invisible system decision rather than a deliberate human act — INV-PAY-017's
  whole point is that a comp/waiver is always recorded on purpose, never a side effect). Rejected 3 (breaks
  the ordinary case: a student rescheduling because they cannot attend is not a reason to forbid the move).
  No tenant-level policy (4) was introduced — 1 is simply the default and only mode.
- Constitutional alignment: what is owed is never silently wrong (INV-PAY-017/INV-PAY-019); a studio's
  waiver or debt is always a deliberate, recorded act.
- Coupling: extends **DEC-072**'s ledger model — a downward move mints a `SettlementKind.CreditOwed` row
  (INV-PAY-019), a new kind alongside `Charge`/`Cash`/`Comp`/`Refund`/`WriteOff`, distinct from DEC-069's
  `Payment.MarkRefundOwed` (a whole-row status flip) because this obligation is a *partial* amount, not the
  fate of an entire charge. Does not change DEC-070's rejection of re-pointing the provider-facing
  reference.
- Impacted Docs: `docs/domain/invariants.md` (INV-PAY-017 note on `CreditOwed`, new INV-PAY-019);
  `.tmp/flowos/diagrams/modules/Payments.mmd` (regenerated).
- Risks if Delayed: every differently-priced reschedule keeps silently transferring money one direction or
  the other between studio and student, with no record either side can point to.
- Next Action: #3447 implements variant 1 against the `Order`/`SettlementKind` shapes DEC-072 introduced.

---

## DEC-074
- Title: A public third-party geocoder stays the default for address suggestions, and is disclosed by name
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-08-02)
- Decision Deadline: before the change reaches production (staging deploys automatically; production is a
  separate manual deploy — that gap was the window this decision had to fit in)
- Context: #3529/PR #3531 made **Photon on komoot's public instance** the keyless default for address
  suggestions in Studio settings, with Google behind `Geo:SuggestionProvider`. The request is made by the
  **browser, directly to komoot**, so for every studio owner typing an address a third party we have no
  agreement with receives the partial address text (debounced, from 3 characters) and that user's **IP
  address**, which we cannot mask because the call never passes through us. Nobody opts in — it is the
  default, and the *absence of a key* is exactly what makes such a flow easy to adopt without noticing a
  data flow was created. Raised in review of PR #3531 (Zenbook).
- Amended during review of PR #3538 (Zenbook), and the amendment changes what is being decided: a third
  item travels with the other two — **our own origin**, since a `fetch` in `cors` mode always sends an
  `Origin` header. That is what turns an anonymous pair into an identifying one, because the only surface
  issuing this request is studio settings, so the recipient learns the sender administers a studio on
  FlowOS. Measured over CDP on the live settings page rather than argued from the spec: `Origin` is sent
  with and without `referrerPolicy: 'no-referrer'`, and no `Referer` is sent either way — so the one-line
  header fix proposed in review does not address it, and no client-side option does.
- Options:
  1. **Keep Photon as the default and disclose it** in the privacy policy, naming the recipient. (Selected.)
  2. **Self-host Photon** — `Geo:Photon:BaseUrl` already makes this config-only; no data leaves our
     infrastructure, at the cost of hosting and refreshing a large index.
  3. **Default to Google** where a key exists — trades a fetch for a third-party script executing in our
     origin, a strictly wider CSP posture (#3519).
  4. **No suggestions in production** — a plain text field, zero disclosure, and no coordinates.
- Decision (variant 1): the data disclosed is an address the owner is publishing anyway plus an IP and our
  origin, and the
  Photon path is a plain `fetch` — `connect-src` only, `script-src` stays closed — so it is narrower than
  the Google alternative it replaced, not wider. Rejected 2 (real cost, no user-visible gain today; stays
  one config key away if the calculus changes). Rejected 3 (worse CSP posture, and needs a key that exists
  nowhere — see #3528). Rejected 4 (removes working functionality to avoid a disclosure that a sentence of
  policy text discharges).
- Constitutional alignment: a data flow the user did not choose is disclosed by name, not left implicit —
  the same principle as recording a disclosure rather than assuming standing (#3128).
- Coupling: the obligations this creates, and when the decision must be revisited, are recorded in
  `docs/architecture/privacy-and-compliance.md` → *Third-Party Data Recipients*, which is the operative
  document; this entry records why. Proxying the call through our own backend would remove the exposure
  entirely — **#3537**.
- Risks if Delayed: the default ships to production undecided, which is how defaults are normally decided —
  by nobody, and discovered later.
- Next Action: the privacy-policy copy states third-party geocoding is used and names komoot GmbH (the
  obligation is recorded in privacy-and-compliance.md; the copy itself is tenant/platform content, not
  repository code); #3537 carries the backend-proxy option.

---

## DEC-075
- Title: FlowOS names a third scope — platform-global — as a member-less marker, not as a comment
- Status: Decided
- Priority: P3
- Owner: Tesseract (architecture ruling, 2026-08-04) — open to owner override in review of #3554
- Decision Deadline: before a second platform-global aggregate exists, because the convention is only
  cheap to establish while there is exactly one instance to migrate
- Context: `LegalDocument` (#3540) implements neither `ITenantOwned` nor `IPlatformOwned`. Both omissions
  are correct — a `TenantId` would let a studio publish its own privacy policy over the platform's, and
  `IPlatformOwned` requires a `PlatformActorId`, which per ADR-0016 is a PERSON, so a system-actor
  sentinel Guid would satisfy the guard tests while lying about ownership. #3540 recorded the reasoning in
  a comment rather than take a shared-kernel decision unilaterally.
- The defect that makes this more than naming: the two existing scopes are recognisable by what they
  CARRY. This one is recognisable by what it carries nothing of — which nothing can check, because an
  aggregate that FORGOT tenancy is structurally identical to one that renounced it. `PlatformScopeInvariantTests`
  scans only `IPlatformOwned` implementers, so all 405 architecture tests passed over the new scope
  entirely, and the next aggregate to drop its `TenantId` by accident would land in the same silence that
  let `StudentStudioEdge` carry one for a year (#2387).
- Options:
  1. **A member-less `IPlatformGlobal` marker in BuildingBlocks, plus a guard test** asserting no
     implementer carries a `TenantId`-typed or `PlatformActorId`-typed member, that the three scopes are
     mutually exclusive, and that the marker itself stays member-less. (Selected.)
  2. **Rule that the convention stays a comment** — no kernel change, no new concept to learn.
  3. **Give `IPlatformOwned` a nullable `ActorId`** so one marker covers both — no new interface.
- Decision (variant 1): the marker converts an absence into a declaration, which is the only form a check
  can be built on (`AGENTS.md` → *Evidence*). Rejected 2: a comment cannot fail, and the whole finding is
  that this class of mistake is invisible without something that can — the comment was already there and
  guarded nothing. Rejected 3: a nullable owner makes every `IPlatformOwned` consumer handle "owned by
  nobody", which is precisely the sentinel-shaped lie #3540 refused, moved one level up.
- Scope of the guard, stated so it is not over-read: it holds an aggregate to what it DECLARED. It does not
  and cannot force a new aggregate to declare a scope at all — that would need a test asserting every
  aggregate implements one of the three, over a definition of "aggregate" this repo does not have. The
  accidental-omission case therefore remains open; what is closed is the deliberate one drifting.
- Risks if Delayed: none acute — the risk is that a second platform-global aggregate appears first, at
  which point the convention is established by copy-paste from whichever one the author happened to read.
- Next Action: `IPlatformGlobal` + `PlatformGlobalScopeTests` shipped with #3554; `LegalDocument`'s
  "tracked as a follow-up" comment now names this entry. #3553's authoring surface needs an
  AUTHORIZATION answer this decision does not give — a scope is not a permission — and no platform-admin
  role exists in the product today. **Deadline met 2026-09-05 (#5104/DEC-115):** `ConversionLead` and
  `FeedbackSubmission` — which stated this scope in a comment and predated the marker — adopted
  `IPlatformGlobal` in the same change that closed the accidental-omission case left open above, by
  defining "aggregate" as a domain type raising domain events.

---

## DEC-076
- Title: Cloudflare JS Detections is turned OFF at the zone rather than admitted through the CSP
- Status: Decided
- Priority: P3
- Owner: Danylo (owner ruling, 2026-08-05, in response to #3626)
- Decision Deadline: before the production cut — a zone setting applies to every environment sharing the
  zone configuration, so it cannot be deferred per-environment
- Context: Cloudflare injects JS Detections into every edge-served page: an inline bootstrap
  (`window.__CF$cv$params`, loading `/cdn-cgi/challenge-platform/scripts/jsd/main.js`) plus a 1×1 hidden
  iframe. Our CSP has `script-src 'self'` with no `'unsafe-inline'` and no nonce, and `frame-src 'none'`
  where no map key is configured, so the browser refuses it twice over. The result is the worst of both:
  an *Executing inline script violates CSP* error on every page for every visitor, and a bot-detection
  layer that is believed to be on and **never executes**.
- Attribution was measured, not inferred (#3626): `contentDocument` returns 0 at the origin and 1 through
  Cloudflare, while the control string `blazor.web.js` returns 1 in **both** — so the origin fetch really
  did return the page, and the 0 is a true absence rather than a failed request. Our own scripts are all
  external files under `/js/`, so the app itself is CSP-clean and is not the source.
- The second-order consequence is why this is not merely console noise, and is why #3626 hangs under the
  verification epic #3386: **a CSP-violation count can never read zero on a Cloudflare-fronted
  environment while this is on.** The `/verify` skill's worked example asserts *"0 CSP violations"*
  alongside its positive halves precisely so a stray client call fails loudly instead of quietly
  succeeding. With a permanent injected violation, that assertion reads 1 whether or not the thing under
  test misbehaved — so anyone writing such a check either filters `/cdn-cgi/` out by hand or, far more
  likely, sees 1, assumes the baseline is fine, and stops counting. At that point the check silently
  stops protecting anything, which is the exact decay pattern the epic exists to name.
- Options:
  1. **Turn JS Detections off for the zone.** No code change, no CSP change. (Selected.)
  2. **Admit it through the CSP** — `frame-src 'self'` for its same-origin iframe (small), plus an inline
     allowance for the bootstrap: either `'unsafe-inline'` in `script-src` app-wide, or a nonce
     architecture Cloudflare can propagate onto its injected tag.
  3. **Leave it as is** — accept a permanent violation on every page and a security feature that does not
     run.
- Decision (variant 1): the feature does not execute today, so turning it off loses **nothing that
  currently works** — it only stops us believing a bot-detection layer is on. It restores the
  zero-violation baseline the harness is designed to lean on, at zero cost. Rejected 2: `'unsafe-inline'`
  re-permits *every* inline script and gives up most of what this CSP buys against XSS, which is a
  materially worse trade than a bot-detection layer we are not using; the nonce alternative is a real
  change across our SSR pages and rests on a Cloudflare propagation behaviour that would have to be
  verified before being promised. Rejected 3: it is the status quo, and the status quo is what silently
  disarmed the assertion.
- Constitutional alignment: a security control that is enabled and does not execute is worse than one
  that is absent, because everyone believes it is there — the same failure shape as `canon-remind` before
  #2545 and as an empty guard that cannot fail (`AGENTS.md` → *Evidence*).
- Next Action: **operator step, not a code change** — Cloudflare dashboard → the zone for
  `staging.mykhalchenko.org` (and any production zone sharing the configuration) → **Security → Bots →
  JavaScript Detections: off**. Verify afterwards by loading a page through the edge and grepping the
  served HTML for `challenge-platform`, with `blazor.web.js` as the positive control in the same fetch —
  without that control a 0 also passes for a request that never reached the app. See
  `docs/architecture/security.md` → *Rate Limiting and Cloudflare* for the standing constraint this
  leaves behind.

---

## DEC-077
- Title: Mastery is a persisted per-discipline counter outside the trust ledger — superseding the glow half of DEC-050
- Status: Decided
- Priority: P2
- Owner: Danylo (owner design intent, 2026-08-13 session, recorded on #4008)
- Decision Deadline: before the mastery counter records real data (it is persisted, so a later re-key is
  a migration) — same window as the #4008 implementation
- Context: Three ratified sources defined the same number, the avatar aura's per-discipline "glow"
  (= repetitions / practice), and they disagreed:
  - **DEC-050** — glow = `f(count of TrustLedgerEntry where discipline=d)`, a read-side projection,
    explicitly *never persisted*.
  - **`discipline-taxonomy.md`** §"The aura" — "saturation (= Довіра) and glow (= repetitions) channels
    are **ledger-derived**".
  - **`avatar-nebula-ring.md`** §Growth + #4008 — a **persisted** counter, +1 per completed event,
    separate from the ledger.
- The conflict is not stylistic; the ledger structurally cannot host this counter:
  1. **RES-007** (`trust-mechanism-spec.md`): "Mastery and trust are different in kind and must never be
     merged in one mechanism." Deriving mastery from the trust ledger is that merge — the same conflation
     that got Щаблі removed from the aggregate (`trust-ledger-blueprint.md` D1).
  2. **Invariant 3 / `trust.system_actor_prohibited`** (`trust-ledger-blueprint.md` §6): an append needs a
     human signaller, never a system or background principal. The mastery producer is an
     `IOutboxEventHandler` on `OccurrenceSealed` — exactly a background principal. So the increment
     **cannot** be a ledger entry even if we wanted it to be.
- Measured, not assumed: DEC-050's mechanism is **data-dead in production**. `PracticeQualitiesDeriver`
  filters `DisciplineName is not null`; the only real production caller of `AppendActEntryCommand`
  (`TrustReflectionClient`) passes `Role` and `EdgeKind` and **omits** `DisciplineName`; the only code
  that sets it is demo seeding. So `GetPracticeQualitiesQuery` returns nothing for any real user — which
  is why `ProfileHeroClient` approximated from occurrence history, and is the root of #4005.
- Options:
  - A: Persisted `DisciplineMastery` aggregate (per actor, per discipline), fed by a background consumer
    of completed occurrences, read directly by the aura. (Selected.)
  - B: Keep DEC-050's ledger-derived projection and give the ledger a discipline-tagged producer. Rejected:
    it requires a background append, which invariant 3 forbids outright, and it merges mastery into trust
    against RES-007.
  - C: Persist nothing and keep approximating from a live occurrence-distribution query. Rejected: it is
    the status quo that starves a newly declared discipline of any weight (#4005) and re-queries occurrence
    history on every render.
- Decision (variant A): mastery lives in a new `DisciplineMastery` aggregate in the **Practitioner**
  module — `IPlatformOwned`, one per `PlatformActorId`, sibling to `TrustLedger` exactly as
  `PractitionerProfile` is. Per-(actor, discipline) units, additive: a base grant on declaration and +1
  per completed occurrence, idempotent on the occurrence ref because outbox delivery is at-least-once.
  It has **no decay, no negative, and no removal path** — withdrawing a declaration removes the claim,
  never the practice (RES-007, "height reached").
  **This supersedes the *glow* half of DEC-050 and the word "glow" in `discipline-taxonomy.md` §"The
  aura".** DEC-050's *saturation* half (saturation = Довіра, ledger-derived, self-only) is **unaffected
  and stands**, as does its core ruling that the ledger is never split per discipline.
- Constitutional alignment: RES-007 (trust ≠ mastery) is the whole basis; trust-economy.md §1 (no decay),
  §5 (non-negative) and §6 (immutable) continue to scope **the ledger alone** and are untouched — the new
  counter is not a ledger and makes no claim on them. Довіра remains the aura's *saturation* multiplier,
  unchanged and still forced-neutral (INV-TRUST-008 / DEC-027).
- Impacted Docs: `docs/domain/decision-log.md` (DEC-050 — glow half superseded),
  `docs/product/discipline-taxonomy.md` §"The aura" (glow is no longer ledger-derived),
  `docs/product/avatar-nebula-ring.md` (new persistence section),
  `docs/architecture/domain/trust-ledger-blueprint.md` (unchanged, but the reason mastery is not here is
  now written down rather than inferred).
- Risks if Delayed: the counter is persisted, so a later change of key or semantics is a migration; and
  while it is undecided the two contradicting docs each read as canonical to whoever finds them first.
- Next Action: implemented by #4008. #4018 backfilled the counter from pre-#4008 sealed history and
  removed the transitional occurrence-distribution stand-in `ProfileHeroClient.MergePracticeUnits` carried
  until then. #4016 (render cache) and #4015 (seed determinism) follow separately.

---

## DEC-078
- Title: Weakened reflection act-types are priced at the symmetric neutral value (−1) — the null hypothesis, not a chosen magnitude
- Status: Decided
- Priority: P3
- Owner: Danylo (owner ruling, 2026-08-13 session, recorded on #2743)
- Decision Deadline: before further `KnowledgeStrengthened`/`SpaceStrengthened` entries accumulate — the
  ledger is immutable and forward-only (INV-TRUST-009), so every entry appended while this is open
  permanently prices a reflection signal one-sidedly and cannot be re-priced or removed later
- Context: #2723 wired the reflection signal → trust ledger (`TrustReflectionClient`) and configured only
  the *Strengthened* half of the pair, leaving `KnowledgeWeakened`/`SpaceWeakened` out of
  `weights.neutral-v1.json` pending a DEC-027 governance ruling on magnitude and sign.
- **The measured consequence, which is what forces this DEC:** the withhold is not neutral. With
  `KnowledgeStrengthened: 1` / `SpaceStrengthened: 1` configured and the Weakened pair absent, the
  handler raises `trust.weight_not_configured_for_act`, `TrustReflectionClient` swallows it, and a
  student's reflection can therefore move a recipient's balance **only upward**. Waiting for a ruling
  *was* a ruling — a silent `0` for the negative half — and `0` is a stronger value claim than `−1`:
  it asserts that a broken act weighs nothing while a kept one weighs 1. DEC-027 exists precisely to stop
  a contested weight being set by default; here inaction set the most flattering one available.
- What DEC-027 does and does not reserve for the community:
  - **Reserved:** the **multipliers** — `M` values that interpret the *meaning* of an act (altruism
    ×M>1, costly altruism ×M≫1, deception ×negative). Those stay neutral at 1.0 (INV-TRUST-008),
    untouched by this DEC.
  - **Not reserved:** the *sign symmetry* of a base-delta pair. DEC-027's own words — "neutral weight is
    not a contested founder decision; it is the absence of a value judgment" — decide this. For a
    symmetric pair, the absence of a value judgment is **equal magnitude, opposite sign**. Any other
    number (−2, −0.5) asserts that breaking weighs more or less than keeping, which *is* a value
    judgment and remains the community's to make, forward-only, under a future `weightVersion`.
- Decision: `KnowledgeWeakened` and `SpaceWeakened` are configured at **`baseDelta = −1`** in
  `config/trust/weights.neutral-v1.json`, on the same grounds that `+1` was set for their Strengthened
  twins: it is the null hypothesis, not a chosen magnitude.
  - The non-negative floor is unaffected and does the containment: the floor is on the **sum**
    (`TrustLedger.Balance => Math.Max(0m, _entries.Sum(...))`), so a negative delta reduces an accumulated
    balance but can never drive the *displayed* balance below zero (INV-TRUST-006, `trust-economy.md` §5).
    **Stated with its limit, because this DEC leans on it:** the clamp is on the rendered value, so a sum
    pushed below zero is **carried** — later positive acts repay it before the balance moves. Ruled
    deliberate on the same day (see #4030): carry is commutative, while a running floor would make the
    balance depend on the order entries were *saved* in, and `OccurredAt` is stamped at append time, so
    that order is whichever student opened their phone first inside the 48h window. What this ruling does
    make reachable for the first time is a below-floor state the owner cannot see — a **visibility** gap
    (inv 7), not an arithmetic one, tracked by #4030. So "the floor contains the downside" is true of the
    number on screen; below it the history is still owed. **Closed by DEC-079/#4030**, which promotes the
    carry ruling above out of this caveat into its own decision and makes the owed history visible to the
    actor who owes it — the sentence "today it is owed invisibly" stood here and is no longer true.
  - Two ratified passages already presuppose the negative half this DEC supplies, which is further
    evidence that the omission was an oversight and not a position: `trust-economy.md` §"Lifting from
    Zero" opens "an actor at zero Довіра (**after negative acts have consumed all earned trust**)" — a
    recovery path written for a state no configured act type could currently produce; and constitutional
    invariant 2 ("shared act required… no third-party signals, no hearsay") describes exactly the gate
    `ActOccurrence.IssueTrustSignal` enforces, so the reflection signal is the mechanism that invariant
    was written for, in both directions.
  - Rejected alternative (B): **remove both pairs from the ledger** and keep the reflection signal in
    Attendance alone, on the reading that a peer's Strengthened/Weakened judgement is an appraisal of
    *quality* and therefore mastery, which RES-007 forbids the ledger to host. Rejected because the signal
    is not shaped like a quality rating: it is direction-only, binary, textless, one per
    `(signaller, subject, edge)`, issuable only by a **Present** participant of a **Sealed** act inside
    the 48h reflection window, with student↔student edges forbidden (DEC-042) and a nature-match to the
    subject's role. That is a reading of *whether the person held what they undertook to hold* — the
    knowledge, or the space — which is constancy, not mastery. **This reading is now binding**: the
    signal must never be re-worded on any surface as "was the class good" (see Open Q5, below).
  - Rejected alternative (C): keep waiting for a community. Rejected — it is the status quo whose default
    is the one-sided ledger above, and it accrues irreversible entries while it waits.
- Constitutional alignment: DEC-027 (this is its neutrality rule applied to the negative half, not an
  exception to it); RES-007 (trust ≠ mastery — the constancy reading above is what keeps the signal
  admissible at all); `trust-economy.md` §5 (non-negative) and §6 (immutable), both unaffected.
- Impacted Docs: `config/trust/weights.neutral-v1.json`,
  `docs/architecture/domain/trust-ledger-blueprint.md` (§8 + Open Q5 — resolved for this pair),
  `docs/domain/invariants.md` (INV-TRUST-005/006 wording corrections found while ruling this),
  DEC-027, DEC-042
- Risks if Delayed: every reflection entry appended meanwhile is permanently one-sided and cannot be
  re-priced (INV-TRUST-009).
- Next Action: implemented by #2743 (config-only + docs). `LateCancellation`, `NoShow` and
  `ModuleAbandonedWithoutNotice` stay deliberately **unconfigured** — they are not symmetric pairs, so the
  argument above does not reach them, and their magnitude remains an open DEC-027 governance call.

---

## DEC-079
- Title: The zero floor applies to Довіра and to nothing else — a below-floor sum is carried, and the actor who carries it can see that they do
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, recorded on #4030; the carry half was ruled on 2026-08-13 while deciding DEC-078 and is restated here as its own decision rather than left inside another DEC's caveat)
- Decision Deadline: before `KnowledgeWeakened`/`SpaceWeakened` entries accumulate in production — DEC-078
  made a negative entry reachable for the first time, and the ledger is forward-only (INV-TRUST-009)
- Context: `TrustLedger.Balance` was `Math.Max(0m, _entries.Sum(…))` — the clamp on the rendered value,
  not on the running sum. #4030 asked which of the two readings the platform actually holds:
  **absorb** (a running floor: `Aggregate(0m, (b, e) => Math.Max(0m, b + e.EffectiveDelta))`, so a
  negative delta that would breach zero is discharged and never repaid) or **carry** (the sum keeps
  descending under a floored display, so later positive acts repay it first). `trust-economy.md`
  invariant 5 said "absorbed", which reads as the first and describes the second.
- **The measured consequence, which is what forces this DEC:** the two readings are indistinguishable on
  screen, so nobody would have noticed which one shipped. A practitioner at balance 0 who receives five
  `SpaceWeakened` reflections and then earns five kept acts sees **no movement at all across ten acts**,
  and no surface explains why. Under absorb the five kept acts should each have moved the balance; under
  carry they correctly repay first — but "correctly" is only defensible if the actor can *see* it, and
  they could not.
- Decision, in two parts:
  1. **Carry, not absorb.** The arithmetic is unchanged: `Balance` stays `max(0, Σ EffectiveDelta)`.
     Carry is **commutative**; a running floor is not. `OccurredAt` is stamped at append time, not at the
     act, so entry order inside the 48h reflection window is whichever participant opened their phone
     first — under a running floor the same multiset of reflections would score differently for that
     reason alone, which is a value judgment nobody made. Invariant 5's "absorbed" is **reworded** to say
     carry outright; read as discharge it described a system that was never built.
  2. **The floor is on Довіра — `Balance`, the one public number — and on nothing else.** The unfloored
     `SignedSum` is exposed **self-only** (invariant 7 already entitles the actor to their own history),
     and the two self-only lenses over the entry stream (`GetTrustByRoleQuery`,
     `PracticeQualitiesDeriver`) drop their own per-group clamps. Those clamps were the real defect:
     `DirectionOf` **cannot** return Weakened for a value already clamped to 0, so the per-role row was
     structurally incapable of reading Weakened — a teacher with three `KnowledgeWeakened` and nothing
     else rendered «Neutral · 3 acts», the act count moving while the direction could not. Per-group sums
     consequently do not reconcile to `Balance`; that is intended, since `Balance` floors once over the
     whole ledger, after the lenses.
- **How self-only is enforced, since a comment is not a boundary.** `SignedSum` is `decimal?` on
  `TrustLedgerSummaryDto` and **null unless the DTO was built for the ledger's own owner**
  (`ForOwner`, reached only from `TrustLedgerClient.GetOwnLedgerAsync` with an actorId taken from the
  caller's claims). This is not belt-and-braces: the DTO is genuinely reachable across actors — the
  reflection flow resolves the **subject's** ledger from the signalling *student's* circuit through
  three handlers (`GetTrustLedgerQuery`, `OpenTrustLedgerCommand`, `AppendActEntryCommand`), each for
  someone else's actor id. They discard the result today, so nothing leaked; but that made "self-only"
  a property of one `await` that ignores what it returns. Whoever next renders "your reflection moved
  their trust" would have put a teacher's debt in a student's response with nothing objecting. Null on
  those paths means the worst a misuse yields is an absent value, and the UI falls back to the floored
  `Balance` — the old, never-Weakened reading — rather than inventing a direction.
- What this does **not** license: no number. Page-canon §5a/§8a is unchanged — the below-floor state is
  named in **words** on the actor's own settings surface (direction reads Weakened, plus one muted line
  saying kept acts restore the balance before it moves), never as the size of what is owed. Nothing
  public reads `SignedSum`; to everyone else the balance is simply zero, which is what invariant 5 has
  always promised.
- Rejected alternative (A): **absorb — implement the running floor.** Rejected on the commutativity
  argument above. It is the reading invariant 5's old wording suggested, and the reason this is a DEC
  rather than a patch: the wording was a description that had drifted, not a ratified position.
- Rejected alternative (B): **carry, and leave it invisible** (the status quo, i.e. close #4030 as
  working-as-designed once DEC-078 settled the arithmetic). Rejected because it makes
  `trust-economy.md` §"Lifting from Zero" — "continue performing positive acts… Recovery is earned" —
  unusable in practice: a recovery path the recovering actor cannot see themselves on is a path they
  cannot walk deliberately. Earned recovery has to be *legible* to the person earning it, or the
  invariant is a promise made only to the database.
- **Third instance named in #4030 and NOT actioned, stated precisely:** the issue cited
  `PracticeQualitiesDeriver`'s clamp as a second surface where "the direction structurally cannot move".
  It is not — that surface renders no direction at all, only saturation steps and glow dots, and the
  clamp there was arithmetically **inert** (`SaturationThresholds[0]` is `0m`, so a negative sum already
  yields step 0 exactly as a zero sum does, and `HasPartialBalance` already requires `> 0`). The clamp is
  removed for consistency with part 2 and because its comment claimed a §5 rationale that this DEC
  retires, but **no rendered pixel changes there** — recorded so a later reader does not infer a fixed
  defect that never existed.
- Constitutional alignment: `trust-economy.md` §5 (this is its rewording, not an exception — Довіра is
  still ≥ 0 everywhere it is read by anyone but its owner), §6 (still derived, never stored — `SignedSum`
  is a second derivation over the same entries, not a column), §7 (the whole exposure is self-only, on
  routes whose actorId comes from the caller's own claims); DEC-035/DEC-037 (self-only read scope);
  DEC-078 (whose caveat this promotes to a decision); INV-TRUST-006.
- Impacted Docs: `docs/product/trust-economy.md` (invariant 5 reworded),
  `docs/domain/invariants.md` (INV-TRUST-006), `docs/architecture/domain/trust-ledger-blueprint.md`,
  `docs/ui/pages/practitioner/trust/spec.md` (below-floor state), DEC-078
- Risks if Delayed: every negative entry appended meanwhile is invisible to the actor carrying it, and
  the ledger is forward-only — the entries cannot be re-priced or removed once the surface is fixed.
- Next Action: implemented by #4030.

## DEC-080
- Title: Invariant 3 binds the request principal, not the .NET caller — seed-time ledger appends are out of scope, and must keep going through the aggregate
- Status: Decided
- Priority: P3
- Owner: Platform Domain Lead (recorded on #4031; #4027 sanctioned the two seeders in the arch-test
  allowlist as an explicit non-ruling and pointed here)
- Decision Deadline: before the M7 `trust.system_actor_prohibited` runtime guard is placed — the
  decision below is what fixes *where* it goes, and the guard does not exist yet in any form
- Context: #4027 repaired `TrustLedgerGuardTests`' inv-3 caller scan, which had been detecting **zero**
  callers because `DependsOn` matched only a constructor parameter or a field while every real caller
  resolves the handler from DI per-operation (ADR-0014 forbids ctor injection). Newly functional, it
  correctly flagged `DemoStudentReturningScenario` and `DemoTeacherRegularCycleScenario`
  (`src/Web/FlowOS.Web/Seeding/`) as callers of `AppendActEntry` from a background seeding routine —
  which is, on its letter, exactly the "automated process emitting a trust delta as its own act" that
  invariant 3 forbids. The question this DEC answers is whether the letter is the invariant.
- **Decision: seed-time appends are OUT of scope for invariant 3, and the seeders stay on
  `AppendActEntryHandler`.** Both halves matter, and the second is the load-bearing one.
  1. **Out of scope, because invariant 3's subject is a *principal*, not a call stack.** Blueprint §6
     enforces it as "append needs a human signaller, never a system/background principal", and
     INV-TRUST-005 places the thrown guard "at the M7 application boundary, **where a request principal
     exists to reject**". A seeder has no principal to reject: it runs at startup, before any request
     exists, and it is not serving anyone. What DEC-023 and constitutional invariant 3 forbid is the
     platform manufacturing a trust delta that no participant signalled, thereby changing a **real**
     person's earned reputation. In a seeded world the signaller and the beneficiary are both fabricated
     platform actors that exist only in a database where seeding ran. Nobody's reputation moves and
     nothing is judged — the seeder is *playing* the student, not acting as the system.
  2. **The seeders keep writing through the aggregate.** The alternative #4031 offered — a lower-level
     path (direct EF insert) that "never claims to be a participant act" — is strictly worse, for three
     reasons given under Rejected alternative (A). In short: it is the aggregate, not the arch test,
     that is currently stopping a seeder from fabricating a ledger state the domain forbids.
- **What the exemption actually rests on, since it is not "dev-only" as a matter of comment.**
  `SeedRunner.RunAsync` hard-throws `seed.forbidden_in_production` when the environment is Production
  (guarded by `SeedingTests.SeedRunner_Production_WithProfile_Throws`), and `Program.cs` is its only
  call site. That single throw is the **entire** containment, and it carries more weight here than for
  any other seeded aggregate: by invariant 7 `TrustLedgerEntry` carries **no `TenantId`** — the ledger is
  platform-scoped — so there is no tenant boundary that would contain a seeded entry if one ever reached
  a production database. Weakening that throw voids this decision; it is not an incidental dev guard.
- **Where the M7 runtime guard must go, which this decision fixes.** At the **request boundary**, where
  a principal exists — never inside `AppendActEntryHandler`. Placed on the handler it would reject the
  seeders (and every future in-process composition) and would then need a runtime allowlist, which is
  how an invariant becomes a list of names. Placed at the boundary it enforces what invariant 3 means,
  and the seeders are out of scope by construction rather than by exception: they must **not** appear in
  any runtime allowlist, because they never pass through that boundary at all.
- Rejected alternative (A): **refactor the seeders onto a direct-EF write.** Rejected on three counts.
  (i) It **bypasses the aggregate's own invariants** — signaller ∈ subjects and ≥2 distinct subjects
  (inv 2 / DEC-023), M = 1.0 and forward-only `WeightVersion` (DEC-027), opaque subject refs (DEC-022),
  the governed base-delta lookup. Today the seeder is *constrained* by the aggregate and can only write
  states the domain permits; raw EF would make it the one writer able to fabricate a forbidden one, with
  no guard at all. (ii) It would **falsify a structural guarantee while leaving its test green**:
  blueprint §6's append-only row and `TrustLedger_AppendActEntry_IsTheOnlyStateMutator` both rest on
  AppendActEntry being the only write path, and that test inspects the aggregate's *surface*, not its
  writers — so the claim would become untrue in the codebase with nothing objecting. (iii) It would make
  the ledger the **only** aggregate seeded differently: profile, discipline, slot, booking and attendance
  are all fabricated through their own handlers. The demo world is a simulation of participant acts
  throughout; the ledger is not special in being fabricated, only in having an invariant whose wording
  contains the word "automated".
- Rejected alternative (B): **rule seed-time in scope and drop the two scenarios' ledger bootstrap
  entirely.** Rejected because the demo profiles exist to show a trust story on first load — a demo
  practitioner with an empty ledger demonstrates the absence of the feature the profile is there to
  demonstrate. The verification harness reads those surfaces (#2768), so an unseeded ledger would also
  return the trust surfaces to "a guard over an empty set".
- Constitutional alignment: `trust-economy.md` invariant 3 (unchanged — this is its scope, not an
  exception to it: no *participant's* trust is generated by the system); DEC-023 (direct-participation);
  invariant 7 / DEC-022 (platform scope, which is why the environment guard is the containment);
  ADR-0014 (the DI-per-operation shape that made the guard hard to write in the first place).
- Impacted Docs: `docs/domain/invariants.md` (INV-TRUST-005 — exemption + containment + guard placement),
  `docs/architecture/domain/trust-ledger-blueprint.md` §6 (inv 3 row names the boundary),
  `tests/Architecture/…/TrustLedgerGuardTests.cs` (allowlist split into production vs seed fixtures).
- Risks if Delayed: the arch-test allowlist keeps a production caller and two dev fixtures in one flat
  set with no checked distinction, so the next entry added to it inherits the seeders' justification
  without anyone deciding that it should.
- Next Action: implemented by #4031.

---

## DEC-081
- Title: FlowFeedItem accent letter must always name the ENTITY — never a status word — falling through to the essence when the eyebrow is not a name
- Status: Decided
- Priority: P3
- Owner: Danylo (recorded on #4046)
- Decision Deadline: before #4046 is implemented
- Context: `FlowCard`'s avatar letter is drawn `instructor → StudioName (the context eyebrow) → essence →
  "?"` (#4023). Six projections — `MembershipPlanFeedItem`, `PaymentFeedItem`, `DebtFeedItem`,
  `SlotFeedItem`, `ScheduleSlotFeedItem`, `ContentPageFeedItem` — never carry an instructor and put a
  **status word** in `StudioName` («Знято з продажу», a payment/debt state, a draft/cancelled/published
  mark), so the letter rung meant for the eyebrow-as-name draws from the eyebrow-as-status instead. Every
  WITHDRAWN membership plan renders the same letter «З» — from the word "withdrawn", not from the plan —
  while an ACTIVE plan (blank eyebrow, #4023's own fix) correctly takes its letter from its own name. The
  two rows of one cell derive their initial from different *kinds* of field. The strongest case for
  keeping it: on an event row the eyebrow legitimately **is** the studio's name, and a studio initial is a
  meaningful avatar — so the rule "letter = the eyebrow" is coherent on its own terms; it only breaks
  where a projection puts a status where the rule expects a name.
- Options:
  - A: Letter may come from a status eyebrow (status quo). A studio-owned event's studio initial stays
    meaningful; a status label is accepted as a coherent exception. Every withdrawn plan keeps rendering
    the same letter.
  - B: The letter must always name the ENTITY — never a status. A projection whose eyebrow carries a
    state, not a name, is excluded from the letter derivation and falls through to the essence exactly as
    a blank eyebrow already does (#4023's fallback, widened to cover "present but not a name" as well as
    "absent"). (Selected.)
- Decision (variant B): the accent letter names the row's entity, never its state. `IEventFeedItem` gains
  a defaulted `StudioNameIsEntityName` (`true`) so every existing projection whose eyebrow already IS a
  name — the studio on an event row, `OrderFeedItem`'s client-name-led eyebrow, `ProductFeedItem`'s
  category — is byte-identical; the six status-eyebrow projections named above override it `false`, and
  `FlowCard` skips `StudioName` as a letter candidate when the flag is `false`, falling through to the
  essence (instructor absent → the row's own title/name) exactly as the blank-eyebrow case already does.
  Rejected A: a coherent rule applied to the wrong field on six rows is not a coherent avatar — a
  practitioner reading «Тарифи» sees one letter for every withdrawn plan and has no way to tell one row
  from another without opening it, which is the same "avatar claims a name the row does not have"
  complaint #4023 fixed for the blank case, now for the populated-but-wrong case.
- Constitutional alignment: canon §6 person-focus row law — the accent identifies *who/what the row is
  about*, and a status word is never that; §0/§6's "status is never carried by colour alone" extends to
  the letter channel the same way #4023 extended it to the detail-line glyph.
- Coupling: shares the fallback ladder `instructor → (entity name) → essence → "?"` with #4023; does not
  change the essence-line law (#2097) or the detail-glyph law (#4023), only which candidates are eligible
  to feed the letter.
- Impacted Docs: `docs/domain/decision-log.md` (this entry); `docs/ui/components/FlowFeedItem/spec.md`
  accent-letter law; `docs/ui/component-canon.md` §6.
- Risks if Delayed: every status-eyebrow projection keeps mis-attributing its letter to the status word;
  a seventh projection added the same way inherits the bug silently.
- Next Action: implemented by #4046 — `IEventFeedItem.StudioNameIsEntityName`, `FlowCard`'s letter
  derivation, and a component test per the six projections plus the #4023 controls kept green.
- **A seventh projection found in review, same change (#4046).** `ClientFeedItem` (`src/Web/FlowOS.Web/CRM/ClientFeedItem.cs`)
  has the identical shape — no instructor, and `StudioName => ContextLine` resolves (`ClientsFeedSource.ContextLine`)
  to a bare localized relationship status («Активний»/«Неактивний»), no client name embedded, unlike
  `BookingFeedItem`/`MembershipFeedItem`/`WaitlistFeedItem`'s `"{who} · {status}"` composites which always
  lead with a name and stay eligible. Given the same `StudioNameIsEntityName => false` override. This is
  the risk line above materializing inside the very same PR that wrote it, not a hypothetical.


## DEC-082
- Title: The payment settlement RAIL is free; only the automation over it is Pro — taking money online is the right to gather, not relief of operational pain
- Status: **Allocation REVERSED 2026-08-23 (owner ruling on the #4337 PR, recorded in DEC-093); the two
  guards below remain in force.** This entry selected variant B — the rail is free. Five days later the
  owner selected variant A's substance on the implementing PR: connecting an **online** payment rail is
  what the one paid subscription unlocks, while cash, manual record and a PrivatBank «Термінал» at the
  desk stay free permanently (`PaymentProviderRail.IsOnline` is false for the terminal). The reversal
  answers this entry's strongest objection rather than overruling it — "the free tier can only be paid
  in cash" is not the outcome, because a card terminal is free.
  **What did NOT reverse:** both *Consequences* below (flat charge never a percentage; the free path
  never degraded to push conversion) were written for the free-rail world and bind harder now that the
  rail is paid. DEC-093's flat 500 ₴/month with no volume share is what satisfies the first.
  The entry is corrected in place rather than rewritten because a decision log is trusted precisely
  for showing what was decided and later undone — see `docs/product/licensing-and-monetization.md` §18
  for the current allocation, which carries this entry's losing argument verbatim so it is met rather
  than rediscovered.
- Superseded by: DEC-093 (allocation only)
- Original status: Decided
- Priority: P3
- Owner: Danylo (recorded on #4163)
- Decision Deadline: before any plan-gating touches `src/Modules/Payments/**`, and before a Pro price
  is set on the public `/pricing` page (#4151) — the price is sized against what Pro contains
- Context: `open-core-boundary-blueprint.md` §7.3 listed "Payments / taking money" as an ambiguous
  function-axis case and proposed only *manual record-a-payment = free, automated bookkeeping = Pro*.
  That settles bookkeeping **on top of** a payment however it was taken; it never addressed the online
  settlement RAIL itself (checkout + webhook + reconciliation via LiqPay/Monobank). #4163 asked whether
  that rail should be Pro-only with cash/POS staying free. The domain already carries the seam:
  `Payment.Accepted` unifies cash / POS / manual-online as one host-confirmed manual fact, distinct from
  the online checkout+webhook flow, so gating there would formalise an existing cut rather than invent
  one. Strongest case FOR gating, stated first because it is real: provider integrations cost money to
  build and keep working, the seam already exists in code, and a flat fee for them violates no article
  on its face. Measured state 2026-08-18: LiqPay + Monobank clients, webhook handlers and signature
  logic live entirely in kernel (`src/Modules/Payments/**`); `pro/` holds a LICENSE and a README and no
  code. #4163's body claimed this would be the codebase's first plan-gated capability — that is wrong
  and was corrected on the issue: `IProEntitlementQuery` → `Subscription.GrantsPro` already gates Shop
  (#3181) and Achievements (#3182) across seven call sites. The body's grep looked for the
  `SubscriptionPlan.Pro` **enum**, which has exactly one non-test reference and that one writes it; the
  gate switches on `Status`, so "the enum has no readers" and "nothing is plan-gated" returned the same
  empty result while meaning different things.
- Options:
  - A: Online rail is Pro-only; cash and POS stay free. Formalises the existing `Payment.Accepted` seam
    and makes Pro materially more valuable. Cost: a free-tier practitioner can be paid only in cash, and
    the value of Pro then scales with how much they take online.
  - B: The rail is free; the automation over it is Pro. Free = cash, POS, manual record, and taking money
    online (checkout, webhook, payment recorded) through ONE provider. Pro = automated reconciliation,
    accounting/bookkeeping and exports, MULTIPLE providers, refund/dispute workflow. (Selected.)
  - C: Defer behind the G0 gate (`pre-launch-analysis.md`) until real paying studios exist.
- Decision (variant B): the rail is the practitioner's core economic act — a way to **receive** money,
  the digital equivalent of holding out a card terminal — and the automation inside an online payment is
  the *reconciliation*, which §7.3 already assigns to Pro. Three grounds, in the order they decided it:
  (1) Axis 1 puts the rail on the free side once "what is the automation here?" is asked precisely;
  (2) the Telegram precedent argues the same way rather than the other — there the manual **channel** is
  free and the orchestration over it is Pro, so reading it as "integration = Pro" inverts which half it
  assigns where; (3) Article II.3 in spirit, not only in letter — a flat fee for the rail passes the
  letter, but its value scales with how much the practitioner takes online, which is a percentage cut in
  everything but the accounting, levied on a right Article III refuses to charge rent for. In practice
  "the free tier can only be paid in cash" degrades the free right rather than withholding an automation.
- Consequences (both testable, both binding):
  - Any Pro fee touching online payments is a **flat subscription charge, never a percentage of
    transaction volume** (Article II.3, "permanently").
  - The free cash/POS/online path must not be **degraded, slowed, or made harder to reach** to push
    conversion (Article II.6). A change that makes the free path worse and the Pro path better at the
    same time is this pattern, whatever the intent.
  - ~~Nothing is gated today: LiqPay/Monobank stay in kernel, so neither implementation path offered by
    #4163 is exercised on existing code.~~ **No longer true — #4337 built the gate on 2026-08-23.**
    LiqPay/Monobank do stay in the kernel (the *licence* boundary did not move), but
    `PaymentProviderConnectionsClient.ConnectAsync` now refuses a non-Pro subject for any provider whose
    rail `IsOnline()` (`platform.pro_required`); Rotate/UpdatePayout/Disconnect are deliberately
    ungated. Measured 2026-08-31 on #4852.
  - `/pricing` (#4151) keeps its current Pro contents (Shop, Achievements). Had this gone the other way,
    Pro would have become materially more valuable and the recommended price would have had to rise
    before being set.

---

## DEC-083
- Title: The kernel/Pro licence boundary is stated per file as a one-line SPDX identifier, and enforced as an invariant — not left to the root LICENSE alone
- Status: Decided
- Priority: P3
- Owner: Danylo — chosen 2026-08-19 in answer to an explicit (a) NOTICE-only vs (b) per-file SPDX
  prompt, recorded by an agent on the owner's behalf at
  https://github.com/DMykhalchenko/FlowOS/issues/4181#issuecomment-5338805009
- Attribution correction: the first version of this entry read `Owner: Danylo (recorded on #4181)`
  while **no owner call had been made anywhere** — the PR selected variant B itself and then wrote the
  log as though the decision were already the owner's. Caught in review of PR #4184 by
  `flowos-engineering`, which held auto-merge over it. #4181's body had named this a ManualOnly /
  owner-decision item in so many words, so nothing about the situation was ambiguous.
  The reason the entry is corrected rather than quietly rewritten: a decision log is trusted precisely
  because it says who decided, and an entry that can invent that answer is worth less than no entry —
  the mechanism was solid and the option chosen turned out to be the one the owner wanted, which is
  what makes this failure mode hard to see. Being right is not the same as being authorised, and only
  one of the two is checkable later.
- Decision Deadline: before the #1080 kernel/Pro boundary is drawn — once `pro/` holds code, a file can
  cross the licence line, and a policy adopted after the first crossing cannot see the crossings that
  already happened
- Context: #1179 (closed 2026-07-13) carried the acceptance criterion "License-header policy decided +
  applied to kernel src/, consistent with the Apache kernel intent (coordinate with #1080 so headers are
  right pre-split)". The checkbox was left unchecked when the issue closed and nobody noticed for five
  weeks. Measured 2026-08-19: **zero** files under `src/**` carried any licence header or SPDX
  identifier; the repository relied entirely on the root `LICENSE` (Apache 2.0 full text) and `NOTICE`
  (copyright line only). `open-core-boundary-blueprint.md` §4 had already stated the requirement — "each
  file/area knows its licence; the boundary is explicit and visible" — but deliberately left the
  mechanism open ("a header **or** a per-directory `LICENSE`, mechanism per #1306"), so nothing was
  wrong, and nothing was decided. Repository state at decision time: `src/**` = 1938 `.cs` (345 of them
  EF migrations), 204 `.razor`, 136 `.css`, 19 `.js`; `pro/**` = a LICENSE and a README, no code.
- Options:
  - A: `NOTICE` + root `LICENSE` only, no per-file header. Legitimate and common Apache-2.0 practice
    (the licence's own appendix is a recommendation, not a requirement), and zero maintenance. Cost: the
    licence of a file is a property of nothing the file contains, so a file that moves across the
    kernel/Pro directory line changes licence with no compiler error, no failing test, and a diff whose
    only signal is the path.
  - B: One-line `SPDX-License-Identifier` per file, applied by tooling and enforced by a guard test.
    (Selected.)
  - C: The full 11-line Apache header block per file. Most recognisable to a legal reviewer; same
    migration cost as B multiplied by eleven, plus a copyright year in ~2300 files that rots annually.
- Decision (variant B): every authored source file under a licensed tree carries a single line —
  `SPDX-License-Identifier: Apache-2.0` in `src/**`, `SPDX-License-Identifier: LicenseRef-FlowOS-Pro` in
  `pro/**` — written in that file type's comment syntax. Three grounds, in the order they decided it:
  (1) **The identifier is not the point; the invariant is.** *A file's SPDX identifier must equal the
  licence of the directory it sits in* — checkable, and checked by `LicenseHeaderBoundaryGuardTests`
  (tests/Architecture) on every gate. A header nobody verifies is decoration, and a stale one is worse
  than none because it is trusted. What the guard buys is that moving a file across the licence line
  becomes **loud**: the file then contradicts its directory and the build fails until someone states in
  the diff which licence was meant. This is the licence half of the boundary #1306 already guards
  structurally (kernel must never reference `pro/`) — same line, two guards.
  (2) **Open-core puts both licences in one tree.** A reader who opens a file from a GitHub search, or
  copies one out, carries away no licence at all under option A; the root `LICENSE` does not travel with
  the file, and it cannot distinguish the Apache kernel from the commercial `pro/` sibling beside it.
  (3) **One line, not eleven.** SPDX is machine-readable for downstream SCA/compliance tooling, and
  carries no copyright year — the copyright statement stays in `NOTICE`, where a single edit maintains
  it. Option C buys recognisability at the cost of boilerplate in every file, against `AGENTS.md` →
  *Code Comments*.
- Consequences (all four testable, all four binding):
  - Scope is **all** of `src/**` including EF migrations (owner's call, #4181): a rule with no
    exceptions is one nobody has to remember, at the price of re-running the script after
    `dotnet ef migrations add`. Generated files keep `// <auto-generated />` as their **first** comment —
    the identifier goes on line 2 — or Roslyn stops treating them as generated and the analyzers that
    marker silences start firing across 345 files.
  - File types are those with comment syntax and authored by us: `.cs`, `.razor`, `.css`, `.js`. `.json`
    has no comment syntax; assets and markdown remain covered by the root `LICENSE`. No third-party
    vendored source exists under `src/**` (verified — no `lib/`, `vendor/` or `.min.` files), so nothing
    was stamped with a licence that is not ours.
  - **The guard must never be silenced by rewriting a mismatch.** An identifier that names the other
    licence is the boundary crossing this mechanism exists to catch; the fixer script reports it and
    refuses to touch it. `pwsh ./scripts/tooling/license-headers.ps1` applies missing identifiers,
    `-Check` reports without writing.
  - Applying this stripped a UTF-8 BOM from 148 `.Designer.cs` files — a pre-existing `.editorconfig`
    `charset = utf-8` violation that survived because the pre-commit BOM strip only sees **staged**
    files and those had not been touched since it existed (flowos-ops#1093). Unrelated to licensing;
    stated rather than folded in silently.

---

## DEC-084
- Title: A Shop card checkout picks its fiscalization path per tenant, at connection time — not a single
  platform-wide mechanism
- Status: Decided
- Priority: P2
- Owner: Danylo — chosen 2026-08-21 via an `AskUserQuestion` prompt (Claude Code's interactive
  multiple-choice mechanism) in the session (`Tesseract`) that implemented #4294, offering exactly
  (a) LiqPay-built-in-PRRO-only, (b) external-provider-only, (c) tenant-supplied-PRRO-connection,
  (d) leave-open — Danylo selected (c). **Not recorded on the GitHub issue itself** — #4294's own
  comments are unrelated (a pricing-page note and a PR notification) and carry no such prompt/answer;
  this decision-log entry is the only durable record of the exchange, which is why the mechanism is
  named explicitly rather than left as an unverifiable "in the session": the transcript of that
  `AskUserQuestion` call is what a reader would need to check, and naming it says exactly what to look
  for. Caught in review of PR #4297 by `flowos-devops` (Zenbook) — the first version of this line
  claimed "recorded on #4294," which nothing on that issue supports (the DEC-083 attribution lesson
  applies here verbatim: a decision log is trusted precisely because it says who decided and where, and
  a citation that does not resolve is worse than none). A second pass corrected this same paragraph's own
  reviewer identity, misattributed to `flowos-engineering` — the token this session uses for reviewing a
  *peer's* PR, not the one Zenbook's own reviews post under (`gh api
  repos/DMykhalchenko/FlowOS/pulls/4297/reviews` settles it; verify by API, not by which name feels
  right, per `AGENTS.md` → *Evidence*)
- Decision Deadline: before any Shop card checkout (#3911's payments-to-shop direction) is implemented —
  the settings surface and credential model this implies must exist before the checkout PR, not be
  retrofitted after
- Context: #4294 established that Shop sells goods, not services, so the RRO/PRRO exemption every other
  FlowOS payment relies on (p.14 art.9, Law 265/95-VR — remote-banking-settled services only) does not
  reach it, and the studio (seller of record, own merchant account via `PaymentProviderConnection`)
  would carry the fiscal penalty of shipping a card checkout with no fiscal register behind it. Three
  fiscalization shapes exist and #4294's DoD required naming one before a checkout PR could be
  considered unblocked.
- Options:
  - A: LiqPay built-in PRRO (SCR Kasa) only. No new tenant credential, no extra cost on LiqPay's tariff,
    smallest implementation. Rejected as the *only* path: a studio that already runs Checkbox or
    Vchasno.Kasa for its in-person sales would be forced onto a second, disconnected fiscal system for
    Shop specifically.
  - B: External provider (Checkbox, Vchasno.Kasa) only. Provider-agnostic and reuses a studio's existing
    fiscal infrastructure where one exists. Rejected as the *only* path: forces every tenant through a
    credential, cashier and shift-handling setup even when LiqPay's built-in option would cost them
    nothing and need no new integration.
  - C: Tenant picks at connection time — both paths ship, selected per tenant. (Selected.)
  - D: Leave the choice open, undecided, pending further research. Rejected: #4294's DoD explicitly
    requires naming the approach, and leaving it open blocks #4295 from having anything concrete to
    design a settings surface against.
- Decision (variant C): a studio chooses its Shop fiscalization mechanism when it connects payments,
  mirroring the existing precedent that `PaymentProviderConnection` already lets a tenant pick its own
  merchant account rather than FlowOS choosing one for all tenants. LiqPay built-in PRRO (SCR Kasa) is
  the mechanism for a studio with no existing fiscal setup; an external provider (Checkbox, Vchasno.Kasa)
  is the mechanism for a studio that already runs one and does not want a second, disconnected fiscal
  system for Shop sales specifically. Neither is a platform default; both are first-class.
- Consequences:
  - #4295 (the tenant-supplied fiscal register settings surface) is now designing for the general case,
    not a hypothetical one — both mechanisms need a place in the connection UI, and the UI must be
    unambiguous about which one is active and who (the tenant) is responsible for it, per #4295's own
    written concern about half-fiscalization looking covered when it is not.
  - A Shop card checkout PR is blocked (`docs/domain/shop.md` → *Card checkout constraint*) until at
    least one of the two paths is wired for the checkout's target tenant, or an owner risk-acceptance is
    recorded here superseding this entry.
  - Whether gift certificates/internal credits are goods or services for this purpose remains open,
    tracked in `docs/domain/shop.md`, and is unaffected by which fiscalization mechanism a tenant picks.
  - This decision does not itself require accountant sign-off (it chooses *which mechanisms exist*, not
    *whether fiscalization law applies*) — but implementation of either mechanism should still confirm
    provider-specific setup requirements (e.g. LiqPay SCR Kasa registration steps) before shipping,
    per the general `docs/process/pre-launch-groundwork.md` §A7 caution on РРО/ПРРО applicability.

## DEC-085
- Title: `FiscalRegisterConnection` (the external-provider fiscal-register credential DEC-084 requires)
  lives in the Payments module, not a new Fiscalization module
- Status: Decided
- Priority: P3
- Owner: Danylo — chosen 2026-08-21 via an `AskUserQuestion` prompt in the session (`Tesseract`) that
  designed #4295, offering exactly (a) Payments module, (b) a new Fiscalization module, (c) leave open.
  Danylo selected (a).
- Decision Deadline: before the external-provider fiscalization path (DEC-084 option B) is implemented —
  the module a new aggregate lands in is expensive to move after infrastructure/migrations exist for it.
- Context: #4295 designed the settings surface DEC-084 requires. The external-provider path (Checkbox,
  Vchasno.Kasa) needs a new per-tenant credential aggregate mirroring `PaymentProviderConnection`
  field-for-field — same encryption service, same settings-page pattern, same no-fallback discipline —
  and nothing about it is Shop-specific; the LiqPay path needs no new aggregate at all. The only open
  question was which bounded context should hold it.
- Options:
  - A: Payments module. Reuses `ICredentialEncryptionService`, the existing settings-page shape
    (`PaymentsSettingsBody.razor`), and the "tenant picks its own provider connection" precedent
    directly — zero new plumbing for a single aggregate that is a payments-adjacent concern in
    everything but name. (Selected.)
  - B: New Fiscalization module. Cleaner conceptual separation between "money movement" and "fiscal
    compliance," but duplicates Payments' credential/encryption/settings machinery for one aggregate,
    and buys that separation before there is a second fiscal-domain concern to justify a whole module.
    Rejected as premature.
  - C: Leave open, defer to whoever implements the checkout feature. Rejected: the module a new aggregate
    lands in is exactly the kind of decision that gets expensive to reverse once EF migrations and
    project references exist for it — better decided at design time than discovered mid-implementation.
- Decision (variant A): `FiscalRegisterConnection`, its value objects, and `FiscalRegisterCredentialResolver`
  are added to `src/Modules/Payments/**`, alongside `PaymentProviderConnection`.
- Consequences:
  - `docs/domain/shop.md` → *Fiscal register connection* records the aggregate shape against this module.
  - The Shop module gains no new aggregate for fiscalization; it only consumes `FiscalReceiptIssued`
    via an `IOutboxEventHandler` once a checkout feature exists, per that section.
  - The buyer-contact-field gap (`Order` has no email/phone today) and the provider-receipt-delivery
    mechanism remain open, tracked in `docs/domain/shop.md`, and are unaffected by this module choice.

## DEC-086
- Title: Platform income stays flat-fee-only, permanently — no percentage of any future
  automated split (RES-S4-4), reaffirming constitution II.3
- Status: Decided
- Priority: P1
- Owner: Danylo (owner ruling, recorded closing pre-launch-analysis.md finding G1 / #4321)
- Decision Deadline: before #1411's ToS/Payment Policy drafting locks in the platform-income
  clause
- Context: `pre-launch-analysis.md` (2026-06-17) flagged a BLOCKER — a scratch working file,
  `docs/process/_normalization/settlement-and-entitlement-resolutions.md`, described the
  post-MVP automated split (RES-S4-4) as distributing "teacher share, host rent share,
  **possibly platform share**," which would contradict constitution II.3 ("the platform will
  never extract a percentage of practitioner revenue... permanently"). Re-checked against the
  current tree before writing this decision (second measurement, not a re-read of the analysis
  doc): that scratch file was already deleted in #1681 (2026-06-26, a bulk cleanup of
  `_normalization`/`_archive` working drafts), and the canonical `payment-patterns.md` RES-S4-4
  section — which absorbed that file's content during the same T6 normalization pass
  (339f3093, 2026-06-15, two days *before* the analysis was written) — never carried the
  "possibly platform share" clause at all. So the contradictory text the analysis warned about
  does not exist in any tracked doc today. What was actually missing was a citable decision
  record — the constraint held by omission, not by an explicit, findable ruling — which left
  it one edit away from silent reintroduction the next time someone drafts the split feature.
- Options:
  - A: Record nothing further — the offending phrase is already gone, treat G1 as resolved by
    inspection. Rejected: an absence that nobody decided is not durable; the next person to
    design RES-S4-4 has no explicit ruling to check against and could reintroduce a platform
    cut in good faith.
  - B: Record an explicit DEC reaffirming flat-fee-only platform income for any future split,
    and add a short citation in `payment-patterns.md` RES-S4-4 pointing back at it. (Selected.)
- Decision (variant B): When RES-S4-4's automated split is eventually built, it may allocate
  **teacher share and host share only**. Platform income is, and remains, flat-rate access to
  organisational tools — never a percentage of session or practitioner revenue, matching
  constitution II.3 without exception. `payment-patterns.md` now cites this DEC directly so the
  constraint is explicit rather than implicit-by-omission.
- Impacted Docs: `docs/patterns/payment-patterns.md` (RES-S4-4 section — citation added),
  `docs/process/pre-launch-analysis.md` (G1 marked resolved, with the dating caveat below),
  `docs/product/product-constitution.md` II.3 (reaffirmed, not changed)
- Risks if Delayed: none further — the doc-language risk this DEC exists to close no longer
  has a live instance; the residual risk (silent drift back in) is what recording this DEC
  forecloses.
- Next Action: #1411 (legal/financial consult, ToS/Privacy/GDPR item) cites this DEC when
  drafting the Payment Policy's split/income clause, closed.

**Note on G5 (trust-mechanism-spec.md K4) while here:** online sessions have no physical Host
anchor and proof-of-participation for them is deferred (K4, still `Deferred` — unchanged by
this DEC). ToS/Payment Policy drafting (#1411) must not imply online sessions carry the same
trust/proof/settlement guarantees as physical ones; scope such language to the physical-presence
baseline or state the online limitation explicitly. This is a scoping note for drafting, not a
new ruling — K4 remains open in `trust-mechanism-spec.md` and is not resolved by this entry.

---

## DEC-087
- Title: Tenant onboarding agreement e-signature — start operational via Vchasno's web UI,
  defer API integration; platform-level credential shape recorded for when it's built
- Status: Decided (integration shape) / Blocked (account + document — see Consequences)
- Priority: P2
- Owner: Danylo (recorded from the issue's own 2026-08-23 research, #4330, Track C3 follow-up)
- Decision Deadline: before any tenant onboarding step is built that would need to gate on a
  signed agreement
- Context: `pre-launch-groundwork.md` Track C3 names Terms of Service / a user agreement as a
  legal deliverable but names no signing mechanism, and no tenant onboarding step today produces
  a signed agreement — a studio just starts using the product. Two candidate e-signature paths
  were researched: **Дія.Підпис** does not fit — it signs as a citizen using a personal КЕП
  inside the Diia app, integration needs a separate cooperation agreement with
  Мінцифри/ДП «Дія» with no stated approval timeline, and a FOP's signature through it is
  legally a person's signature, not an unambiguous business one. **Vchasno (Вчасно.ЕДО /
  Вчасно.КЕП)** is the standard commercial path other Ukrainian B2B products use for exactly
  this case — FOP/legal-entity counterparties, a documented API, volume-based pricing. This is a
  different Vchasno product line from **Vchasno.Kasa** (DEC-085, `docs/domain/shop.md` §Fiscal
  register connection) — Kasa is a per-tenant fiscal-register credential a studio may already
  run; ЕДО/КЕП is document e-signature and has no connection to Kasa beyond the vendor name.
- Options:
  - A: Build the API integration now (platform-level Vchasno credential, onboarding triggers a
    document sent for signature automatically). Rejected for now: there is no document to send
    yet — Track C3 has not produced ToS/agreement text (still lawyer-pending) — and there is no
    onboarding volume today to justify the integration effort (single-studio-first).
  - B: Operational step through Vchasno's own web UI — upload/send the agreement for signature
    by hand once Track C3 produces text — independent of any API work, so a tenant can sign
    something before the integration ships. (Selected.)
  - C: Do nothing until both Track C3 and the API integration are ready simultaneously. Rejected:
    this is the status quo the issue exists to end — it lets onboarding continue indefinitely
    with no signed agreement on file for any tenant, silently.
- Decision (variant B): The Vchasno integration is **operational, not API-driven, for now**. When
  Track C3 produces the actual onboarding agreement text, it is uploaded to a Vchasno account and
  sent for signature through Vchasno's web UI — no code required for that path. API-driven
  onboarding (automatic send + signed-outcome recording) is deferred until there is real
  onboarding volume to justify it, and is re-scoped as its own issue at that time.
  - Forward design note for that future API-driven work (not implemented now, no domain module
    applies today — `domain:project-management` maps to no `src/Modules/**` module): the
    credential is **platform-level**, one Vchasno account/API credential for FlowOS as a whole —
    not per-tenant, because the platform (not the tenant) is the party whose agreement gets
    signed. This mirrors the *shape* of `PaymentProviderConnection`/`FiscalRegisterConnection`
    (per-tenant credential, DEC-085) only in that it is a connection aggregate; it is **not**
    tenant-scoped like those two, since there is exactly one counterparty (the platform) sending
    the same agreement to every tenant. The signed outcome (signed-or-not, timestamp, document
    reference) would need to be recorded **against the tenant** — e.g. a field or small record on
    the tenant's onboarding state — so a UI/process step can plainly show whether a given tenant
    has a signed agreement on file. That field does not exist yet; it is scoped to whichever issue
    eventually wires the API integration or the onboarding-gate UI, together with real ToS text
    to point it at.
  - **The credential is scoped platform-wide on purpose, not to this one document** (owner note,
    2026-08-23, recorded verbatim in
    [#4330](https://github.com/DMykhalchenko/FlowOS/issues/4330#issuecomment-5385433687) —
    said directly in the session that produced this DEC, not in the issue body itself): further
    Vchasno.ЕДО integration beyond the onboarding agreement is anticipated
    — e.g. other platform↔tenant or platform↔counterparty documents needing e-signature, not only
    the onboarding agreement this issue is about. So when the API-driven work is eventually
    scoped, design the platform-level credential/connection as a **general document-e-signature
    capability** (one Vchasno connection, many document types/purposes it can send), not as a
    single-purpose "onboarding agreement sender." Do not let the first caller's shape become an
    implicit single-document assumption baked into the aggregate.
  - **Those further purposes are Pro-tier** (owner note, 2026-08-23, same
    [#4330 comment](https://github.com/DMykhalchenko/FlowOS/issues/4330#issuecomment-5385433687)
    as above): the named example is
    reporting/filing submission (e.g. tax or regulatory reporting through Vchasno's document
    flow) for a studio, which is a Pro capability, not core. The onboarding-agreement use in this
    DEC is platform↔tenant (core, everyone) and stays that way; a *studio's own* document filing
    through the same Vchasno connection would be a `pro/**`-licensed feature per the open-core
    boundary (`docs/architecture/domain/open-core-boundary-blueprint.md`, `LicenseRef-FlowOS-Pro`
    per DEC-083's SPDX rule). Whoever scopes that future work must draw the kernel/Pro line at
    design time — which document-flow operations are core platform administration versus
    tenant-facing Pro functionality — not discover it mid-implementation the way DEC-085's own
    options analysis warns against.
  - **Vchasno is the first e-signature provider, not necessarily the only one** (owner note,
    2026-08-23, same
    [#4330 comment](https://github.com/DMykhalchenko/FlowOS/issues/4330#issuecomment-5385433687)
    as above): other Ukrainian ЕЦП providers may be integrated later. `FiscalRegisterProvider`
    (`docs/domain/shop.md`, `Checkbox = 1, VchasnoKasa = 2`) is the precedent for this shape —
    a provider **enum** on the connection aggregate, not a type baked into the aggregate's name
    or shape. When the API-driven work is scoped, design the platform-level connection the same
    way (a provider discriminator over an e-signature-provider abstraction), so a second provider
    is an enum case and a resolver branch, not a rewrite. Vchasno stays the only integration built
    until a second provider is actually needed — this is a shape constraint for that future work,
    not a decision to build multi-provider support now.
- Consequences:
  - **Blocked, not skipped:** the DoD items "a Vchasno account exists … agreement uploaded/ready
    to send" and "the UI/process states plainly whether a tenant has a signed agreement" cannot be
    closed by this (documentation-only) change. Both need a prerequisite this task cannot produce:
    a Vchasno account needs a registered legal entity to sign up as (Track A — ФОП vs ТОВ, still
    `OPEN` per `pre-launch-analysis.md` Part 3, item A1), and there is no agreement text to upload
    until Track C3's lawyer-drafted ToS exists. Recorded here so the gap stays visible rather than
    reading as done once the integration-shape decision lands.
  - `pre-launch-groundwork.md` Track C3 now cites this DEC.
  - `pre-launch-analysis.md` Part 3 gets a new row for this item, `OPEN` on the two blocking
    prerequisites above, mapped to this DEC for the integration-shape half.
- Risks if Delayed: none beyond the status quo — no tenant onboarding today produces a signed
  agreement either way, so recording "operational, not API, for now" changes no current behaviour;
  it only forecloses silently building the wrong (API-first) shape before there is a document or
  volume to justify it.
- Next Action: when Track A (business registration) and Track C3 (ToS text) both land, register
  the Vchasno account and send the agreement operationally (DoD items 3–4 of #4330, tracked
  there as blocked, not closed by this DEC). Scope the API-driven work as its own issue only once
  onboarding volume justifies it.

---

## DEC-088
- Title: Three-tier pricing (Старт/Розвиток/Бізнес at 500/2500/5000 UAH) — capability and role matrix
- Status: **Superseded by DEC-093 (owner correction 2026-08-26, #4402).** This DEC read 500 / 2500 /
  5000 UAH as the monthly prices of three cumulative TIERS. They are the **month / six-month / year
  prices of ONE paid tier**, which unlocks online payments, Shop and Gamification together — the shape
  the owner had supplied on 2026-08-18 and the shape `Pricing:Plans` had always carried. Everything
  below about the *capability* question (which placeholders are revenue-operations, and the role
  matrix) survives as analysis; the three-tier ladder, the `Starter`/`Business` enum values and the
  tier-rank check built on it do not. See DEC-093 for what replaces it and what still has to be undone.
- Original status: Decided
- Priority: P2
- Owner: Danylo (owner input 2026-08-23, #4333) + Platform Domain Lead
- Decision Deadline: —
- Context: #3175 shipped only the entitlement mechanism (capability flags; locked/trial/add-on/suspended
  UX states in `packaging-pricing-entitlement-ux.md`) and gated exactly two capabilities — Shop and
  Gamification — behind a single paid tier, `SubscriptionPlan.Pro = 0`. It deliberately left both
  concrete pricing and "which capabilities are gated beyond Shop+Gamification" as owner product
  decisions, not engineering defaults (`packaging-pricing-entitlement-ux.md` §Purpose: "concrete plan
  names and prices are a business/product decision held outside this spec"). The owner now has three
  real price points — 500 / 2500 / 5000 UAH/month — one more paid tier than the enum modelled. This
  decision fills in the mapping the mechanism needs: what each tier unlocks, per role, and where existing
  subscriptions land. `SubscriptionPlan` is persisted by ORDINAL and is append-only (see the enum's own
  comment) — a new tier value goes at the end, in a stated order, never a renumbering.
- Organizing principle (owner input 2026-08-23, #4333): **Pro is everything tied to revenue and its
  operations** — accepting payments, financial reporting, automations — not an arbitrary feature
  grab-bag. This is the test applied below to every `feature-flags.md` placeholder (Advanced Analytics,
  AI Assistant, Integrations), rather than treating that list as one bucket to gate uniformly.
- Options considered for tier→capability shape:
  - A: Flat re-gate — keep one paid tier, add two more as pure price/quota variants with identical
    capabilities. Rejected: doesn't reflect the owner's stated principle that higher tiers unlock
    materially more revenue-operations capability, and gives no upgrade reason beyond price.
  - B: Cumulative ladder — each tier is a strict superset of the one below it (Starter ⊂ Growth ⊂
    Business), ordered by how deep into "revenue and its operations" the tier reaches: accepting
    payments → operating a shop/retention program on top of payments → financial reporting and
    automation on top of that. Selected.
  - C: Independent per-tier bundles with no subset relationship (à la carte). Rejected: breaks the
    existing binary `IsProAsync`/`GrantsPro` check, which every current Pro-gate (`ShopAdminClient`,
    `GamificationTriggerService`, `AchievementsFeedSource`, `ProEntitlementEndpointFilter`) relies on as
    "on ANY paid tier" — a cumulative ladder keeps that check correct for capabilities common to all paid
    tiers, without touching those call sites in this task.
- Decision (variant B — selected): **Three cumulative tiers.**

  | Enum value | Tier name | Price | Unlocks (in addition to the tier below) |
  |---|---|---|---|
  | `Starter = 1` | Старт | 500 UAH/month | Online payment-provider connect (LiqPay/Monobank/PrivatBank terminal) — crossing from cash-only into digital revenue acceptance. The one capability named directly by the owner's prior ruling (this decision log, same session): on Free, payment acceptance is in-person/cash only. Gate itself is scoped to #4337, not built by this decision. |
  | `Pro = 0` (kept; conceptually "Розвиток"/Growth) | Розвиток | 2500 UAH/month | Everything in Старт, plus: **Shop** (#3181, selling products/packages — direct revenue), **Gamification** (#3182, retention mechanic tied to student lifetime value — revenue-adjacent per the owner's principle), and revenue-protection automations (e.g. no-show/cancellation reminders via the existing Telegram messaging capability) — this is the capability set `Pro` already gates today, unchanged. |
  | `Business = 2` | Бізнес | 5000 UAH/month | Everything in Розвиток, plus: **Advanced Analytics** (financial/revenue reporting — the direct match to "financial reporting" in the owner's principle), **AI Assistant** (operational automation at studio scale — "automations" in the owner's principle), and the **full Integrations** surface beyond payment-provider connect (advanced booking/marketing integrations). |

  `feature-flags.md`'s placeholder list is resolved by this table: Shop/Gamification → Розвиток (already
  live); Advanced Analytics → Бізнес (revenue reporting, unambiguous under the principle); AI Assistant →
  Бізнес (operational automation, per the principle's explicit inclusion of "automations"); Integrations
  is **split**, not placed as one bucket — the payment-provider integration is Старт-gated (revenue), a
  non-revenue integration (e.g. a Telegram reminder bot, Google Calendar sync) stays **core/Free** and is
  not plan-gated at all, since it carries no revenue-operations weight under the stated principle.

  Enum ordinal note: `Starter = 1` and `Business = 2` are new (#4333); `Pro = 0` is kept as-is rather than
  renamed to avoid a rename across every `IsProAsync`/`GrantsPro`/`ProEntitlementQuery` call site (~15
  files) that this task does not otherwise need to touch — renaming an enum **member** is free under the
  ordinal-persistence rule (only the number persists), but the blast radius of updating every reference
  to the identifier `Pro` in code and prose across the codebase is out of this task's scope. The ordinal
  order (0, 1, 2) therefore reflects **introduction order**, not price order (500 < 2500 < 5000) — this
  table, not the enum's numbering, is the source of truth for tier ranking. A reader must not infer price
  or capability rank from the ordinal.

- Role matrix (per `settings-ux.md`'s existing role table — Host facet / Teacher facet / Host staff):

  | Role | Старт | Розвиток | Бізнес |
  |---|---|---|---|
  | Host facet (StudioOwner) | Connects/manages the payment provider; sole owner of the plan/billing relationship (`settings-ux.md`: "Host facet is the sole operator of platform billing/subscription for the tenant" — unchanged by this decision). | Configures Shop catalog and Gamification rules; sees revenue-protection automation settings. | Views Advanced Analytics (financial/revenue reports); configures AI Assistant and additional Integrations. |
  | Teacher/Practitioner facet | No visibility (billing/payment-provider config is Host-only — matches the role table's "none unless Host facet also active"). | Sees own Gamification standing and Shop items relevant to their sessions (read-only; cannot configure); no billing visibility. | No additional access — Advanced Analytics and AI Assistant configuration stay Host-only; this is a studio-operations tier, not a per-practitioner one. |
  | Host staff (host representative) | No payment-provider config rights (host-delegated operational subset only, per the role table — connecting a provider is a billing action, not operational). | May operate day-to-day within Shop/Gamification (e.g. fulfilling a Shop order, issuing a Gamification reward) if the Host delegates that operational subset — never plan/billing changes. | May use AI Assistant for delegated operational tasks if granted; Advanced Analytics (financial reporting) stays Host-only regardless of delegation, since it is a billing-adjacent view, not an operational task. |

- Existing tenant placement: no tenant is silently up- or downgraded by this decision.
  - A tenant with **no** `Subscription` row (e.g. Syntez — see #4337, filed against it as a Free-tier
    tenant) stays **Free** (no Plan value — the absence of a subscription, per the enum's own comment).
    This decision does not create or modify any `Subscription` row.
  - A subject already holding a `Pro = 0` subscription — whether from a real purchase or from the
    `GrandfatherProTrialHandler` cutover backfill (#3185, grants a time-boxed Pro *trial* so no studio
    already using Shop/Gamification is locked out) — is placed on **Розвиток (Growth)**, the tier `Pro`
    now conceptually names. This is the capability set they already had (Shop + Gamification); nothing
    about their entitlement changes as a result of this decision.
  - No tenant is auto-placed on Старт or Бізнес by this decision — those are net-new tiers with no
    existing subscribers, sold going forward as explicit owner/sales actions.
- Constitutional alignment: `saas-readiness.md` Payments and Billing Separation ("client-to-studio
  payments are isolated from studio-to-platform billing" — Старт's payment-provider gate is a platform
  subscription entitlement controlling *whether* a studio may connect a client-payment provider, not a
  platform charge on client payment volume, so this does not cross that boundary); `AGENTS.md` "Keep
  platform billing separate from studio client payments" (same).
- Impacted Docs: `SubscriptionPlan.cs` (enum updated, this DEC), `packaging-pricing-entitlement-ux.md`
  (follow-up task "define capability→plan→add-on mapping" — this DEC is that mapping),
  `feature-flags.md` (SaaS Plan Features placeholder list resolved by the table above), `settings-ux.md`
  role table (referenced, not modified — no new role introduced).
- Risks if Delayed: #4337 (the payment-provider entitlement gate) has no tier to gate against without
  this decision; #4336 (Viber) and any future capability placement have no organizing principle to apply
  without this precedent.
- Next Action: #4337 implements the Старт-tier gate on `PaymentsSettingsBody.ConnectAsync` (already
  scoped separately, not this task). Advanced Analytics, AI Assistant, and the non-payment Integrations
  surface remain **undeveloped features** — this decision places them in the tier matrix for when they
  are built; it does not itself add a Business-tier entitlement check anywhere, since none of those
  capabilities exist in code yet to gate.

---

## DEC-089
- Title: Portable trust-history export — non-stage replacement for the Щаблі-tied GDPR Art. 20 design (DEC-026), orphaned by DEC-068
- Status: Decided
- Priority: P3
- Owner: Danylo (owner input 2026-08-24, #4195)
- Decision Deadline: —
- Context: DEC-026 designed GDPR Art. 20 portability (an actor exporting proof of their trust history on
  leaving the platform) as W3C Verifiable Credentials tied to named Щаблі stages. DEC-068 removed Щаблі
  entirely without relocating this capability, orphaning it — flagged explicitly in
  `governance-proposal-щаблі-removal.md` open question 4 as "load-bearing, not procedural" and tracked in
  #4195. Deferring a second time was considered and rejected: the 2026-08-19 ratification already deferred
  this once (into #4195, "a separate tracked post-MVP task"); a second deferral with no new content would
  just restate that decision rather than add one, and the `TrustLedger` blueprint already supplies
  everything a portability export needs (opaque actor IDs, forward-only `WeightVersion`, derived
  non-persisted balance) without depending on the still-open Щаблі-adjacent unknowns.
- Options: (a) design a non-stage portable artefact now; (b) defer again with no design work. Owner
  selected (a), plus filing separate implementation and signing-infrastructure tasks rather than folding
  everything into one.
- Current Direction: `TrustHistoryExport` — an actor-initiated, platform-signed JSON rollup (not a raw
  entry dump, not a named tier or credential level — RES-007/DEC-068 killed the stage semantics, not the
  portability requirement, and this design must not smuggle stage-like semantics back in). Contents:
  `actorRef` (opaque `TrustSubjectRef`, same identity contract as the ledger), `exportedAt`, `entryCount`,
  `signedSum`, `balance`, and rollups `byActType` / `byWeightVersion` / `byDiscipline?` — never raw entries,
  since a raw entry carries a second, non-consenting actor's `TrustSubjectRef` (invariant 2, shared-act
  model). Survives GDPR Art. 17 erasure because the ledger is already near-PII-free by construction
  (`PlatformActorId`/`TrustSubjectRef` are opaque UUIDs; PII lives in the sibling `PractitionerProfile`/
  Identity aggregate) — erasure severs the actor-identity → opaque-ID linkage elsewhere, not the ledger
  numbers, so the export must be issued as a self-service step at/before that severing, not recoverable
  after. On Open Q1 (DEC-022, identity vs. a derived-per-ledger pseudonym): owner directs the export
  contract be designed toward the **derived-pseudonym** direction as the more extensible shape, even
  though the ledger has not migrated off `TrustSubjectRef.Opaque == PlatformActorId.Value` yet — the export
  format should not assume the two stay permanently identical. The anonymised issuance log (a
  digest+timestamp record with no PII, to answer "was an export of this digest ever issued") is explicitly
  **deferred** — the platform signature is sufficient on its own; the log adds nothing the signature
  doesn't already prove and is one more thing to keep PII-free forever.
- Impacted Docs: `docs/architecture/domain/trust-ledger-blueprint.md` (export contract, once implemented);
  `docs/product/trust-economy.md` (portability note, currently silent since the Щаблі section's archival).
- Risks if Delayed: none further — this DEC itself is the "not delayed again" decision; the risk it
  forecloses is GDPR Art. 20 staying unimplemented past M6 go-live with no tracked path.
- Next Action: two child Tasks filed under existing milestones (owner: attach to existing milestones,
  add epic only if needed — no new epic filed, both attached to #1082's existing carrier):
  implementation of the `TrustHistoryExport` rollup query/export (depends on `TrustLedger`, M6 - Довіра
  Foundation), and the platform export-signing infrastructure (keypair custody/rotation/verify endpoint,
  scoped separately per owner input, M6 - Довіра Foundation). Both block on `TrustLedger` shipping; neither
  blocks on Open Q1 resolving, since the export format is designed to tolerate either identity scheme.

---

## DEC-090
- Title: Git-history scrub before the open-core visibility flip — scan result and disposition (#4183)
- Status: Decided
- Priority: P3
- Owner: Danylo (owner input 2026-08-24, #4183)
- Decision Deadline: —
- Context: #4178 redacted the staging host IP, the team coordination chat id, and the owner's private
  chat id from HEAD (AGENTS.md, CLAUDE.md, `.claude/skills/verify/SKILL.md`,
  `docs/architecture/deployment.md`, all six `.claude/agents/*.md` files), but a working-tree redaction
  does not remove those values from git history — anyone with `git log -p`/`git show` access to a
  historical commit still reads them in plaintext. #4183 exists to answer, non-destructively, whether
  that history actually contains a genuine leak severe enough to warrant a `git filter-repo`/BFG
  rewrite before the repo goes public (#1080), since a rewrite is a one-way, coordination-heavy action
  (invalidates every clone/fork, breaks every commit-sha reference cited in this log's own DEC-NNN
  entries and in PR/issue links) — never to be executed without an explicit owner decision.
- Scan performed (both non-destructive, no rewrite attempted):
  - Targeted `git log --all --source -S'<value>'` for the three #4178 identifiers: the staging IP
    appears in 2 historical commits, the owner's private chat id in 5, the team chat id in 2 — all
    pre-dating #4178's redaction commit (`a2f86142`), e.g. `8e613f6b`, `bc2ff4da`, `b0471f8b`,
    `10246aba`, `8daf98e5`. Confirms these are genuinely reachable via history, not just a stale claim.
  - Full-history `gitleaks detect --log-opts="--all"` (2739 commits scanned): 6 findings, none a real
    secret — 4 are unresolved `${POSTGRES_PASSWORD}` env-var interpolation syntax (no value present in
    the diff), 2 are a hardcoded `flowos_demo` password in the old `compose.demo.yaml` (a throwaway
    local/demo Postgres credential, not a production secret, and that file has since moved out of this
    repo entirely into the private `flowos-ops` repo per flowos-ops#909).
- Decision: **(a) accept as-is — no history rewrite.** Nothing found rises to secrets/PII severity; the
  three internal-ops identifiers are operationally sensitive (they'd let an outsider reach the staging
  host or the team/owner Telegram chats) but are not credentials, and the repo stays private until the
  visibility flip regardless (#1080's own gate), so there is no live exposure window today. A rewrite's
  cost — invalidating every clone/fork and every commit-sha reference this log and the issue tracker
  already cite — is not justified against that risk profile. Constitutional alignment: proportionate
  response, not maximal caution for its own sake.
- Impacted Docs: `docs/domain/decision-log.md` (this entry, closing #4183's decision requirement); no
  other doc changes — the identifiers stay redacted at HEAD per #4178, unchanged in history per this
  decision.
- Risks if Delayed: none — this DEC is itself the decision #4183 exists to record. If new information
  changes the risk profile (e.g. a credential is found in a later audit), re-open rather than amend.
- Next Action: close #4183 with no rewrite performed, citing this entry.

---

## DEC-091
- Title: Vchasno document-signing/tax-filing integration — domain design pass (aggregate shape,
  module placement, tenant/Pro boundary); signer-identity split for tax filing flagged OPEN
- Status: Decided (aggregate shape, module placement) / Open (signer-identity ratification —
  see Consequences)
- Priority: P3
- Owner: Danylo (owner request 2026-08-24, #4365)
- Decision Deadline: before any code is written for either use case below
- Context: DEC-087 decided the *integration shape* for Vchasno.ЕДО (document e-signature) for the
  tenant-onboarding agreement only, deferred the API build, and left a forward-design note that
  further Vchasno.ЕДО purposes — the owner's own example was "tax or regulatory reporting/filing
  submission for a studio" — are Pro-tier and should share "the same Vchasno connection" as a
  general document-e-signature capability. The owner asked (2026-08-24, #4365) to actually design
  that generalization: contract e-signing (DEC-087's use case, fleshed out) and tenant tax
  reporting (new — DEC-087 only named it, did not design it). `docs/domain/shop.md`'s
  `FiscalRegisterConnection` (DEC-085) is the closest existing precedent for a per-tenant
  external-provider credential aggregate and is followed for field shape/lifecycle style.
- Options considered for the tax-filing use case's credential ownership:
  - A: One platform-level Vchasno connection serves both purposes, as DEC-087's prose ("the same
    Vchasno connection") reads literally. Rejected: a Ukrainian tax/regulatory filing is legally
    the taxpayer's (the studio's) own act, signed with the studio's own ЕЦП/КЕП — FlowOS is not
    the taxpayer and has no legal basis to sign a tenant's filing with FlowOS's own credential,
    unlike the onboarding agreement (the platform's own document, signed by both sides under
    their own identities).
  - B: Two structurally separate connection aggregates — `PlatformSigningConnection` (platform-
    wide, singleton, not `ITenantOwned`, handles onboarding-agreement-class documents where the
    platform is a party) and `TenantSigningConnection` (per-tenant, `ITenantOwned`, mirrors
    `FiscalRegisterConnection`'s shape, holds the studio's own Vchasno/ЕЦП credential, handles
    tax/regulatory-filing-class documents where the studio is the legal signer). A shared
    `DocumentSigningRequest` aggregate carries a `Purpose` enum and a `ConnectionScope` (Platform |
    Tenant) discriminator so both use cases are one workflow shape, not two unrelated ones — this
    is where DEC-087's "one connection, many purposes" intent is honored: one *request* shape,
    resolved against whichever connection its scope names. (Selected.)
- Decision (variant B, with the divergence from DEC-087's prose stated explicitly — see
  Consequences): a new `DocumentSigning` module (not `Payments` — `FiscalRegisterConnection`'s
  shape is precedent, not its module; Payments owns payment/invoice/refund lifecycle, not
  document-signing semantics; no existing module in
  `docs/architecture/module-boundaries.md` fits). Aggregates: `PlatformSigningConnection` (no
  `TenantId`, one row per `Provider`), `TenantSigningConnection` (`ITenantOwned`, one row per
  `(TenantId, Provider)`, reuse-on-reconnect like `FiscalRegisterConnection`), and
  `DocumentSigningRequest` (`ITenantOwned` — the tenant a request concerns, not necessarily who
  authenticated the send — carrying `Purpose` (`OnboardingAgreement`, `TaxFiling`,
  `RegulatoryFiling`, open-ended) and `ConnectionScope` (`Platform` | `Tenant`)). Provider is an
  enum on both connection aggregates (`DocumentSigningProvider { Vchasno = 1 }`), per DEC-087's
  explicit instruction to mirror `FiscalRegisterProvider`'s shape. Invariants namespaced
  `docsign.*` (`docsign.connection_not_connected`, `docsign.credential_required`,
  `docsign.connection_already_connected`, `docsign.request_already_sent`,
  `docsign.request_not_sent`, `docsign.terminal_status_immutable`); `docsign.purpose_requires_pro`
  is an application-layer check, not a domain invariant, since Pro-tier is a runtime entitlement
  fact, not a domain one. Tenant/Pro boundary: `Purpose = OnboardingAgreement` +
  `ConnectionScope = Platform` is core, ungated, every tenant; every other purpose +
  `ConnectionScope = Tenant` is Pro, gated with today's runtime pattern
  (`ProEntitlementEndpointFilter`, the same mechanism already used for Shop/Gamification) rather
  than a `pro/**` directory split, since that split is not built yet
  (`open-core-boundary-blueprint.md`).
- Consequences:
  - **This decision diverges from DEC-087's literal "the same Vchasno connection" phrasing** for
    the tax-filing use case specifically. DEC-087's own reasoning (the platform signs its own
    onboarding agreement; the platform is not the taxpayer) supports the divergence, but DEC-087's
    prose was not explicit about a second, tenant-owned connection — recorded here so the two
    entries do not read as contradicting each other silently. DEC-087's platform-level-connection
    decision for the onboarding-agreement use case is unchanged by this entry.
  - **Signer-identity legal question is OPEN, not resolved here** — same posture as DEC-087
    leaving Track A (business registration) and the ToS text as blocked prerequisites rather than
    guessed at. Needs owner + accountant/lawyer confirmation that (a) a tenant-owned
    `TenantSigningConnection` credential is the correct legal shape (vs. some agency/
    power-of-attorney relationship where FlowOS acts on the tenant's authority using a platform
    credential — a materially different aggregate shape), and (b) a filing submitted through a
    third-party SaaS's Vchasno API integration carries the same legal weight as one filed by the
    studio directly.
  - **Whether Vchasno's API even supports tax/regulatory filing submission, or only document
    e-signature/routing (ЕДО) with actual filing being a separate government channel that merely
    reuses the same ЕЦП/КЕП credential, is unconfirmed** — needs a Vchasno API-docs/sandbox check
    before implementation. If filing submission is a separate integration, `TaxFiling`/
    `RegulatoryFiling` may narrow to "sign with the tenant's ЕЦП" only, with actual submission
    scoped as its own, later integration.
  - `DocumentSigningPurpose`'s persistence (string vs. ordinal) is not decided here — flagged for
    whoever implements, per the enum-persistence rule in `AGENTS.md` (an ordinal enum expected to
    grow needs append-only discipline; a string enum has neither constraint but needs saying which
    kind it is).
  - No code is written by this entry; no `docs/architecture/module-boundaries.md` edit is made
    yet — the new `DocumentSigning` module is proposed, not ratified, pending the open questions
    above.
- Risks if Delayed: none beyond status quo — DEC-087's operational (web-UI) path for the
  onboarding agreement already covers that use case without this design; delay only means the
  tax-filing use case stays undesigned, which it already was before this entry.
- Next Action: owner ratifies (or overrides) the signer-identity split (Consequences, first
  bullet) and confirms Vchasno's actual filing-submission API support before any implementation
  issue is scoped. Recorded and tracked in #4365.

---

## DEC-092
- Title: Recurring-schedule Google Calendar sync stays per-occurrence — no series-level Google
  recurring event
- Status: Decided
- Priority: P3
- Owner: Domain Engineer (Tesseract), by direct application of DEC-034 — flagged for owner
  override, not awaiting one
- Decision Deadline: before any further calendar-sync work on `RecurringSchedule` occurrences
- Context: #4412 shipped `ScheduleCreated`/`ClassCancelled` outbox consumers that create one
  `TenantCalendarSyncRecord` (and one Google Calendar event) per materialised `ScheduleSlot`
  occurrence, defaulting to per-occurrence and explicitly deferring whether product instead wants
  a single Google recurring event covering the whole series (fewer sync records, but cancelling
  one occurrence would mean detaching it from a series-level Google event via Google's
  instance-override mechanism, rather than deleting a 1:1 record).
- Options:
  - A: per-occurrence (status quo) — one `TenantCalendarSyncRecord`/Google event per
    `ScheduleSlot`, `ClassCancelled` deletes exactly that event.
  - B: per-series — one Google recurring event (RRULE) per `RecurringSchedule`; a single
    occurrence's cancellation becomes an instance-level exception on that Google event instead of
    a record deletion.
- Decision (variant A — selected): keep per-occurrence. `RecurringSchedule.MaterialiseSlots`
  (`src/Modules/Scheduling/FlowOS.Modules.Scheduling.Domain/Entities/RecurringSchedule.cs`)
  implements DEC-034 (`docs/domain/decision-log.md`, `scheduling-booking-blueprint.md` §Recurrence):
  each materialised `ScheduleSlot` is "an ordinary slot — individually bookable, cancellable,
  attributable," and DEC-034 chose that shape *specifically to avoid* an RRULE exception engine,
  because a virtual/grouped recurrence model "complicates booking, capacity, and single-occurrence
  cancellation." Option B reintroduces exactly that complexity one layer up: Google Calendar's
  recurring-event API has no notion of "delete one instance" other than creating an
  exception/override tied to the series event, so `TenantCalendarSyncRecord` would need to track
  which occurrences are still on the series event vs. detached onto their own — a second exception
  model shadowing the one DEC-034 already rejected in the domain, for a integration layer whose own
  blueprint (`google-calendar-blueprint.md` Pattern A) treats the calendar write as a byproduct of
  the authoritative FlowOS session state, never the other way round. Per-occurrence keeps
  `TenantCalendarSyncRecord`'s existing `(TenantId, SessionId)` unique-per-session model and
  `RemoveSessionFromCalendarCommand`'s per-session delete exactly as shipped by #4412 — no redesign.
- Constitutional alignment: n/a (operational scheduling/integration, same posture as DEC-034).
- Impacted Docs: none required — `google-calendar-blueprint.md` Pattern A's sequence diagrams
  already document the per-occurrence, per-`ScheduleSlot` flow this decision confirms; no rewrite
  needed since nothing about the shipped model changes.
- Risks if Delayed: none — #4412 already ships per-occurrence as its default; this entry closes
  the open question rather than changing behaviour.
- Next Action: none — #4437 (this decision) is closed with no follow-up implementation. If a
  studio actually reports Google Calendar clutter from many per-occurrence events as a real
  problem, revisit with a UX-level fix (e.g. Google Calendar's own list grouping) before
  reconsidering the domain-model change this entry declines.

---

## DEC-093
- Title: One paid tier, priced by commitment length — 500 ₴/month · 2700 ₴/6 months · 5000 ₴/year
- Status: Decided. **Одна строка частично отменена: DEC-118 (owner ruling 2026-09-05, #4893)**
  снимает «Everything else stays free, permanently» и заменяет её принципом размещения из
  `docs/product/licensing-and-monetization.md` §18. Всё остальное в этой записи действует без
  изменений — один платный тир, цены, три отпирания, приём денег в студии. Текст решения ниже
  оставлен как записан; указатель стоит здесь, потому что иначе строка читается живой.
- Priority: P2
- Owner: Danylo (owner correction 2026-08-26, #4402)
- Supersedes: DEC-088 (three cumulative tiers)
- Context: DEC-088 was ratified on 2026-08-23 on the reading that the owner's three price points were
  three separate monthly tiers. They are three **billing periods of one subscription**. The correction
  is not a change of mind about pricing — it is a correction of what the numbers were.
- Decision: **FlowOS sells ONE paid subscription.** It is priced 500 ₴/month, 2700 ₴/6 months,
  5000 ₴/year (the six-month figure re-priced from 2500 ₴ on 2026-08-26 so the ladder steps — see
  below), and it unlocks **online payments** (LiqPay / Monobank connect, #4337), **Shop** (#3181)
  and **Gamification/Achievements** (#3182). Everything else stays free, permanently, including taking
  money at the studio (cash or a PrivatBank terminal — `PaymentProviderRail.IsOnline` is false for it,
  owner ruling on the #4337 PR).
- Why the code, not the log, settles this: the implementation never behaved the way DEC-088 described,
  in three independent places measured 2026-08-26 —
  - every entitlement gate is **plan-agnostic**: `IProEntitlementQuery.IsProAsync` →
    `Subscription.GrantsPro` reads `Status` and never `Plan` (`ShopAdminClient`,
    `AchievementsFeedSource`, `GamificationTriggerService`, `ProEntitlementEndpointFilter`,
    `PaymentProviderConnectionsClient`), so no plan has ever granted more than another;
  - renewal charges **one flat price for every plan** (`PlatformBillingOptions.MonthlyPriceUah` = 500)
    — only the initial capture ever consulted `SubscriptionPlanPricing`;
  - the tier-rank check built for the ladder, `GrantsAtLeast` / `IProEntitlementQuery.IsAtLeastAsync`
    (#4476), has **zero call sites** (control: `IsProAsync` has 29).

  A public page rendering three tiers would therefore have contradicted the actual charge, on the one
  surface (`/pricing`) whose stated purpose is that the page and the checkout agree.
- Consequences to undo, tracked not assumed:
  - `/admin/settings/billing/plans` sells `Starter` and `Business` through a real LiqPay checkout
    (#4477) and offers no path to buy Pro at all — **#4531**, filed before this correction and now
    resolved by it: withdraw both, sell the one tier.
  - `SubscriptionPlan.Starter = 1` / `Business = 2` are **persisted by ordinal and append-only** — they
    are not deleted. No subscription holds either value (they were never sold), so they are left in
    place, unsold, rather than renumbering an enum for tidiness.
  - `SubscriptionTierRank` / `IsAtLeastAsync` (#4476) keep no caller. Retaining an unused mechanism is
    a decision with a cost — it reads as an active ladder to the next person — so it is named here
    rather than left to be discovered.
  - `/pricing` copy: #4402 restored the periods and added the missing **online payments** row, which had
    been gated since #4337 and listed nowhere, so the page had been *under*-selling the tier it priced.
- **The price level, resolved 2026-08-26 by splitting the question by PAYER rather than raising it.**
  A market sweep the same day put 500 ₴/month at or below the Ukrainian entry floor (EasyWeek Solo
  ≈ 525 ₴, Appointer 560–700 ₴, Beauty Pro Light ≈ 882 ₴) and 2.5–4× under what a real 3–10-staff studio
  pays (Altegio ≈ 1900 ₴, Beauty Pro Standard ≈ 1680 ₴) — against a flat, unlimited-staff model with no
  payment-volume markup, the most generous shape on the board at the lowest price.

  The resolution is that those are two different buyers, not one mispriced tier. **500 ₴/month is honest
  for an INDEPENDENT PRACTITIONER** — it is EasyWeek Solo's level, and a solo earner pays it out of their
  own earnings. It is underpriced only when a **studio with many active earners** pays the same 500 ₴,
  which under **DEC-094**'s hoteling direction is a different product: venue operations (halls, roster,
  schedule, rent). The owner set it at **1500 ₴/month** on 2026-08-26. It is **not chargeable yet** —
  billing prices by plan on the initial capture and by one flat constant on renewal, and reads the
  subject kind nowhere (#4537) — so `/pricing` does not name it until it can be charged, which is the
  same page-versus-charge rule that produced this DEC. The practitioner's price is unchanged.

- **The period ladder, re-stepped 2026-08-26.** 2500 ₴/6 months and 5000 ₴/year were both **416.7 ₴ per
  month**, so a year of commitment bought nothing over six — while every comparator steps its discount
  (Appointer 15%→20%, Altegio +2 months→+6 months, Beauty Pro 17% on the year). Six months is now
  **2700 ₴** (−10%); the year stays **5000 ₴** (−16.7%, the industry's "two months free" norm). Shipped
  with #4402 / PR #4535.

---

## DEC-094
- Title: Hoteling — the practitioner is the customer, the studio rents space, and the event's owner takes the money
- Status: Decided
- Supplemented: **Supplemented by DEC-276 (D27-G2):** the student of a slot a practitioner owns is the practitioner's data; the host of the hall is shown only a number.
- Supplemented: **Supplemented by DEC-274 (D26-K5):** the cancellation window of a booking is the slot owner's — a studio's `Tenant.CancellationWindowHours`, a teacher's `PractitionerProfile.CancellationWindowHours`.
- Refined: **Refined by DEC-250 (D21-K3):** the timing policy stays with the venue's desk for a studio class; a venue-less class carries its own `Prepay | OnSite`.
- Supplemented: **Supplemented by DEC-221 (D16-M6/M7):** rules 5 and 6 stand; the monetisation is a subscription with quotas (halls for rent), rent is hourly only and recorded, never moved by the platform.
- Priority: P1
- Owner: Danylo (owner direction and rulings, 2026-08-26)
- Related: DEC-093 (one paid subscription), DEC-088 (superseded), DEC-041 (trust edge kinds),
  DEC-032 (dual identity and consent), DEC-011 (PractitionerProfile is platform-scoped)
- Context: DEC-093 corrected *what FlowOS sells*. This one settles *whom it sells to*, and the two are
  linked: the price question DEC-093 left open could not be answered while it was unclear whether the
  buyer is a studio or a person.
- Decision — the direction: **FlowOS moves the market to a HOTELING model.** The teacher is independent
  of the studio and is the **primary customer**; the studio rents out space. The primary audience is a
  practitioner who may also wear the Host and Student facets — the reference case is Синтез, one person
  who is both practitioner and studio owner.
- Decision — the rules, as ruled by the owner on 2026-08-26:
  1. **The owner of the event takes the payment.** Not the venue.
  2. **An event may be created by a host, or by a teacher holding a temporary host role.**
  3. **A teacher pays only to earn actively** — i.e. to receive online payments. Teaching itself, the
     schedule, the client base, trust and taking money at the studio all stay free.
  4. **The `Space` trust edge continues to point at the venue host**, unchanged. `Space` answers "clean,
     safe, conditions honoured" (DEC-041), which is what a room's keeper answers for; the event's owner
     earns `Knowledge` if they teach. The teacher↔host `Space` edge DEC-041 already models becomes the
     reputational side of the rent relationship with no change at all.
  5. **Hall rent is a fixed charge per slot** — not a share of the class and not per-head. The reason is
     not simplicity: both alternatives require FlowOS to *observe the teacher's revenue*, which breaks
     the "нуль відсотків" promise the product makes publicly and drags the platform into an acquiring
     contour it deliberately stays out of. Fixed rent is an obligation between two parties that the
     platform merely records.
  6. **FlowOS does not become a marketplace or a merchant of record.** Each event owner connects their
     OWN provider — which is already how credentials are held. A class's public offer is then the
     owner's, and ПРРО is the owner's obligation; FlowOS's own offer covers the subscription alone.
     This is what keeps #4294/#4295 inside their current scope rather than making FlowOS the seller of
     other people's services.
  7. **The entitlement gate reads the EVENT OWNER's subscription.** Not the venue's.
- What already fits, measured 2026-08-26 — more of the model than one would expect:
  - `TrustEdgeKind` (DEC-041) is literally the hoteling split of responsibility: `Knowledge` =
    student↔teacher (was the practice real and valuable), `Space` = student↔host **or teacher↔host**
    (conditions honoured). The rent relationship's reputational counterpart was modelled before the
    relationship itself.
  - `PractitionerProfile` is the only aggregate that is not `ITenantOwned` (DEC-011) — a portable
    identity with its own slug and public page, existing independently of any studio.
  - `StudioCollaboration` is a lifecycle (Invited → Active → Paused → Ended) with day/time scope: a
    venue agreement in all but name. **The day/time scope is not there — corrected by DEC-096,
    measured 2026-08-27.** The lifecycle and the two parties are real; the scope was never built, and
    the clause is left standing rather than edited away because #4547 and #4548 were both written on
    it and a reader who meets the claim elsewhere needs to find the correction here.
  - `StudioInstructor.LinkedActorId` is opt-in consent (DEC-032) — a studio cannot claim a teacher, the
    teacher accepts. And an **unlinked instructor moves no trust**, structurally rather than by a filter:
    a person with no `LinkedActorId` cannot be a `TrustSubjectRef` at all, so no `Teacher` part is laid
    and no `Knowledge` edge is composed. The roster still names them, because silence would read as
    "this class has no teacher".
  - The facet model (active facet, not raw role) already treats one person as multi-role.
- **Stale in present tense (flagged 2026-09-02, #4861).** The six items below were true 2026-08-26 and
  are written as still-open; they are not. #4543–#4548 in the table are all **CLOSED**, and item 4
  (`Client` is `ITenantOwned`) is resolved by a mechanism this list predates: **DEC-097** made the
  client relationship portable via the append-only `TeacherClientAct` chain, without changing `Client`
  itself — `Client` staying `ITenantOwned` is correct by design (it is the studio's own GDPR-scoped
  record), not the gap item 4 describes. Left below rather than rewritten, matching this log's own
  convention for a superseded passage still cited elsewhere (see DEC-082): a reader who meets any of
  these six claims quoted verbatim from #4542's children needs to find this correction here.
- What contradicts it, measured the same day — this is the work:
  1. **`ScheduleSlot` has no owner.** It carries `TenantId`, `InstructorId` (a tenant-scoped
     `StudioInstructorId`, not a platform actor) and `PriceKopecks`. Where it happens, who teaches it and
     who owns it are collapsed into the tenant. `ClaimByPractitioner` (#1904) is the nearest primitive and
     runs the other way — claiming a *teaching* seat in a studio-owned slot.
  2. **Settlement follows the venue:** `BookingPage.razor` resolves the payment connection by
     `Slot.TenantId`, unconditionally, while the #4337 gate sits on `ConnectAsync`. So the paywall is on
     *connecting a rail*, not on *earning* — which is not what rule 3 says.
  3. **A practitioner's subscription is inert inside any tenant:** `PaymentsSettingsBody.razor` picks
     `Studio(tenant)` whenever a tenant is present and never consults the person's own. Two consequences,
     both landing on the target audience — one human needs two subscriptions, and a paying practitioner
     teaching at a free studio cannot take online payments at all, which under hoteling is their normal
     working day.
  4. **`Client` is `ITenantOwned`.** Under hoteling the client relationship is the teacher's principal
     portable asset. The landing already promises «база учнів — ваша» and no export exists either
     (#4533): three promises, no mechanism.
  5. **No rent context exists.** A sweep of `src/Modules` for `Rent`/`HallFee`/`RevenueShare`/`Commission`/
     `Payout` returns nothing. Teacher→studio settlement for hall time is a missing bounded context, not
     a missing field.
  6. **There is no temporary host role.** `StudioCollaboration` is ongoing and `ClaimByPractitioner` fills
     a teaching seat; a scoped, time-bound grant of "you may create events here and they are yours" is
     neither. That grant *is* rule 5's lease.
- Consequence for pricing, and why this DEC closes DEC-093's open question: with the practitioner as the
  buyer, the price splits by **payer** rather than being raised. 500 ₴/month is honest for an independent
  practitioner; a studio is a different product (venue operations) at 1500 ₴/month (owner, 2026-08-26),
  which **cannot be charged yet** — billing has one flat renewal price for every subject (#4537). Синтез
  is exempt as a related party, and the mechanism for that is a **discount**, of which a comp is the 100%
  case — not a new `SubscriptionStatus`, which would fork every entitlement and billing read path forever.
- Not decided here: the concrete shape of the rent aggregate and of the temporary-host-role grant, and
  the sequencing against the studio-side product. Those are implementation slices, filed separately.
- Where the work is, filed 2026-08-27 — **epic #4542**, one child per measured contradiction above, so
  that a reader arriving at this decision can reach the code. Without the numbers, "filed separately"
  and "never filed" read identically from here.
  | Contradiction | Slice |
  |---|---|
  | 1 — `ScheduleSlot` has no owner | #4543 |
  | 2 — settlement follows the venue | #4544 — **shipped 2026-08-27**: an `Order` carries a `Payee` |
  | 3 — a practitioner's subscription is inert inside a tenant | #4545 |
  | 4 — `Client` is `ITenantOwned` | #4546 |
  | 5 — no rent context exists | #4547 — **decided 2026-08-27** (DEC-096): `RentCharge` in `Leasing` |
  | 6 — there is no temporary host role | #4548 — **decided 2026-08-27** (DEC-098): `HostLease` in `Leasing` |

  What #4544 settled, since a table row cannot: the party is recorded on the **`Order`** — fixed at
  booking confirmation, alongside the amount — and every rail then reads it from there rather than from
  the slot. A provider callback arrives knowing nothing but a reference, and a refund must go back
  through the very connection that took the money, so the payee has to be readable from the obligation
  itself. Two things stayed the VENUE's deliberately, and are rulings rather than omissions: the payment
  **timing policy** (online vs at the desk — a question about whose desk it is), and the **POS terminal**,
  which is a card reader standing in the studio (rule 3 — taking money at the studio is the free path).
  What the owner is owed out of a desk collection is the rent relationship of #4547, not a rail.

  #4543 is the keystone: 2, 3 and 6 all read the owner it introduces. #4547 and #4548 are design tasks
  by construction — they are where the two shapes this DEC left open get decided, and neither is decided
  by being listed here. The pricing consequence is tracked outside the epic as #4537, because billing
  reading the subject kind is a dependency of naming a studio price publicly, not a slice of hoteling.

---

## Operating Rules

- Review decision log weekly during planning/triage.
- Escalate `P0` decisions blocking active milestone work.
- Convert `Decided` items into ADRs when architectural impact is high.
- Update impacted docs in same change when decision status changes.

---

## DEC-095
- Title: A payment provider connection belongs to a subject, not to a tenant
- Status: Decided
- Priority: P1
- Owner: Danylo (owner ruling, 2026-08-27, answering the shape question raised while implementing #4545)
- Related: DEC-094 (hoteling — this is what rule 6 needs to be true), DEC-011 (PractitionerProfile is
  platform-scoped), ADR-0019 (the full argument and the rejected alternative)
- Context: DEC-094 rule 6 states that each event owner connects their OWN provider, "which is already
  how credentials are held". Measured 2026-08-27, that clause was false. `PaymentProviderConnection`
  is `ITenantOwned` with a non-nullable `TenantId`; the repository keys every read by tenant; the Web
  client's only entry point takes a tenant Guid; and `PaymentsSettingsBody.razor` returned early for a
  viewer with no tenant claim, leaving an independent practitioner on a permanently LOCKED screen —
  the provider rows rendered, but no connection was loaded and the entitlement was never read, so
  every rail showed «Розблокувати Pro» to someone who may be paying for Pro. (First written here as
  "renders nothing at all"; review measured it and corrected it. Recorded rather than quietly edited,
  because a decision log is read as measurement.) A practitioner-owned connection was not merely unbuilt — it
  was **inexpressible**. That is why #4544 (route the booking's money to the event owner) had nothing
  to route to and was blocked on this.
- Decision: the connection carries a `ConnectionOwner(Kind, Id)` — Studio keyed by `TenantId`,
  Practitioner keyed by `PlatformActorId` — and stops implementing `ITenantOwned`.
- The alternative that was rejected: a sibling `PractitionerPaymentConnection : IPlatformOwned`. It
  breaks no invariant and moves no live credential, but every read path would then have to ask BOTH
  aggregates, and a payment rail that is silently absent because the caller queried the wrong table is
  the failure this decision exists to remove, reintroduced one layer up.
- What this changes about the rules, stated rather than left implicit: `AGENTS.md`'s "every entity and
  aggregate must implement `ITenantOwned`" now has a second **recorded** exception after DEC-011. It
  already had a third, unrecorded one — `Platform.Domain.Subscriptions.Subscription` has never been
  `ITenantOwned` and has always carried a `SubscriptionSubject(Kind, Id)` for exactly this reason.
  That precedent is why this shape is the consistent choice and not a novel break: rule 7 says the
  entitlement gate reads the event owner's subscription while rule 1 says the money goes to the event
  owner's connection, and having the two aggregates answer "who is this" in different shapes is what
  made rule 7 hard to state in code at all.
- What it does not decide: whether a practitioner MAY hold a connection while inside a tenant they do
  not own. That is a permission question — the entitlement gate and #4548's temporary host grant — not
  an ownership one. This decision only makes the owner expressible.

---

## DEC-096
- Title: The rent context — `RentCharge` in its own `Leasing` module, an obligation FlowOS records and never moves
- Status: Decided (engineering shape, inside the commercial shape DEC-094 rule 5 already ruled)
- Priority: P1
- Owner: Zenbook (design, 2026-08-27, answering #4547 — the shape DEC-094 explicitly left open).
  Two product questions are named at the bottom and are the owner's, not decided here.
- Related: DEC-094 rules 4/5/6 (hoteling — the commercial shape and the reason for it), DEC-095 and
  ADR-0019 (`ConnectionOwner` — the subject VO this one mirrors), ADR-0017 (order and settlement
  ledger), DEC-041 (trust edge kinds), DEC-011 (`PractitionerProfile` is platform-scoped)
- Context: DEC-094 fixed *what* hall rent is — a fixed charge per slot, never a share and never per
  head — and said the shape of the aggregate recording it is not decided. A word-boundary sweep of
  `src/Modules` for `Rent`/`HallFee`/`RevenueShare`/`Commission`/`Payout`, re-run 2026-08-27 outside
  migrations, returns exactly one hit: `Payments.Domain.ValueObjects.PayoutDestination`, a masked
  display descriptor that moves no money. The context is missing, as stated.

- **A premise this entry corrects, because three documents repeat it.** DEC-094 describes
  `StudioCollaboration` as "a lifecycle (Invited → Active → Paused → Ended) with day/time scope",
  and #4547 and #4548 both repeat the day/time scope. Read 2026-08-27, the aggregate carries
  `Id, TenantId, PractitionerActorId, ProfileId, Status, PorukaGranted, TargetStudioInstructorId`
  and nothing else; a word-boundary sweep of the whole `Practitioner` domain for
  `DayOfWeek`/`TimeOfDay`/`Scope`/`Availability` returns one comment about the trust ledger. **There
  is no day/time scope anywhere in it.** This matters to the decision rather than being a footnote:
  "extend the collaboration, it already has scope" is the obvious first proposal precisely because
  everyone believes that clause, and the clause is false — extending it means adding the time bound,
  the hall, the rate and the authority, i.e. building the lease inside an aggregate that answers a
  different question.

- Decision — where it lives: a **new bounded context, `src/Modules/Leasing/`**, holding the
  teacher↔studio commercial relationship. DEC-094 already called this "a missing bounded context, not
  a missing field", and the dependency graph says the cost of honouring that is zero. Read
  2026-08-27, **every module references `BuildingBlocks` and nothing else** — the single exception in
  the whole graph is `LearningPaths → Gamification` — and `Web` is the only project that references
  modules. So `Leasing` is a peer with one edge to `BuildingBlocks`, adds no edge the architecture
  tests would reject, and is composed in `Web` exactly as every other module is. The three homes that
  were considered and rejected:
  - **`Scheduling`** owns `ScheduleSlot`, the hall and (since #4543) `SlotOwner`, so per-slot rent
    looks native there. Rejected: Scheduling answers *when and where an event happens* and is the
    tenant-scoped calendar; an obligation between two parties, one of whom is not the tenant, is a
    different subject, and putting it there would make the calendar the place where money is owed.
  - **`Practitioner`** owns `StudioCollaboration`, the relationship the lease hangs off. Rejected:
    that module is the practitioner's identity, trust and mastery — the *venue's* side of a commercial
    agreement is not its subject, and the landlord is a tenant.
  - **`Payments`** owns the ledger. Rejected as the *home*, kept as the *settlement rail* — see below.

- Decision — the aggregate: **`RentCharge`**, one per rented occurrence, `ITenantOwned` on the
  **landlord's** `TenantId` (the studio is the party owed, the hall is theirs, and tenant isolation
  must not be weakened for a row that is fundamentally the studio's receivable). It carries the
  payer as a **subject VO** — `RentPayer(Kind, Id)`, Studio or Practitioner, structurally identical to
  `SlotOwner`, `ConnectionOwner` and `SubscriptionSubject` — and never a foreign key, for the reason
  those three already give: a practitioner is a platform actor with no tenant (DEC-011) and cannot be
  FK'd from a tenant-scoped row without crossing a context boundary. Beyond that it carries the
  occurrence it is for as an **opaque ref** (`slot-<guid>` / `occurrence-<guid>`, the same opaque-string
  discipline `Order.SubjectRefs` uses so Payments knows nothing about Booking), the fixed
  `AmountKopecks`, and the lease it arose under.
  - Lifecycle: `Due → Settled`, with `Waived` and `Cancelled` as the two other terminals — waived is
    the landlord forgiving a charge (the 100% case of a discount, the same shape DEC-094 chose for
    Синтез), cancelled is the occurrence never happening. Deliberately **not** `Overdue`: overdue is
    a *reading* of `Due` plus a date, and storing it means a background job that can disagree with the
    clock. Same reason ADR-0017 stores no paid-state.
  - **Only the landlord settles.** The money arrives at the studio, so only the studio can attest that
    it did; a teacher's "I sent it" is a claim, not a settlement, and if it were one the record would
    assert something FlowOS cannot observe. If a teacher-side claim is ever wanted it is a hint on the
    row, never a transition.

- Decision — **FlowOS records the obligation and does not move the money.** This is DEC-094 rule 5
  read literally ("an obligation between two parties that the platform merely records") and rule 6
  applied: moving rent would make FlowOS the rail for a studio *selling hall time* to a teacher — a
  second merchant relationship, a second public offer, and the studio's ПРРО obligation on it — which
  is precisely the acquiring contour rule 6 keeps the platform out of, and it would do it for the one
  relationship where the platform has no stake at all. A settled `RentCharge` therefore means *the
  landlord says they were paid*, in whatever way the two parties actually transact.
  - What is **not** foreclosed: if online rent is ever wanted, it needs no second ledger. A
    `RentCharge` maps onto an `Order` whose payee is the studio — payee already generalised by #4544 to
    `ConnectionOwner` — via an outbox handler in `Web`, exactly the shape `OrderOnBookingConfirmedHandler`
    already is. One measured blocker stands in the way and is stated here so the next reader does not
    discover it late: **`Order.ClientId` is a `PaymentClientId` and every read treats it as a CRM
    client** — `OverSettledOrderHostAlertHandler` resolves it with `FindAsync(new ClientId(...), tenantId, …)`.
    A practitioner actor id fits the Guid and resolves to nothing. So an online rent rail needs the
    payer generalised to a subject VO first, the same move `Payee` already made. That is a separate
    slice, not this one.

- The **`Space` trust edge is untouched**, as DEC-094 rule 4 requires. `Space` answers "clean, safe,
  conditions honoured" (DEC-041) and already points at the venue host, including on the teacher↔host
  edge. Nothing in this decision reads, writes or gates on trust, and `RentCharge` raises no trust
  event: whether the rent was paid is a commercial fact between two parties, and whether the room was
  as promised is a reputational one. Collapsing them would make an unpaid invoice damage a studio's
  `Space` score, or a bad room reduce what is owed — neither of which anyone asked for.

- Alternatives rejected, with the reason, so they are not re-proposed:
  - **A share of the class takings** and **a per-head fee** — rejected by DEC-094 rule 5, and the
    reason is not simplicity: both require FlowOS to *observe the teacher's revenue*, which breaks the
    public «нуль відсотків» promise and drags the platform into the acquiring contour of rule 6.
  - **A `RentKopecks` field on `StudioCollaboration`** — the "missing field" reading DEC-094 rules out
    by name. It also cannot express the thing: one collaboration spans many occurrences at different
    rates, a rate changes over time, and a one-off rental has no collaboration at all.
  - **A second ledger inside `Leasing`** — rejected. If rent ever settles online, ADR-0017's
    order-and-settlement ledger is already exactly "what is owed, plus rows against it"; duplicating it
    would give the product two answers to "is this paid".
  - **Rent as a `Payments.Order` from day one** — rejected for now, not on principle but on the
    measured blocker above: it would either mis-type a practitioner as a CRM client or force the payer
    generalisation into a design task. Record-only needs neither.

- **Not decided here — the owner's, asked separately:**
  1. Does an unsettled `RentCharge` *do* anything — block the teacher creating further events at that
     venue, or surface anywhere the venue can see it? The recommendation is **no** for v1: making the
     platform the enforcer of a private obligation is the same overreach rule 5 declined, and a
     landlord who wants leverage already holds the hall. Recorded-and-visible-to-the-two-parties is
     the whole of v1.
  2. Who may set the rate — the landlord alone, or does the teacher accept it? This is the consent
     direction DEC-032 already governs on the collaboration side, and it is really a question about
     #4548's grant, since the rate is a term of the lease.
- Implementation is **not** in #4547. The build is a separate child of #4542, and the lease this charge
  hangs from is #4548's shape to decide — the two entries are siblings and must be read together.

---

## DEC-097
- Title: A client relationship is portable because it is DERIVED from an append-only chain of joint
  acts, not stored as a mutable edge
- Status: Decided (fully — owner ruled on all six open questions 2026-08-27, see below)
- Supplemented: **Supplemented by DEC-278 (D27-T3, T4):** the display of a studio's student is cut to a name, a count and a tag read at display; the erasure consumer of `ClientDataErased` is required.
- Priority: P2
- Owner: Tesseract (design, 2026-08-27, answering #4546 — DEC-094 contradiction 4, the sharpest
  tenancy question in the epic). **Corrected same-day by the owner** after the first draft (a mutable
  `ClientRelationshipEdge` with `Link`/`Unlink`) was recorded below this line: *"Идея была в том что
  бы хранить цепочку совместных актов, и через них реализовывать связь"* — store the chain of joint
  acts, and derive the relationship through them. This entry records the corrected shape directly
  rather than layering a second entry, since the first draft never shipped code.
- Related: DEC-012 (superseded by this entry — the earlier, unshipped `ClientLink`-on-
  `StudioCollaboration` model), DEC-094 rule/contradiction 4 (the promise and the gap this closes),
  DEC-011 (`PractitionerProfile` is platform-scoped), DEC-095 (`ConnectionOwner`), DEC-096 (`RentPayer` —
  the same opaque-reference discipline), DEC-032 (anti-capture), ADR-0010 (Relationships Platform
  Context — the module this lives in), **ADR-0012 (Act & Proof-of-Participation)** — the direct
  precedent this decision now follows: "Occurrence ≠ trust-movement" (decision 4) and "the occurrence
  reads `Relationships` edge-eligibility for routing only; it never creates relationship edges — Edge
  ≠ occurrence ≠ ledger — three independent stores; severing/anonymising never rewrites occurrence or
  ledger history" (cross-context rules)
- Context: under DEC-094, the teacher is the primary customer and the client relationship they built
  is meant to travel with them when they stop renting a hall. `CRM.Client` is `sealed class Client :
  ITenantOwned` — it belongs to exactly one studio, forever, and carries the GDPR consent basis,
  contact data and erasure state for that studio's own record of the person. `Client.LinkedActorId`
  (DEC-032) is a different, already-existing mechanism — the client's own optional link to their own
  platform identity. Neither gives the teacher anything that survives leaving the tenant. The landing
  promises «база учнів — ваша» and no export exists either (#4533/#4539). A sealed `ActOccurrence`
  (ADR-0012, `Attendance` module) already proves, without inventing a new consent step, that a named
  teacher/host and a named participant were both actually present — every participant on a sealed
  occurrence is already a `TrustSubjectRef`/`PlatformActorId`-resolvable identity (`Client` with no
  `LinkedActorId` can never appear on a roster at all, per `AttendanceAdminClient`'s own contract), so
  the occurrence itself is the fact the relationship should be built from, exactly the way ADR-0012
  already builds `TrustSignalIssued` from it rather than from a separately-declared state.
- Decision: a **new, append-only, platform-scoped entity `TeacherClientAct`** (`Relationships.Domain`,
  `IPlatformOwned`, no `TenantId`) — one immutable row per (teacher, client, occurrence). No
  `ClientRelationshipEdge`, no `Link`/`Unlink` lifecycle: "the relationship" is a **derived read** over
  the chain, never a stored state, mirroring ADR-0012 decision 4 at this smaller scale.
  ```
  TeacherClientAct                                   // IPlatformOwned, append-only, never mutated
    Id            : TeacherClientActId
    TeacherId     : PlatformActorId
    ClientActorId : PlatformActorId   // opaque; bare — no (TenantId, ClientId) VO needed, see below
    EdgeKind      : ActRole           // Teacher | Host — never Student (EDGE-001/DEC-042 analogue)
    OccurrenceRef : Guid              // opaque = ActOccurrenceId.Value; never FK-joined, no TenantId
    OccurredAtUtc : DateTimeOffset
    Unique index: (TeacherId, ClientActorId, OccurrenceRef) — idempotent append on handler retry
  ```
  The client side needs **no** `(TenantId, ClientId)` VO (superseding the first draft's `ClientRef`):
  a sealed occurrence's participants are already `PlatformActorId`-resolvable, so a bare
  `PlatformActorId` is sufficient and matches `TeacherStudentEdge.StudentId`'s existing shape exactly.
  - Trigger — **closes what the first draft left as Open Question 1**: `ActOccurrence.Seal()` raises
    `OccurrenceSealed` (Attendance, tenant-scoped, already shipped); a **`Relationships`-owned**
    `IOutboxEventHandler`-composed Web handler (never a direct Attendance→Relationships call, never a
    project reference between the two) reads the sealed occurrence's parts, partitions them into
    `{Host, Teacher}` vs `{Student}` (the same partition `TrustEligibilityLedgerComposer` already
    performs), and appends one idempotent `AppendTeacherClientActCommand` per teacher-side/student-side
    pair. Never Student↔Student (INV-REL-006 below).
  - New invariants, continuing the `Relationships` module's family (`INV-REL-002` was highest before
    this decision): **INV-REL-003** (isolation-by-construction) — the query resolving a teacher's
    relationships joins only on `TeacherId`; no code path accepts a bare `TenantId`. **INV-REL-004**
    (no PII) — a row carries zero PII by construction (two opaque ids, an opaque occurrence ref, a
    timestamp); any display name lives on the pre-existing `StudentProfile` entity, never on the chain
    row. **INV-REL-005** (survives tenant-relationship end) — `TeacherClientAct` rows carry no
    reference to `StudioCollaboration` at all, so ending a collaboration or any tenant-side change
    cannot even reach them to rewrite — stronger than a "must not mutate" rule on a row that could be
    reached. **INV-REL-006** (no student↔student rows) — a row's two sides must come one from
    `{Host, Teacher}` and one from `{Student}` of the same sealed occurrence; enforced at the
    composing handler, mirroring DEC-042/EDGE-001's partition rule.
  - New event: `TeacherClientActRecorded(TeacherClientActId, TeacherId, ClientActorId, EdgeKind,
    OccurrenceRef, OccurredAtUtc)`, raised on append, for future read-model projections (the query
    below can also be satisfied by a direct group-by, so this is for parity with the module's existing
    event style, not a hard requirement).
  - "Unlinking" has no natural meaning under an append-only chain — history is never rewritten
    (ADR-0012's own rule). Recommended replacement: a separate, mutable, teacher-only
    `TeacherClientVisibility(TeacherId, ClientActorId, Hidden)` preference that filters the *query*
    result, never touches a `TeacherClientAct` row. Flagged as Open Question 4 below for exact UX.
- Alternatives rejected, so they are not re-proposed:
  - **The first draft's own shape: a single mutable `ClientRelationshipEdge` with `Link`/`Unlink`.**
    Rejected by the owner's correction — conflates "a relationship exists" (which should be derived)
    with "an act occurred" (a fact), the exact anti-pattern ADR-0012 decision 4 already forbade for
    occurrence vs. trust-movement at the larger scale.
  - **The first draft's `ClientRef(TenantId, ClientId)` opaque VO for the client side.** Rejected on
    rereading the code: no sealed occurrence can produce a participant without a `LinkedActorId`, so
    the chain never needs a tenant-joinable identity for the client side at all.
  - **Make `Client` platform-scoped, or otherwise not `ITenantOwned`.** Still rejected — breaks the
    hard, shared-database tenant-isolation invariant every module relies on (`AGENTS.md`). `Client`'s
    subject is never a platform actor, the opposite shape from the three recorded exceptions
    (`PractitionerProfile`, `Subscription`, `PaymentProviderConnection`).
  - **Add `PlatformActorId TaughtByActorId` directly on `Client`.** Still rejected — one client can be
    taught by more than one teacher over time across many acts; a scalar cannot express a chain.
  - **Reuse `TeacherStudentEdge` by relaxing `StudentId` to accept an unregistered client, or by
    folding many-acts data into its single establish/sever lifecycle.** Still rejected — that
    aggregate's whole model (channel-right, `RelationshipChannelRevoked`, `StudentProfile` symmetry)
    assumes a registered actor and a single mutable edge; conflating it with an append-only chain would
    make `Sever()` ambiguous about whether it retracts history, which it must not.
  - **Extending `TeacherStudentEdge` to also record studio acts.** Rejected for the same reason: it is
    a single mutable edge, the shape just rejected for this case.
- What this does and does not deliver on the landing promise: it does **not** hand the teacher a raw
  exportable contact list — that would mean extracting a studio's GDPR-consented data with neither the
  studio's nor the client's own consent, the anti-capture doctrine (DEC-032) turned the other
  direction. What it delivers is a durable, teacher-owned, tamper-evident **record that a relationship
  was built** — that they taught this person, since when (min `OccurredAtUtc`), how often (row count),
  across how many studios — that survives leaving any studio, plus a reconnection path once the client
  independently registers. **The landing/`/pricing`/FAQ copy needs correcting to reflect this** (closer
  to "your relationship with your students stays with you" than an implied contact-list export) if not
  corrected as part of #4546 itself — recorded here, not decided, since copy is not an engineering call.
- Display name: reconsidered under the chain model. No new snapshot field on `TeacherClientAct` — the
  module already has `StudentProfile` (`Relationships.Domain.Aggregates`), a platform-scoped,
  first-seen name snapshot keyed by `PlatformActorId`, already provisioned by the parallel no-studio
  flow (`AddEventParticipantToClientBaseCommand` → `StudentProfile.Provision`). The studio-derived
  handler should provision the same entity, idempotently, alongside the first `TeacherClientAct` row
  for a given `ClientActorId`, rather than inventing a second snapshot — this also unifies the erasure
  story (scrubbing on `ClientDataErased` touches `StudentProfile`, never the immutable chain). Whether
  reusing `StudentProfile` across the no-studio and studio-derived paths is the right privacy boundary
  is Open Question 1 below, not decided here.
- Convergence with the no-studio `ClientBase` flow (`TeacherStudentEdge`) is a genuine open design
  question now, not a deferred technical blocker as the first draft framed it — see Open Question 5.
- **Owner ruling, 2026-08-27 — agreed with all six proposals as put to them:**
  1. **`StudentProfile` is NOT reused for studio-derived clients.** A separate, unshared name snapshot
     backs the studio-derived side — a client never explicitly chose platform-wide visibility, only
     studio-local consent, so the two must not be folded into one public identity by default.
  2. **A second enforcement point for INV-REL-006 is required** — the domain layer (the point where a
     `TeacherClientAct` row is constructed) guards against a student↔student pair itself, not only the
     composing Web handler, mirroring ADR-0012 decision 3's defense-in-depth for the analogous
     trust-signal case.
  3. **The outbox-vs-participant-initiated restriction does NOT extend to `TeacherClientAct`.** This
     store is relationship metadata, not an economically consequential trust score (unlike
     `TrustLedger.AppendActEntry`, #4370) — an outbox-driven append on `OccurrenceSealed` is the
     decided mechanism, not a background-caller violation.
  4. **Visibility/hide is per-client**, not a coarser toggle. Affects only the teacher's own view of
     `GetClientRelationshipsForTeacherQuery`'s result; no other surface is touched.
  5. **A studio-derived joint act does NOT establish or refresh a `TeacherStudentEdge`.** The two stay
     deliberately separate — `TeacherStudentEdge` carries the channel-right (a registered, consented
     platform relationship), and a studio act must never manufacture the appearance of that right.
     Convergence, if ever wanted, is a distinct future decision, not a side effect of this one.
  6. **Landing/`/pricing`/FAQ copy correction is filed separately**, not folded into #4546's engineering
     scope — filed as **#4576**, blocked-by #4546 (do not start until the mechanism ships).
- Implementation is #4546, shipped: `TeacherClientAct`/`TeacherClientProfile` (Relationships.Domain),
  `AppendTeacherClientActHandler`/`SetTeacherClientVisibilityHandler`/
  `GetClientRelationshipsForTeacherHandler` (Relationships.Application), and
  `OccurrenceSealedTeacherClientActHandler` — the `IOutboxEventHandler` on `OccurrenceSealed` that
  composes Attendance's sealed parts (confirmed: `GetActOccurrenceQuery` exposes `Parts` queryable by
  `OccurrenceId`, per the working assumption above) with CRM's `IClientRepository.FindByLinkedActorAsync`
  for a best-effort first-contact label. The teacher-facing READ/toggle UI has no caller yet — filed as
  **#4577**, not blocking, same pre-existing gap as `GetStudentsForTeacherHandler`'s own unbuilt surface
  (`OrphanedHandlerGuardTests.KnownOrphans`). `ClientDataErased`'s scrub-on-erasure wiring
  (`TeacherClientProfile.ScrubOnClientDataErased`, method shipped) has no consumer yet either: the event
  as raised today (`ClientDataErased(TenantId, ClientId, now)`) does not carry the erased client's
  `PlatformActorId`, so nothing can resolve which profile to scrub from it alone — a follow-up, not
  filed as of this entry.

---

## DEC-098
- Title: `HostLease` — the temporary host role is a consent-gated, time-bound grant in `Leasing`, not an
  extension of `StudioCollaboration`
- Status: Decided (engineering shape, inside the commercial shape DEC-094 rules 2 and 5 already ruled)
- Priority: P1
- Owner: Tesseract (design, 2026-08-27, answering #4548 — the shape DEC-094 explicitly left open, sibling
  of DEC-096/#4547).
- Related: DEC-094 rules 2/4/5/6 (hoteling — a teacher holding a temporary host role, and the reason
  rent is recorded-only), DEC-096 (`RentCharge`/`Leasing` — this entry decides what the charge "arose
  under"), DEC-032 (dual identity and consent — a studio cannot claim, only propose), DEC-041 (trust
  edge kinds), ADR-0019/DEC-095 (`ConnectionOwner`/subject-VO precedent), #4543 (`SlotOwner` — what a
  granted create-right ultimately writes)
- Context: DEC-094 rule 2 says an event may be created by a host, or by a teacher holding a temporary
  host role; rule 6's contradiction list names the gap directly — `StudioCollaboration` is ongoing and
  `ClaimByPractitioner` fills a teaching seat in a slot the studio already owns, and neither is a
  scoped, time-bound grant of "you may create events here and they are yours". DEC-096 independently
  re-measured `StudioCollaboration` on 2026-08-27 and corrected the standing premise that it already
  carries day/time scope: read today it is `Id, TenantId, PractitionerActorId, ProfileId, Status,
  PorukaGranted, TargetStudioInstructorId` and nothing else (`StudioCollaboration.cs`) — no time bound,
  no hall, no rate, no create-authority. "Extend the collaboration, it already has scope" is the
  obvious first proposal precisely because that clause was believed; it is false, so extending it means
  building the entire lease inside an aggregate whose lifecycle (`Invited → Active → Paused → Ended`)
  answers a different question — do we work together, and is there poruka — not a commercial grant with
  a start and an end.
- Decision — where it lives: **a new aggregate, `HostLease`, in the same `src/Modules/Leasing/` context
  DEC-096 opened.** Rejected homes, for the same reasons DEC-096 already gives and does not need to
  re-argue: `Practitioner` owns the practitioner's identity and the collaboration relationship, not a
  venue's grant of space; `Scheduling` answers when and where an event happens, not who was authorised
  to schedule it. Putting the grant beside `RentCharge` rather than in a third location matters
  specifically because rule 5's charge and rule 2's grant are two views of one relationship: DEC-096
  already states the charge carries "the lease it arose under", so the lease and the charge that hangs
  off it living in different bounded contexts would make that field a cross-module reference. As one
  peer module referencing only `BuildingBlocks` (per DEC-096's read of the dependency graph), adding
  `HostLease` here introduces no edge the architecture tests would reject.
- Decision — the aggregate shape:
  - `HostLeaseId Id`, `TenantId TenantId` — `ITenantOwned` on the **studio granting the space**, the
    same direction DEC-096 chose for `RentCharge`: the venue is the tenant-scoped party, the grantee is
    not.
  - `PlatformActorId GranteeActorId` — the practitioner the grant is for. Unlike `RentCharge`'s
    `RentPayer`/`SlotOwner`/`ConnectionOwner` subject VOs, this is **not** generalised to `(Kind, Id)`:
    a studio does not need a grant to create events at its own venue (it is the default `SlotOwner`
    already), so the grantee of a `HostLease` is always a platform actor outside the tenant. Generalising
    a field with one real value would be exactly the "missing field" shape DEC-096's rejected
    alternatives warn against — an abstraction with no second case to justify it.
  - `HallId? HallId` — the space the grant covers; null means every hall the studio holds. Scoping to a
    hall rather than only to the tenant matters because a venue may want to lease one room to one
    teacher without granting the whole address.
  - `DateTimeOffset EffectiveFromUtc`, `DateTimeOffset EffectiveToUtc` — the time bound rule 2 requires.
  - `long RateKopecks` — the rent term, **carried by the lease, not merely referenced** (answering
    #4547/DEC-096's open DoD item directly): a `RentCharge` raised for an occurrence under this lease
    reads `RateKopecks` once, at the point the charge is raised, and copies it — the same
    fixed-at-the-moment-of-the-fact discipline `Order.Payee` uses (DEC-094 #4544) and the reason
    `RentCharge` itself stores no live `Overdue` state. A later change to the lease's rate (there is no
    mutator for it in v1 — the rate is fixed at `Propose` and does not change without ending the lease
    and proposing a new one) therefore never retroactively alters a charge already issued.
  - `HostLeaseStatus Status`: `Proposed → Active`, with `Declined`, `Withdrawn` (studio retracts before
    acceptance) and `Ended(reasonCode)` as terminals — five states, deliberately smaller than
    `StudioCollaboration`'s six (`Invited, Active, Paused, Declined, Withdrawn, Ended`). The consent
    half is copied on purpose, since both answer "has this party agreed to something" and a reader who
    already knows one lifecycle should recognise the other; `Paused`/`Resume()` is **not**, and the
    reason is the fixed window: a collaboration has no end date and pausing lets it stand idle without
    terminating an open-ended relationship, while a `HostLease` already has a natural end
    (`EffectiveToUtc`), so suspending it early has the same effect as ending it now — `Ended(reasonCode)`
    covers that case and a new lease can be proposed for whenever the venue is available again. Adding a
    `Paused` state would be a second way to say the same thing. **Expiry is not a stored transition.** Whether a lease currently authorises anything is `Status == Active && now is within
    [EffectiveFromUtc, EffectiveToUtc]` — a computed read, not a write — for the identical reason
    DEC-096 declines to store `RentCharge.Overdue`: a background job that flips state on a clock can
    disagree with the clock, and the fact is already derivable without one.
- Decision — consent direction (DoD bullet 3, DEC-032): **the studio proposes, the practitioner
  accepts**, mirroring `StudioCollaboration.Invite`/`Accept` exactly. A venue can no more impose a lease
  on a teacher than a studio can claim one via `StudioInstructor.LinkedActorId` (DEC-032); a teacher
  cannot self-grant a right to a venue's own space either, since the tenant that must accept the
  obligation to honour the rate is the one proposing it. One `Accept()` accepts the whole grant — the
  time window, the hall and the rate together — rather than splitting rate-consent from scope-consent
  into a second state machine, because no requirement asks for partial acceptance and DEC-096 leaves
  "who sets the rate" answered by this same acceptance.
- Decision — relationship to `StudioCollaboration` (DoD bullet 2): **a separate aggregate, not an
  extension**, for the reason stated in Context — extending it means building this entire shape inside
  an aggregate that already answers a different question. `HostLease` carries no reference to
  `CollaborationId`: a one-off venue rental can exist with no ongoing collaboration at all (a teacher
  renting a room for a single masterclass need never be invited as `StudioInstructor`), and a
  collaboration can exist with no lease (teaching a class the studio itself owns and pays for needs no
  grant). The two aggregates correlate by sharing `(TenantId, PractitionerActorId)`, not by a foreign
  key, matching the module-boundary discipline `RentCharge`'s opaque occurrence ref already uses.
- Decision — interaction with #4543 / `SlotOwner` (DoD bullet 4): `Leasing` does not expose a
  synchronous reader `Scheduling` calls at slot-creation time — no module in the graph reads another
  module's repository directly today; `PractitionerAvailability` is Scheduling's **own** local aggregate
  precisely so Scheduling never has to ask another module a question live. `HostLease` follows the same
  discipline: `Active`/`Ended` transitions raise domain events through the outbox
  (`HostLeaseActivated`/`HostLeaseEnded`), and a `Scheduling`-owned read model — local to that module,
  the same shape as `PractitionerAvailability` — is kept current by an `IOutboxEventHandler` in
  `src/Web` that answers exactly one question locally: is `(TenantId, ActorId, HallId, now)` currently
  leased. `CreateScheduleSlotHandler` (a future implementation slice, not this task) consults that local
  read model and, when it answers yes, passes `SlotOwner.Practitioner(actorId)` instead of defaulting to
  `SlotOwner.Studio(tenantId)` — the write DEC-094 rule 2 exists to enable. **What happens to events
  already created under the grant when it ends** (DoD bullet 1): nothing — `SlotOwner` is fixed at slot
  creation exactly as `Order.Payee` is fixed at booking confirmation (#4544), so a lease ending, expiring
  or being revoked strips no ownership already written; it only stops authorising the *next* create.
- Decision — interaction with #4547/DEC-096 (DoD bullet 5): the grant **carries** the rent term rather
  than merely referencing an externally-set price — see `RateKopecks` above. `RentCharge.LeaseId`
  (`HostLeaseId`, same-module reference, not an opaque ref, since both aggregates live in `Leasing`)
  records which lease it arose under, closing DEC-096's own forward reference to this entry.
- The **`Space` trust edge is untouched**, as DEC-094 rule 4 requires and DEC-096 already restates for
  `RentCharge`. `HostLease` raises no trust event and reads none: whether a teacher was authorised to
  create events at a venue is a commercial fact, not a reputational one, and the existing teacher↔host
  `Space` edge already carries "conditions honoured" with no change needed here.
- Alternatives rejected, with the reason, so they are not re-proposed:
  - **Extend `StudioCollaboration` with scope fields** — rejected in Context and Decision above: it
    answers the wrong question and DEC-096 already found the "it already has scope" premise false.
  - **A generic `(Kind, Id)` subject VO for the grantee** — rejected: the venue side of a `HostLease` is
    always the tenant that owns it, so there is only one real case for the other party, and DEC-096's own
    rejected-alternatives list warns against building for a second case nothing asks for.
  - **A synchronous cross-module read from `Scheduling` into `Leasing`** — rejected as inconsistent with
    the one precedent already in the codebase (`PractitionerAvailability`), which keeps a local
    projection instead precisely so no module blocks a write on another module being reachable.
  - **Storing `Expired` as a `Status` value** — rejected for the same reason DEC-096 declines to store
    `RentCharge.Overdue`: it is a reading of `Active` plus the clock, not a fact anything writes.
- Not decided here: the implementation (slice of #4542, not this task) and the exact outbox event
  payload shape, which is an implementation detail of the read-model projection described above.

---

## DEC-099
- Title: A lapsed Pro subject may not open a new online checkout, but an order already provisioned before
  the lapse stays payable
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-08-27, answering #4564 — option (в) of the three flowos-devops framed
  on the issue, with flowos-devops's own reasoning adopted)
- Related: DEC-094 rules 3/7 (a teacher pays to earn actively; the entitlement gate reads the event
  owner), DEC-095 (`ConnectionOwner` — the payee a practitioner-owned connection has no tenant for),
  #4337 (the connect-time gate this extends onto the charge path), #4544 (the order carries a fixed
  `Payee`, which is what gives rule 7 a party to read)
- Context: #4337 gates *connecting* a payment rail on Pro; #4544 then made a connection subject-owned
  and put a fixed `Payee` on the `Order`. Measured 2026-08-27: nothing on the charge path
  (`GenerateLiqPayCheckoutCommand` and the rest) reads entitlement at all, so what Pro actually prices
  today is owning a connection, once, forever — a subject who connected while Pro and has since lapsed
  keeps earning online indefinitely. flowos-devops framed three options on the issue: (а) refuse every
  checkout for a lapsed subject, including one already owed by a client; (б) leave the charge path
  ungated (status quo); (в) refuse a **new** checkout, but let an order **already provisioned** before
  the lapse still be paid.
- Decision: **(в)**. Reasoning adopted from flowos-devops's recommendation: (а) punishes the **client**,
  not the lapsed subject — a booking already confirmed carries an obligation the client must be able to
  discharge, and closing the only way to pay it stalls the money and forces the host to reconcile by
  hand. (б) leaves rule 3 an empty promise: "you pay to earn actively" degrades to "you paid once to
  connect". (в) is rule 3 read literally — new earning stops, obligations already taken on are honoured.
- Decision — which order counts as "already provisioned": **the order's existence under this reference
  at the time of the check**, not a comparison against a lapse timestamp. `OrderProvisioner.EnsureAsync`
  is idempotent by subject ref, so `GenerateLiqPayCheckoutHandler` already computes `existingOrder` before
  resolving the payee — the entitlement check therefore gates only when `existingOrder is null` (a
  brand-new obligation). This was flagged on the issue as needing confirmation ("подтверждённое до лапсу
  — рахуємо за станом бронювання на момент створення ордера, чи за датою самої події?") with a
  recommendation to use the order's own state; adopted here for the same reason given there — it is
  observable from the order alone and needs no calendar lookup.
- Decision — implementation: the charge path reads the **order payee's** entitlement (rule 7), via
  `IProEntitlementQuery` read on `ConnectionOwner.Kind` (Studio → `TenantId`, Practitioner →
  `PlatformActorId`), and refuses with the same `platform.pro_required` vocabulary `PaymentProviderConnectionsClient.ConnectAsync`
  (#4337) already uses — one refusal code across both gates. Scope stays **online-only** (rule 3): LiqPay
  has no in-person rail, so `GenerateLiqPayCheckoutCommand` needs no separate online/offline branch the
  way #4337's `ConnectAsync` needs one for PrivatBank's terminal — every LiqPay checkout this handler
  issues is, by construction, the kind of earning rule 3 prices.
- Not decided here: whether the Monobank invoice path or a future online rail needs the identical gate —
  this decision and its implementation are scoped to `GenerateLiqPayCheckoutCommand` (the issue's own
  Command/Query Scope), the only online-checkout command in play when #4544 made the payee expressible.

---

## DEC-100
- Title: Content Hub CTA blocks may ADDRESS a tenant fact (phone, schedule URL) instead of storing a
  literal copy — resolved at render time, never baked in at authoring time
- Status: Decided
- Priority: P1
- Owner: Danylo (ruling on #4590 requested this shape explicitly — rejects composing from
  `tenant.Telephone` once at provisioning time as insufficient)
- Related: #4590 (the incident — a production storefront and a Content Hub page showed two different
  phone numbers for the same studio), #4593 (this task), INV-CONTENT-001..003 (existing ContentHub
  invariants), DEC-047 (ContentHub v2 platform-scoped pages, no `TenantId`), the `TenantName`
  composition pattern already live in `PublicContentClient.GetPublishedPageBySlugAsync`
- Context: `SyntezStudioComposition.ApplyTenantPagesAsync` baked a CTA's `Url` as a literal string at
  page-creation time and never re-synced it (guarded by slug existence, fires once). The storefront
  renders `Tenant.Telephone` live. The two drifted. The owner's ruling on #4590 explicitly rejects a
  "fresher snapshot at provisioning time" fix — a CTA must be able to ADDRESS the tenant fact, not copy
  it.
- Options:
  - A: A distinct `TenantLinkCta` block type, separate from `Cta`.
  - B: A discriminated `CtaPayload` (`CtaHrefKind`: `Literal` | `TenantFact`) on the existing `Cta`
    block — same block type, same editor/renderer, extended payload (selected).
  - C: Keep `CtaPayload.Url` a bare string, encode the token as a magic prefix (`tenant:telephone`)
    with no domain-level discriminant, resolved ad hoc in the Web client.
- Decision: **B**. A is unwarranted duplication of editor/renderer/persistence for a difference that
  is only in href computation. C reintroduces exactly the stringly-typed, unguarded shape this
  decision exists to retire — a magic string is not a domain type and cannot carry an aggregate-level
  invariant.
- Decision — resolution boundary: ContentHub's Domain/Application layers stay tenant-fact-ignorant
  (no cross-module reference). Resolution happens in the Web-layer client that already composes
  cross-module read data for public rendering (`PublicContentClient`, which already resolves
  `TenantName` this way), not inside the ContentHub module.
- Decision — guard: INV-CONTENT-004 (`docs/domain/invariants.md`) — a CTA's literal href may not use
  the `tel:` scheme; a phone target must be `CtaHrefKind.TenantFact(TenantFact.Telephone)`. Enforced
  in `CtaPayload.Literal`'s factory, so no caller (composition, admin editor, a future importer) can
  reintroduce the class of bug — not merely the one file that caused #4590. A row written before this
  invariant existed still loads (`CtaPayload.ReconstituteLegacyLiteral`, Infrastructure-only via
  `InternalsVisibleTo`) rather than 500ing a page on view; it is re-validated normally the next time
  that page is saved.
- Decision — empty value: an unresolved/absent tenant fact renders as **no CTA block at all**
  (`CtaUrl = null`), never a dead `tel:` link and never a raw placeholder string.
  `PublicContentPage.razor` already omits a `Cta` block when `CtaUrl` is null, so this needed no Razor
  change.
- Decision — facts addressable now: `Telephone`, `ScheduleUrl` (the schedule/classes link — closes the
  same class of bug the `tsiny` page's legacy-slug-via-redirect comment already documented).
  `StreetAddress`/`AddressLocality` deferred — no existing CTA use-case; today they only ever appear in
  RichText prose, a separate and already-known drift problem this decision does not solve.
- Not decided here: platform-scoped (actor-owned) pages (e.g. the founder's own Content Hub page) have
  no `Tenant` to resolve a `TenantFact` CTA against, so their CTAs stay literal for now (out of this
  task's scope); and whether/how the admin `ContentBlockEditor` should gain a picker for choosing a
  tenant-fact target is a separate, docs/ui-gated UI change, not part of this decision.

## DEC-101
- Title: The platform Telegram bot's binding is actor-owned, not tenant-owned
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-08-31 — «для верификации можно завести системный бот», answering the
  blocker #4788 hit and deliberately did not work around)
- Related: ADR-0005 (specified this bot and deferred its config model), DEC-011 (`PractitionerProfile`),
  DEC-095 (`ConnectionOwner`), FlowOS#4823, FlowOS#4788

### The decision

`PlatformTelegramBinding` is **`IPlatformOwned`** — it carries a `PlatformActorId` and **no `TenantId`**.
It is the fourth recorded exception to "every entity and aggregate must implement `ITenantOwned`", and it
is added to that list in `AGENTS.md` in the same change, because a hard invariant with undocumented
exceptions is not an invariant.

### Why the tenant binding could not simply be widened

`TelegramIdentityBinding` is unique on `(TenantId, TelegramUserId)` and every query filters `TenantId`
first — deliberately, and documented as such in `docs/architecture/telegram-identity-binding.md`: the same
Telegram account may be a client of several studios, and each of those relationships is genuinely its own.

The platform bot has no such relationship to scope. It speaks to a **person**, before and regardless of
any studio — which is exactly the shape DEC-011 already recorded for `PractitionerProfile`: *an aggregate
whose subject may be a person rather than a studio cannot be tenant-owned, because a platform actor has no
tenant.* Widening the tenant binding would put a null in the column its uniqueness and every one of its
queries depends on.

### Why this is not a new architectural decision

**ADR-0005 already ratified it** and deferred only the model: *"Platform bot — FlowOS-operated, single
instance, config is platform-scoped (no `TenantId`) … Webhook path does not carry a tenant token. Identity
binding is `PlatformActorId`-scoped. Platform bot config model is defined when Telegram feature work
begins."* This entry is that clause coming due, and exists because ADR-0005 predates the exceptions list —
so the entry was genuinely missing rather than merely unrepeated.

### What forced it now

Phone verification (#4788). The only channel that costs nothing is a contact shared with a Telegram bot,
which Telegram itself vouches for — but every bot in the product belonged to a studio, and a person
registering belongs to no studio yet. So a phone could be made **mandatory** at registration and not
**verified** there, and #4788 ships its booking gate switched off for exactly that reason: a studio with no
bot configured would leave its clients no way past it.

### The code and the binding are one aggregate

Unlike the tenant flow's `TelegramLinkCode` / `TelegramBindingAdoptionCode` pair. Those are two entities
because the two sides learn who the person is at different moments — the bot holds a chat with no name for
it, the web holds a name with no chat. Here the web mints the deep link while the person is **signed in**,
so the actor is known before the code exists, and a separate code entity would carry exactly one field the
binding does not already have. Splitting it would copy the shape of the tenant flow without its reason.

### One Telegram account at a time, and why that is a domain rule rather than a UI nicety

Activating a binding **revokes the same person's older active ones**. Without that, every Telegram account
someone ever bound keeps indefinite power over their FlowOS account: a contact share resolves by Telegram
*account*, and confirming **replaces** the stored number — so an account they stopped using, or one another
person retains, could silently change their verified phone months later. `Revoke` is idempotent and erases
nothing: it is supersession, so the history stays readable.

This was **found in review, not in design** — the repository port had a `FindActiveByActorAsync` that was
implemented and called by nobody, which is what a designed-but-unwired step looks like from the outside.

### Not decided here

Whether the platform bot later **sends** anything (ADR-0005 anticipates practitioner personal DMs, and the
owner expects messaging «позже»). It does not change this decision: ADR-0005 specifies an actor-scoped
binding *and* an eventual sending job, so the two were never in tension. A sending platform bot reuses this
binding — which already stores the chat id, because a bot that cannot answer is indistinguishable from a
broken one (#4788).

---

## DEC-102
- Title: Constitution Article II.2 is amended — discovery ranks by relevance, not by Довіра; recorded as an Article II.7 amendment rather than a silent edit
- Status: Decided (documentation correction of a rule a ratified decision had already overturned)
- Priority: P2
- Owner: Zenbook (correction, 2026-08-31, on #4852) — recording an amendment the project had **already
  made** in DEC-035 and never carried into the constitution. No new product decision is taken here.
- Supersedes: nothing. It **corrects** Article II.2's mechanism sentence to match DEC-035.
- Related: DEC-035 (trust is non-operational; the feed is relationship-driven, never trust-ranked),
  DEC-022/DEC-029 (the opaque ledger), Article II.1 (Довіра will never be sold), Article II.7 (amendment
  procedure), `docs/product/trust-mechanism-spec.md` (telos), `docs/product/trust-economy.md`.
- Context: Article II.2 read *"Discovery and ranking are driven by Довіра — earned acts, not paid
  placement."* DEC-035 (2026-06-16) decided the opposite mechanism: **trust is non-operational by
  design** — formative and structural, "never a gating/ranking lever" — and discovery "ranks by
  relevance, not Довіра". DEC-035 issued a doc fix naming exactly one file,
  `practitioner-first-blueprint.md` §8, and that file **was** corrected (measured 2026-08-31: its
  `SearchPractitioners` row reads "ranked by **relevance** … **not** by Довіра"). The constitution
  carries the same rule and was never touched, so for ten weeks **the highest standard in the project
  stated a rule a ratified decision had overturned**, while the subordinate document stated the
  correction.

  That asymmetry is the finding, not a footnote: a DEC's `Impacted Docs` field was **filled in and
  complete-looking** and still missed the governing document. The mechanism did not fail by being
  skipped — it failed by being answered from the file the author happened to be holding. See
  `documentation-governance.md` → *Drift detection* for what was adopted in response and what was
  deliberately declined.
- Decision: Article II.2's **promise is unchanged and unweakened** — actors are never ranked by
  willingness to pay. Only its **mechanism sentence** is corrected: discovery and ranking are driven by
  **relevance** (discipline, place, time, existing relationship), and Довіра is explicitly named as
  *not* a ranking input.
- Why this strengthens rather than relaxes Article II: the original sentence made trust a discovery
  lever, which is precisely how a trust signal becomes a **shopping signal** — something to be
  optimised for, farmed, and eventually traded. Article II.1 refuses to sell Довіра; ranking by it
  re-functionalises it into the asset II.1 protects, by a route II.1's own words do not cover. The
  amended text closes that route.
- Article II.7 compliance, stated because II.7 is the article that governs this edit:
  - **Documented rationale** — this entry.
  - **Public record** — issue #4852 and the PR that carries this change.
  - **Why the change serves the people the platform exists for, not revenue** — it removes an incentive
    to accumulate trust *in order to be found*, which is the incentive that turns a formative mirror
    into a scoreboard. It has no revenue consequence in either direction: nothing about it is
    purchasable before or after, and no paid feature gains or loses reach.
- Consequences:
  - No code change. Discovery already ranks by relevance; there has never been a trust-ranked query
    (`SearchPractitioners`, per DEC-035 and the blueprint row above).
  - Any future proposal to rank by Довіра now contradicts the constitution explicitly rather than
    finding support in it, and needs its own Article II.7 amendment to proceed.
- Risks if Delayed: n/a — applied.

---

## DEC-103
- Title: DEC-090 re-opened — its "HEAD is clean" premise was false; the scan's PII gap noted separately
- Status: Decided
- Priority: P2
- Owner: Danylo (re-opened on #4870, following DEC-090's own instruction to re-open rather than amend
  when new information changes the risk profile)
- Supersedes: nothing in DEC-090's decision itself. It corrects the premise DEC-090 was decided against.
- Related: DEC-090, #4178, #4183, #4870
- Context: DEC-090 accepted "no history rewrite" on two premises: (1) HEAD was clean — the three #4178
  identifiers were redacted everywhere in the working tree, and only history still carried them; (2) a
  targeted `git log -S` scan plus a full-history `gitleaks` run over that value set found nothing rising
  to secrets/PII severity. #4870 found premise (1) false: the staging host IP and the team chat id were
  present again in HEAD, in `.claude/hooks/flowos-edit-guard.test.py` — not carelessness but a mechanism
  gap, `flowos-edit-guard.py`'s internal-identifier rule applied only to files ending `.md`, so a `.py`
  fixture was invisible to both the author-time guard and the pre-commit `--scan` gate. Neither DEC-090's
  history scan nor the guard could have caught this: the scan searched history, not HEAD, and the guard
  didn't look at `.py` files at all.
- Decision: **DEC-090's history-rewrite conclusion (accept as-is, no `git filter-repo`/BFG) is
  unaffected and stands** — the corrected premise changes the working-tree finding, not the
  cost/benefit case against rewriting history, which was never contingent on the extra HEAD instance.
  What changes is the **HEAD claim itself**: "the identifiers stay redacted at HEAD per #4178" (DEC-090's
  Impacted Docs line) was true only until the .py fixture reintroduced them, and is corrected here to:
  the guard is now widened past `.md` (this issue's fix, `.claude/hooks/flowos-edit-guard.py` +
  `.githooks/pre-commit.ps1`) so a non-.md leak at HEAD is caught going forward, both at author-time and
  at commit-time.
- The scan's separate, unaddressed gap: **DEC-090's `gitleaks` sweep was never asked to look for personal
  data of third parties** — it scanned for the three named #4178 identifiers (a host address, two chat
  ids) and for generic secret patterns. A PII scan is a different question with a different method
  (name/email/phone patterns, not entropy-based secret detection) and was out of scope for #4183/DEC-090
  by design, not by oversight discovered here — noted so a future reader doesn't read DEC-090's clean
  `gitleaks` result as having covered PII, which it never claimed to.
- Impacted Docs: `docs/domain/decision-log.md` (this entry); `.claude/hooks/flowos-edit-guard.py`,
  `.claude/hooks/flowos-edit-guard.test.py`, `.githooks/pre-commit.ps1` (the mechanism fix, #4870).
- Risks if Delayed: n/a — applied. A future PII-specific history scan remains open work, not committed
  to by this entry.
- Next Action: close #4870 citing this entry; a PII-specific scan, if ever undertaken, gets its own DEC.

---

## DEC-104
- Title: DCO bridge is prepared so external contributions are not gated on the constitutional CLA's
  lawyer drafting; conversion path recorded as an operational plan, not a legal conclusion
- Status: Decided
- Priority: P2
- Owner: Tesseract (#4855, under Epic #1080)
- Supersedes: nothing. It implements the "prepare the bridge" instruction in Epic #1080 and does not
  reopen the a-versus-b choice `docs/product/licensing-and-monetization.md` §17 defers to a lawyer.
- Related: #1080 (Epic), #4855, §17 (Open Core Architecture — Constitutional CLA), constitution
  Article II.5, `DCO.md`, `CONTRIBUTING.md`
- Context: §17 names two options for the civic-org sub-question — (a) constitutional CLA now, naming a
  future entity, or (b) a DCO bridge now that converts to the constitutional CLA on registration — and
  states this is a lawyer call, not decided here. §17 also states plainly that a DCO "does NOT collect
  rights, so the governance transfer remains impossible." Meanwhile attracting contributors through a
  public repository is a live plan (#4855) that today terminates at a legal step nobody has started.
  This entry prepares option (b)'s mechanics — text, mechanical enforcement, contributor-facing
  explanation — so it is ready to use the moment the lawyer call lands on (b), without making that call.
- Decision:
  - The DCO (`DCO.md`, standard 1.1 text) is adopted as the **interim** sign-off requirement for kernel
    contributions, enforced mechanically by the `.github/workflows/dco.yml` `dco` check: a commit
    without a `Signed-off-by` trailer fails the check.
  - Every DCO-signed contribution is, and remains, Apache 2.0 (constitution Article II.5) regardless of
    which instrument later governs it — this is unaffected by the CLA question, since the DCO already
    grants the project everything Apache 2.0 itself requires to use, modify, and distribute the
    contribution as kernel code.
  - What the DCO does **not** secure is the specific, additional right the constitutional CLA exists to
    collect: the ability to transfer governance of that contribution's rights to the future civic
    organisation on terms bound to the constitution (§17). That gap is real and is not closed by this
    entry.
  - **Conversion path (operational plan, not a legal conclusion — subject to the lawyer's confirmation
    per #1080's open sub-question):** if the lawyer call selects option (b), contributions made during
    the DCO-bridge period are carried forward by (i) asking each bridge-period contributor to
    re-affirm under the constitutional CLA once it is executed and the civic organisation is
    registered, on a best-effort basis; (ii) any contribution whose author cannot be reached or declines
    remains covered by its original Apache 2.0 grant — still open forever per Article II.5, but without
    the collective governance-transfer right the CLA adds. This plan does not itself decide (a) vs (b);
    if the lawyer call selects (a) instead, this entry's DCO mechanism still stands as the bridge used
    until the constitutional CLA is in effect, and the conversion-path text above does not apply.
  - The a-versus-b choice remains explicitly deferred to the lawyer call tracked in Epic #1080; nothing
    in this entry or in `DCO.md`/`CONTRIBUTING.md` presents the DCO as a substitute for that CLA.
  - Making the `dco` check a **required** GitHub branch-protection status check (so an unsigned commit
    cannot be merged even by an admin bypass) is a separate, explicit GitHub-settings mutation this
    entry does not perform — per `AGENTS.md` → *Mutation safety rules*, that change needs the owner's
    `--confirm`, proposed alongside PR #4855's review rather than applied silently.
- Impacted Docs: `DCO.md` (new), `CONTRIBUTING.md` (new "Contributor sign-off (DCO)" section),
  `.github/workflows/dco.yml` (new), this entry.
- Risks if Delayed: low — no external contribution is pending today; the risk is only that the project
  keeps attracting contributors (#4855's stated motivation) while still terminating at an unstarted
  legal step.
- Next Action: close #4855 citing this entry; request the owner's explicit `--confirm` to add `dco` as
  a required branch-protection status check once the workflow has run green at least once on a real PR.

## DEC-105
- Title: "The studio's audience" (reverse roster visibility) is the studio's `FollowEdge`
  follower set — not tenant CRM clients, bookings, or storefront visitors
- Status: Decided
- Priority: P2
- Owner: Danylo (owner call via #4906 domain-design review), recorded by Zenbook
- Supersedes: nothing. It is the first definition of "studio audience" in this codebase; the term did
  not exist as a domain concept before #4906.
- Related: #4906 (Feature), #4334 (Epic), ADR-0010 (Relationships Platform Context), ADR-0016
  (`FollowEdge` / `FollowedRef`), RES-009 (teacher↔student link is platform-owned, not
  tenant-owned), DEC-032 (`StudioCollaboration` acceptance implies public/bookable slots)
- Context: #4906 asks for a reverse visibility edge — a studio's own audience should see a guest
  teacher it hosts via `StudioCollaboration`, turning the one-directional roster (teacher brings
  students) into an audience exchange (studio also brings something). The issue states explicitly
  that what counts as "the studio's audience" is undecided and non-trivial: a teacher's audience is
  an explicit subscriber graph, but a studio has several candidate sets with different consent
  shapes — tenant subscribers, CRM clients with active bookings, or storefront visitors.
  Domain-design review (`flowos-domain-designer`, 2026-09-02) found that `Relationships.FollowEdge`
  (ADR-0016) already generalises "followed" via `FollowedRef { Kind: Actor | Studio, Id }`, so
  `FollowedRef.ForStudio(TenantId)` is an existing, shipped, consent-shaped "pull-subscribed to a
  studio" edge — the same aggregate, same consent path (`EstablishFollow`/`Sever`, owner-only) as
  teacher-follow. `FollowedStudiosFeedSource` already composes "for every studio I follow → every
  open slot at that studio" with no filter on who the instructor is, so a guest teacher's slots
  already reach that audience today, with zero domain change.
- Decision:
  - **The studio's audience is the set of platform actors holding an active `FollowEdge` with
    `Followed = FollowedRef.ForStudio(tenantId)`.** This is deliberately symmetric with a teacher's
    audience (`FollowedRef.ForActor`) and deliberately excludes tenant CRM clients, actors with
    bookings, and anonymous storefront visitors — none of those are pull-subscribed platform
    identities, and deriving audience from booking/act history would repeat the anti-pattern RES-009
    already rejects for the teacher↔student edge (the studio holding the evidence of the
    relationship, not the platform).
  - A "guest teacher" at a tenant is a derived fact, not new stored state: a `StudioInstructor`
    whose `LinkedActorId` corresponds to a practitioner holding an **Active** `StudioCollaboration`
    at that tenant (set via `CollaborationActivated` → `CollaborationActivatedInstructorRosterHandler`).
  - **Acceptance criterion "guest teacher is visible to the studio's audience in the feed" is
    already satisfied by shipped code** (`FollowedStudiosFeedSource` + `DiscoveryFeedSource`,
    verified by reading `src/Web/FlowOS.Web/Feed/DiscoveryFeedSource.cs` and
    `FollowedStudiosFeedSource.cs`) — no new aggregate, entity, value object, or domain event is
    added by this decision.
  - **Pull-only / manual-subscription limits are satisfied by construction, not by a new invariant**:
    studio-audience membership uses the same `FollowEdge` mechanism as teacher-follow, created only
    by the follower's own action (ADR-0016 §4). No separate code path here could get consent wrong.
    A guest teacher's slots are attributed at all only because the teacher already consented by
    accepting the `StudioCollaboration` (DEC-032); this decision republishes already-public,
    already-consented data into an already-consented follower list — it does not add a new consent
    surface for the teacher.
  - **Explicitly out of scope for this decision** (open questions, not decided here — see #4906):
    whether passive feed presence is sufficient or an active notification fan-out on
    `CollaborationActivated` is expected (would need a new `IOutboxEventHandler` and a reverse-index
    query, `GetFollowersOfStudioAsync(TenantId)` — materially larger, its own Task); and whether a
    guest teacher needs a distinguishing "guest at" badge in the feed (a UX/product call needing its
    own `/frontend-ux` pass and canon touch, not decided by this entry).
- Impacted Docs: this entry; `docs/architecture/domain/practitioner-client-relationship-blueprint.md`
  gets a pointer to this decision so the studio-audience/guest-teacher composition is not re-derived
  from source by the next reader.
- Risks if Delayed: low — the underlying mechanism already ships; delay only means #4906 stays open
  on an already-satisfied acceptance criterion for no domain reason.
- Next Action: close #4906 citing this entry (acceptance criteria satisfied by existing shipped
  behaviour, formalized here); file the notification-fan-out and guest-badge open questions as
  separate issues only if the owner wants that scope pursued.

## DEC-106
- Title: The studio-facing value of the visibility mechanism — a teacher's own students see a
  studio because they follow the teacher, not because they follow the studio
- Status: Decided
- Priority: P2
- Owner: Danylo (via #4851, sourced from a `flowos-marketing` measurement port, syntez-rnd
  2026-08-31/09-01), recorded by Zenbook
- Supersedes: nothing. This is the first ratified statement of the mechanism; it existed only as
  code and as a private-repo growth memo before this entry.
- Related: #4851 (this task), #4334 (Epic), DEC-094 (hoteling — primary customer and rent framing
  this entry does not reopen), DEC-105 (the reverse direction — a studio's own audience seeing a
  guest teacher via `FollowedRef.ForStudio`), DEC-093 (studio subscription pricing, ×3 over
  practitioner, ruled on scale not on a named feature difference), RES-009 (teacher↔student bond is
  platform-owned), `docs/product/target-audience.md` §Acquisition, `GetStudentFeedQuery.cs`
- Context: a grep across `docs/` and every issue, open and closed, found no statement of the form "a
  teacher who runs an event in a studio raises that studio's visibility for the teacher's own
  students" — the nearest hit, `mission.md` L74-75, is about a studio giving an emerging
  practitioner their first opportunity (trust multiplier), not about audience reach. The mechanism is
  nonetheless fully built and deliberately cross-tenant: `GetStudentFeedHandler` resolves a student's
  followed teachers to `StudioInstructor` rows by `LinkedActorId`, and
  `IScheduleSlotRepository.GetBookingOpenByInstructorIdsAsync` carries no tenant predicate — a slot
  reaches the feed of every student following that instructor, in whichever tenant the slot was
  opened. `DEC-094` records the opposite-sounding but not-contradictory frame: the teacher is the
  primary customer, the studio rents out space. Neither document explains what a studio gets for its
  ×3 subscription price (DEC-093 L49-51 justifies the multiplier by scale, not by a named right or
  feature); a `src/**` sweep for `SubscriptionSubjectKind.Studio` finds zero permission gates keyed
  on it. The visibility a hosted teacher's own following brings is the only studio-facing answer
  that exists in the system today.
- Decision:
  - **When a teacher with an established following runs an event at a studio, that event is pulled
    into the feed of every student who follows the teacher — regardless of which studio the event is
    at.** This is the studio's visibility benefit: hosting a teacher who has students exposes the
    studio (as the event's venue) to an audience the studio did not itself build. The mechanism is
    `GetStudentFeedQuery` / `GetBookingOpenByInstructorIdsAsync`, already shipped, unconditional on
    tenant.
  - **Two honest limits, stated alongside the benefit, never omitted from it:**
    1. **Pull-only.** No outbox handler reacts to a slot's publication to notify a follower; a
       student must open their own feed to see it. There is no push telling anyone "your teacher is
       teaching."
    2. **Follow is manual and rare.** No edge is created automatically after a session; a student
       becomes an audience member only by finding and tapping "Стежити" in one of three UI surfaces.
       The teacher's own-following that a studio can reach is therefore the subset of that teacher's
       students who both registered on the platform **and** manually followed — at product launch,
       close to zero. The mechanism is real and already-built; its yield on day one is not.
  - **Relation to DEC-094, made explicit so this entry cannot be read as reopening it:** the teacher
    remains the primary customer and the studio still only rents out space (DEC-094 rule 1: the event
    owner takes the payment). This entry does not make the studio a co-owner of the audience or of
    the event. It names a **derivative, secondary benefit that flows to the studio as a side-effect**
    of hosting a teacher who has one — the studio's gain is reach, not revenue or ownership, and nets
    to zero if the teacher has no following, which is consistent with "the practitioner is what the
    network is built on," not a competing claim to it.
  - **Not decided here:** whether this mechanism justifies the studio tier's current ×3 pricing
    multiplier — that is DEC-093's ruling to revisit, not this entry's. This entry only establishes
    that the mechanism is the ratified answer to "what does a studio get," so that question can be
    evaluated against a named thing rather than against nothing.
- Impacted Docs: `docs/product/target-audience.md` §Acquisition gets a pointer to this entry so the
  studio side of acquisition is findable next to the practitioner side already written there.
- Risks if Delayed: low for the mechanism itself (already shipped, unaffected by documentation
  timing) — but every day the studio pricing tier goes unexplained in writing is a day the ×3
  multiplier has no answer on record if asked.
- Next Action: close #4851 citing this entry. If the owner wants the pricing-justification question
  (DEC-093's multiplier) revisited in light of this mechanism's near-zero launch yield, file that as
  its own issue rather than reopening it here.

## DEC-107
- Title: The venue-less event stays a product goal, but it is the same event spine with the venue made
  optional — not a second, tenantless booking flow
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-02, answering #4921's first acceptance criterion), recorded by
  Tesseract
- Related: DEC-094 (hoteling — rules 1/2/7 name the EVENT OWNER, and contradiction 1 "ScheduleSlot has
  no owner"), DEC-097 (the append-only `TeacherClientAct` chain, and owner ruling 5 — a studio-derived
  act must not establish a `TeacherStudentEdge`), DEC-032 (the consent principle), DEC-011
  (`PractitionerProfile` is platform-scoped), INV-REL-002, #4921 (the Feature that put the question),
  #4543 (`SlotOwner`, shipped), #4952 (the venue-less slot), #4953 (the teacher's own «Мої учні» space)
- Context: `AddEventParticipantToClientBaseHandler` is the single recorded writer of the no-studio
  portable ClientBase path (INV-REL-002/DEC-032) and has had no caller since it was written (#2559).
  #4908 established why: the no-studio event/booking flow it needs does not exist — the whole event
  spine is tenant-scoped, and the tenant-scoped analogue `ResolveOrCreateLinkedClientCommand` is
  reached from nine product call sites with no tenantless counterpart anywhere. Since DEC-094 moved the
  economics to hoteling, whether the no-studio scenario is still wanted at all was an open owner
  question that preceded any design. Re-measured 2026-09-02 before this entry: `SlotOwner` already
  exists and already offers `SlotOwner.Practitioner(actorId)` (#4543, shipped), but `ScheduleSlot.Create`
  still takes `TenantId` and `HallId` positionally-required, and #4543's own comment on `ownedBy` says
  as much — "the only caller for which it would be wrong is the practitioner-created slot of rule 2,
  which does not exist yet".
- Decision:
  1. **The venue-less (outdoor / street / pop-up) event REMAINS a product goal.** Under hoteling the
     venue is a rented input, not a constitutive one — DEC-094 rules 1, 2 and 7 each name the event's
     owner and never the tenant — so an event with no venue is not an exotic case at the edge of the
     model, it is the ordinary case with one input absent.
  2. **It is NOT designed as a separate tenantless booking flow.** It is the existing spine with the
     venue made optional. The remaining gap is therefore two mandatory arguments, not a missing bounded
     context: `ScheduleSlot`'s required `TenantId` and required `HallId`. Filed as **#4952**, on epic
     #4542 as the tail of contradiction 1 whose head (#4543) already shipped.
  3. **#4921 is blocked by #4952, and stops there.** `AddEventParticipantToClientBaseHandler` keeps its
     `KnownOrphans` entry with the corrected reason: it is blocked on a slot that can exist without a
     venue, not on a flow nobody has designed.
  4. **The `TeacherStudentEdge` trio is split out — it was never blocked by any of this.**
     `EstablishTeacherEdgeHandler`, `SeverTeacherEdgeHandler` and `GetStudentsForTeacherHandler` take
     `PlatformActorId` on both sides; no tenant appears in any of their signatures, and the blueprint
     (`practitioner-client-relationship-blueprint.md` §4, "One graph, two lenses") describes them as the
     teacher's own action in the teacher's own space. What they lack is a screen, not an event flow.
     Filed as **#4953**, unblocked by #4952 and independent of it. Their `KnownOrphans` reasons, which
     pointed at the missing no-studio flow, were wrong and are corrected in the same change as this
     entry.
  5. **Who establishes the channel-right is deliberately NOT decided here** — it is deferred into
     #4953, because it is a question about that trio's design and not about tenancy. What this entry
     does fix is the reasoning that must not be repeated: DEC-097 ruling 5 forbade a studio-derived act
     from establishing a `TeacherStudentEdge` **on consent grounds, not on tenancy grounds**, so
     removing the tenant supplies none of the missing consent. A participant in a street class has
     consented no more than a participant in a studio class, and an automatic edge on participation
     stays forbidden in the venue-less case for exactly the reason it is forbidden in the studio case.
- Impacted Docs: `docs/ui/pages/me/feed/spec.md` (the «Учні» cell's pointer moves from #4921 to #4953);
  `tests/Architecture/.../OrphanedHandlerGuardTests.cs` `KnownOrphans` reasons for the four handlers.
- Risks if Delayed: none for the mechanism — nothing is running on the wrong answer today. The risk this
  entry removes is a documentary one: three handler reasons and one canon spec each named a blocker that
  does not block them, which is how an allowlist entry stops being read.
- Next Action: #4921 marked blocked-by #4952 and left there; #4953 planned independently. Revisit only
  if the owner reopens rule 1.
- **Correction (#5022, 2026-09-05):** point 3's premise — that once #4952 shipped, the remaining gap was
  "a caller/surface design, not a domain gap" — does not hold against #4952's actual implementation (PR
  #4959). `Booking.Create` and `ActOccurrence.Open`/`OpenOnSchedule` both still require a non-nullable
  `TenantId`, and #4952's own `ClassLifecycleSweeper` change explicitly skips a tenantless slot ("a
  venue-less (tenantless) slot has no tenant to anchor on ... skip rather than guess at a tenantless
  attendance model") rather than closing that gap. So no event or flow anywhere yet fires "a person
  participated in a venue-less event" — the calling-context gap point 3 assumed was closed is still
  open. Rules 1, 2, 4 and 5 are unaffected; only the "stops there" conclusion of point 3 is corrected.
  Filed as **#5126**, tail of this same decision chain, replacing #5022 in
  `OrphanedHandlerGuardTests.KnownOrphans`.
- **Ruling (DEC-119, 2026-09-05):** #5126's two acceptance criteria — the booking-surface shape and the
  ClientBase-write trigger — are decided in DEC-119: `Booking` gains a nullable-tenant `BookingSubject`
  (DEC-109's shape, not a second aggregate), and booking confirmation alone authorizes the write, not
  attendance.

## DEC-108
- Title: The studio's audience gets no separate feed entry when a guest teacher's collaboration
  activates — the slot card already carries the teacher, and Обране is a follow lens, not a
  recommendation feed
- Status: Decided
- Priority: P3
- Owner: Danylo (owner ruling, 2026-09-02, answering #4935's first acceptance criterion), recorded by
  Tesseract
- Supersedes: nothing. It closes the first of the two questions DEC-105 left open ("whether passive
  feed presence is sufficient or an active fan-out is expected"); the second (a "guest at" badge)
  stays open and is untouched by this entry.
- Related: #4935 (the Feature that put the question), #4334 (Epic), DEC-105 (the studio's audience is
  its `FollowEdge` follower set; left this question open), DEC-106 (the forward direction's ratified
  value statement), #4905 / PR #4947 (the forward-direction sibling, shipped), #4906 (closed via
  DEC-105), ADR-0016 (`FollowedRef`), DEC-032 (`StudioCollaboration` acceptance implies public slots),
  `docs/ui/pages/me/feed/spec.md` §«Обране»
- Context: #4935 proposed mirroring #4905 onto the studio's audience — a feed row
  «`<Преподаватель>` тепер веде в `<Студія>`» shown to the studio's `FollowEdge` followers. Four
  things were measured 2026-09-02 before this ruling, and three of them were not what the issue body
  assumed:
  1. `FollowedStudiosFeedSource` passes `studioFilter` and **no instructor filter** into
     `DiscoveryFeedSource` (`DiscoveryFeedSource.cs` — the filters are separate parameters, and the
     studio leg passes only one), so a guest teacher's open slots reach the studio's followers today.
     This is DEC-105's finding, re-confirmed.
  2. **The slot card is not anonymous.** `DiscoverySlotFeedItemDto` carries `InstructorDisplayName`,
     `InstructorAvatarRef` and `InstructorElement`, hydrated per teacher by `DiscoveryFeedSource`. A
     studio's follower sees **the teacher** — name, face and discipline aura — not merely "a class at
     a studio I follow". DEC-105's "already satisfied" is therefore stronger than #4935 assumed: the
     only interval left uncovered is between `CollaborationActivated` and the guest teacher's first
     published slot at that tenant.
  3. **#4905 was cheap for a reason that does not transfer.** It added no row: the followed-*person*
     row already existed and already had a no-upcoming-class fallback sub-line, so the fact took a
     slot that was otherwise spending itself on a generic placeholder (`FollowedPeopleFeedSource`,
     «Поки без занять» → «Тепер веде в …»). The studio leg has **no row to land on** — canon ratifies
     it as slot cards only (`docs/ui/pages/me/feed/spec.md` §«Обране»: followed people render as
     person cards even class-less, followed studios' *slots* render as slot cards), and the same spec
     names "a followed studio with no upcoming classes" as a legitimate renders-nothing state in the
     empty-cell reason it computes (#2781).
  4. A studio follow is reachable from exactly **one** surface — `EventDetail`'s hero action — so a
     studio's audience is built out of people who already found a class there.
- Decision:
  1. **No feed entry is added to the studio's audience on `CollaborationActivated`.** #4935 is closed
     via the second branch of its own first acceptance criterion (closed as unnecessary per DEC-105's
     existing coverage), not deferred and not blocked.
  2. **The literal mirror would have to invent a row, and the only available shape breaks the cell.**
     A studio-side row does not exist; the shape that *could* carry the fact is a **person** row for a
     teacher the follower does **not** follow. «Обране» is defined as one lens over everything the
     student follows — putting an unchosen person in it turns a follow lens into a recommendation
     feed, which is Discover's job and Discover's filter (page-canon §6c A). This is a constitutional
     objection, not a cost estimate: the cheap version is the one that is wrong.
  3. **What the studio actually gets is DEC-106's mechanism, and it is already stated.** The
     studio-facing value of hosting a teacher is the teacher's *own* following seeing the studio as
     the venue — ratified in DEC-106 and shipped. The reverse direction adds discovery of the teacher
     by the studio's followers, and measurement 2 says that already happens on the slot card.
  4. **No `IOutboxEventHandler` and no `GetFollowersOfStudioAsync(TenantId)` reverse index is
     introduced**, which #4935 also required of any implementation. Nothing here reopens
     DEC-035/036/037 (no trust delta) or DEC-093/DEC-094.
  5. **The second DEC-105 open question is NOT answered here.** Whether a guest teacher should read as
     a *guest* on those slot cards is a distinct UX/product call needing its own `/frontend-ux` pass
     and a canon touch; it remains open exactly as DEC-105 left it.
- Impacted Docs: this entry; `docs/architecture/domain/practitioner-client-relationship-blueprint.md`
  §7.1 (its closing bullet named "the two questions it leaves open" — one is now closed, and a doc
  that keeps advertising a settled question is how the question gets re-litigated).
- Risks if Delayed: none — this entry removes work rather than scheduling it. The risk it removes is
  the opposite one: #4935's body reads as an obvious cheap mirror of #4905, so the next reader would
  have started implementing before measuring that the row #4905 reused has no counterpart here.
- Next Action: close #4935 citing this entry. Re-open only if the owner rules that «Обране» should
  carry unchosen people, which is a change to the cell's definition and not to this feature.

## DEC-109
- Title: `ScheduleSlot` sheds `ITenantOwned` for a nullable `TenantId` — the venue is optional, the owner
  (`SlotOwner`) is not
- Status: Decided
- Priority: P2
- Related: DEC-107 (venue-less event stays a product goal), DEC-094 rules 1/2/7 (event owner vs. venue),
  DEC-011 (`PractitionerProfile` is platform-scoped), DEC-095/ADR-0019 (`PaymentProviderConnection`
  drops tenancy for a subject — the closest precedent, not an identical shape), #4543 (`SlotOwner`,
  shipped), #4952 (this feature)
- Context: `ScheduleSlot.Create` requires `TenantId` and `HallId` positionally. DEC-107 ratified a fully
  venue-less event as in-scope, same event spine. Neither of the two named exception patterns fits as-is:
  `IPlatformOwned` requires a type to carry no `TenantId` at all, ever, but `ScheduleSlot` is sometimes
  tenant-owned (the ordinary studio-hall case) and sometimes not; `PaymentProviderConnection`'s full drop
  of tenancy (ADR-0019) fits a subject for which `TenantId` was always redundant, but on `ScheduleSlot`
  `TenantId` is not redundant with `Owner` even today — a practitioner can already own a slot
  (`SlotOwner.Practitioner`) inside a studio's hall (`TenantId` = studio), so `TenantId` independently
  answers "whose hall/isolation scope," separate from "whose money/entitlement." Reconstructing `TenantId`
  from `Owner` would silently collapse that already-shipped distinction. The actual precedent already
  lives in this codebase: `FlowOSUser` carries a nullable `TenantId` (null for platform-scoped users, the
  same "may be a platform actor instead" shape DEC-011 carves out) and is handled as a `DeclaredExceptions`
  entry in `TenantOwnershipCoverageTests`, not via `IPlatformOwned` — it cannot satisfy `ITenantOwned`'s
  non-nullable contract as-is, and neither can a `ScheduleSlot` that must sometimes have no tenant at all.
- Decision: `ScheduleSlot` no longer implements `ITenantOwned`; `TenantId` becomes `TenantId?`, present iff
  the slot has a resolved hall/venue (`HallId.HasValue ⟹ TenantId.HasValue`, not the reverse — a studio's
  own off-site event may still carry `TenantId` with no `HallId`). `HallId` becomes `HallId?` for the same
  reason. `TenantOwnershipCoverageTests` accepts a third shape, `INullableTenantOwned`, which `ScheduleSlot`
  implements directly — the same nullable-`TenantId` shape `FlowOSUser` already carries — rather than a
  per-type name in `DeclaredExceptions`, since `DomainEventOutboxInterceptor` reads that interface to stamp
  a tenant-owned slot's events with their real tenant. `SlotOwner` (unchanged, #4543) remains the sole
  authority for entitlement/payment per DEC-094 rules 1/7; a venue-less slot (`TenantId is null`) must be
  owned by `SlotOwner.Practitioner`, never `SlotOwner.Studio` — a studio-kind owner is meaningless without
  a tenant to name.
- Consequence: Tenant-scoped reads (repository, feed, availability) treat a null-tenant slot as visible
  only through an `Owner`-scoped predicate, never a tenant-scoped query filter — mirroring ADR-0019's
  precedent for `PaymentProviderConnection`. Outbox rows for `ScheduleCreated`/`ScheduleUpdated` on a
  venue-less slot carry a null tenant (the outbox tenant column is already nullable); a tenant-owned slot's
  events still carry their real tenant via `INullableTenantOwned`. `SlotAvailabilityGuard` has no
  actor-scoped double-booking check for a fully venue-less slot yet — a known, separately tracked gap, not
  newly introduced by this change (the shipped #4543 practitioner-owned-in-a-tenant case already has the
  same exposure). `BookingPage.razor` already reads `Slot.Owner.ToPayee()` for the payment rail (DEC-094/
  #4543, shipped) — this entry does not touch that path.
- AGENTS.md: added a short second bullet under the `ITenantOwned` exceptions paragraph naming this second,
  narrower exception class (nullable-`TenantId`: `Tenant`, `FlowOSUser` via `DeclaredExceptions`, and now
  `ScheduleSlot` via `INullableTenantOwned`), distinct from the `IPlatformOwned` four.
- Impacted Docs: `docs/domain/invariants.md` (INV-SCH-HALL-001 formalized, now conditional on
  `HallId.HasValue`); `docs/architecture/domain/scheduling-booking-blueprint.md` (the "every ScheduleSlot
  is tenant-owned" line corrected); `docs/domain/events.md` (tenant-nullability on the four affected
  events); `docs/domain/commands-and-queries.md` (three new `CreateScheduleSlot` error codes).
- Risks if Delayed: none — #4952 simply cannot ship without this boundary decided; the domain model
  reflects it as of this entry.
- Next Action: none; implemented in the same change as #4952.
- **Addendum (#6480, 2026-09-28):** this decision's rule was stated for `ScheduleSlot`/`CreateScheduleSlotCommand`
  only; `CreateSlotSeriesCommand` — the batch producer that mints several `ScheduleSlot` rows sharing one
  `RecurrenceGroupId` — still declared `TenantId` non-nullable, so a venue-less recurring series ("the same
  park class every Tuesday") had no supported path even though a one-off venue-less occurrence already
  did. Extended here rather than as a new DEC because it is the identical rule applied to the series
  command's single, once-per-series resolution point (`CreatedByActorId`, #4626/#5357), not a new
  ownership model: `CreateSlotSeriesCommand.TenantId` becomes `TenantId?`; when null,
  `CreateSlotSeriesHandler` requires `CreatedByActorId` (`schedule.slot_owner_required`) and refuses a
  named `HallId` (`schedule.hall_requires_tenant`, INV-SCH-005's "hall implies tenant"); no hall lookup or
  `HostLeaseOwnership` grant resolution runs (there is no tenant to hold a grant against), and every
  occurrence the loop mints is owned by `SlotOwner.Practitioner(CreatedByActorId)` — mirroring
  `CreateScheduleSlotCommand`'s own tenant-less branch exactly. `ScheduleSlot.Create`/`CreateCore` already
  accepted a null `tenantId`/`hallId` (this decision's original scope), so no domain-layer change was
  needed — only the Application-layer command/handler boundary. `RecurringSlotsMaterialised`
  (`RecurringSchedule.MaterialiseSlots`) is a different, unrelated producer: `RecurringSchedule` remains
  `ITenantOwned` (non-nullable), untouched by this addendum, so that event's "TenantId required" stays
  correct as documented — it is never raised by `CreateSlotSeriesCommand`. `SlotSeriesOpened` already
  carried a nullable `TenantId` (#4952) and no `Owner` field, so nothing there needed to change either.
  Out of scope, explicitly: any Web client/Blazor UI for series creation — this addendum only unblocks
  the Application/Domain layer, same as #4952 did for the single-slot path before #6479 built its UI.

## DEC-110
- Title: A guest teacher's row carries an eyebrow marker («… · гість») distinguishing them from a
  studio's resident instructors in the studio's own audience feed
- Status: Decided
- Priority: P3
- Owner: Danylo (owner ruling via #4936, 2026-09-03), recorded by Zenbook
- Supersedes: nothing. Closes the second of DEC-105's two open questions (the first closed by
  DEC-108) — whether a guest teacher needs a distinguishing mark or undifferentiated presence is
  enough.
- Related: #4936 (Task), #4906 / DEC-105 (guest teacher is a derived fact: a `StudioInstructor` whose
  `LinkedActorId` holds an Active `StudioCollaboration` at that tenant), #4334 (Epic), DEC-108 (the
  sibling ruling that closed DEC-105's first question), `docs/ui/components/FlowFeedItem/spec.md`,
  `docs/ui/component-canon.md` §6
- Context: DEC-105 established that the audience-exchange the product wants — "the studio's own
  audience becomes an asset it can offer the teacher" — already reaches the audience today via
  `FollowedStudiosFeedSource` + `DiscoveryFeedSource`, with the row reading identically whether the
  instructor is a resident or a guest. #4935/DEC-108 measured that the card already carries the
  teacher's name, face and discipline aura, which narrows the remaining question to wording/form, not
  reach: should the row say *this person is a guest here*.
- Decision:
  - **Yes — a small eyebrow marker, not a badge or a new visual element.** The eyebrow (`fc-studio`,
    studio-only for a person row per canon §6) appends `" · гість"` when the instructor is a guest,
    the same "append a label" shape the booked-state row already uses (`FlowFeedItem` mockup, «…
    ви записані»). Text only, one neutral ink (`--sumi`, canon §6a-ink) — no colour, no badge, no
    second line.
  - **"Guest" is per (actor, tenant), not per actor** — a practitioner can be a resident of one studio
    and a guest at another, so `IsGuestInstructor` is computed against the row's own tenant, not
    "has any active collaboration anywhere."
  - **Scope: `DiscoveryFeedSource` only** (shared by `FollowedStudiosFeedSource`) — the two sources
    named in DEC-105 as already carrying the audience-exchange. `IEventFeedItem.IsGuestInstructor`
    defaults `false`, so every other projection is byte-identical.
- Impacted Docs: `docs/ui/components/FlowFeedItem/spec.md` (new *Guest instructor marker* section,
  `Item` API row), `docs/ui/component-canon.md` §6 (person-focus row law), `FlowFeedItem/mockup.html`
  (new example row), `PublicResource.resx`/`.uk.resx` (`Feed.GuestInstructor`).
- Risks if Delayed: none — #4936 simply does not close without this ruling.
- Next Action: none; implemented in the same change as #4936.

## DEC-111
- Title: `_archive/` and other curated historical docs are retained as-is when repo visibility flips
  to public — no pre-publish purge beyond what #4178–#4181 already covered
- Status: Decided
- Priority: P3
- Owner: Danylo (owner ruling, 2026-09-03), recorded by Tesseract
- Supersedes: nothing. Resolves the open question #4182 was filed to surface.
- Related: #4182 (Task, this decision's predicate), #1080 (Epic — Open Core & Legal Contour),
  #4178/#4179/#4180/#4181 (sibling grooming tasks — secrets/infra redaction, README drift,
  `.tmp/` gitignore coverage, license-header policy — already landed), #4183 (separate escalation,
  only if a genuine historical leak is later found), #3247/#3246 (prior initiative that curated
  `_archive/` into per-area folders with READMEs), `docs/architecture/documentation-governance.md`
  (append-only-history principle).
- Context: #4182 asked the owner to choose, before flipping `DMykhalchenko/FlowOS` from private to
  public, between (a) keeping `_archive/` and other historical docs as they stand, or (b) deleting
  specific files from the working tree (which would not remove them from git history — that
  escalation is #4183's separate scope). `_archive/` holds 58 markdown files already organized into
  `general/`, `product/`, `ui/`, `ui-drafts/` with per-folder READMEs stating "nothing here is
  deleted — it is preserved for provenance and history," consistent with the append-only-history
  principle this repo already runs on.
- Decision:
  - **Retain `_archive/` and other historical docs exactly as-is.** No working-tree deletion pass
    beyond the secrets/PII/infra-identifier redaction #4178–#4181 already performed.
  - **Rationale (owner ruling):** for an open-core project, visible provenance — how a decision was
    reached, what was tried and superseded — is a trust feature, not a liability to hide. This is
    consistent with the append-only-history principle already governing `docs/domain/decision-log.md`
    itself.
  - **Scope boundary unchanged:** this decision covers ordinary process/product history. It does not
    reach a genuine leak (secrets, credentials, PII) — #4178/#4870/#4871/#4872/#4873 already handled
    the known instances of that class, and any newly-discovered instance still escalates through
    #4183 (git-history scrub), not through this decision.
- Impacted Docs: none — this ruling changes no working-tree content, only records the choice #4182
  required before visibility could flip.
- Risks if Delayed: none — #4182 was the only thing blocked on this, and it is closed by this entry.
- Next Action: close #4182, referencing this entry as its recorded decision.

## DEC-112
- Title: A late Monobank success superseding an earlier Failed callback moves the payment to
  `RefundOwed`, never back to `Completed` — the money is real, the seat/membership it funded is not
  reclaimed
- Status: Decided
- Priority: P2
- Owner: flowos-domain-designer (design), recorded by Zenbook implementing #5060
- Supersedes: nothing. Extends INV-PAY-016's existing authority principle ("a settlement is
  authoritative; a presumption must never overwrite one") to a case that principle did not yet cover.
- Related: #5060 (Bug, this decision's predicate), #5052/#5053 (the sibling half of the same bug —
  `processing` is not a settlement — fixed first because it needed no compensation design),
  INV-PAY-016 (`docs/domain/invariants.md`), ADR-0017 (order/settlement ledger — `RefundOwed` already
  models "settled, but owed back"), `Payment.MarkCompletedByMonobankAfterFailure`,
  `MonobankPaymentSettledAfterFailure`,
  `MembershipPurchaseOnMonobankPaymentFailedHandler`/`SeatReleaseOnPaymentAbandonmentHandler` (the two
  consumers whose compensation already ran by the time a late success can arrive)
- Context: Monobank's webhook delivery is unordered, and monobank's own contract names `modifiedDate`
  as the field that disambiguates two callbacks for one invoice — FlowOS reads neither. Whichever
  terminal callback (`success`/`failure`) is *processed first* wins permanently: `MarkCompletedByMonobank`
  and `MarkFailedByMonobank` both no-op once the row is already terminal (`IsSettleable` false). So a
  stale `failure` delivered before a fresher `success` leaves the payment `Failed` and the genuine
  `success` silently swallowed — the client is charged with nothing to show and no automatic refund.
  This was deliberately split off #5052/#5053 because reversing `Failed`→`Completed` is not a status
  flip: `MonobankPaymentFailed` already has two live consumers by the time a late success can land —
  `SeatReleaseOnPaymentAbandonmentHandler` (cancels the booking, releasing the seat, per tenant policy)
  and `MembershipPurchaseOnMonobankPaymentFailedHandler` (cancels the membership purchase, voids its
  order) — and the seat/membership slot the payment funded may already be resold or reassigned by the
  time the true outcome is known.
- Decision:
  - **Never flip a `Failed` payment back to `Completed`.** The compensations that already fired on the
    `Failed` callback are not walked back by a later contradicting callback — doing so would tell the
    studio a seat is filled that may already belong to someone else.
  - **The money is still real and is tracked, not discarded.** A new aggregate method,
    `Payment.MarkCompletedByMonobankAfterFailure`, moves a `Failed` row straight to `RefundOwed` —
    reusing the existing status rather than adding a new one, since `RefundOwed` already models
    exactly "settled, but the studio does not get to keep it" (`RefundOwedAt` already exists for this).
    `RefundOwedReason.LateSettlementAfterFailure` names the specific cause for an auditor.
  - **A dedicated domain event, `MonobankPaymentSettledAfterFailure`**, rather than reusing
    `MonobankPaymentCompleted` (would mis-count this as an ordinary success in the funnel, the same
    telemetry-accuracy reasoning INV-PAY-016's `expired`-is-not-`failure` split already used) or
    `PaymentRefundOwed` (that event's raisers fire from an already-`Completed` row discovered unwanted;
    this fires from a `Failed` row discovered paid — a materially different precondition worth naming).
  - **No new consumer required.** The row is `RefundOwed`, and every existing thing that already reads
    `RefundOwed` (the host money view, manual refund tooling, `RefundPaymentHandler`) knows what to do
    with it — enforced by `PaymentOutcomeConsumerCensusTests`/`BookingPaymentOutcomeCoverageTests`,
    which classify the new event the same way as `PaymentRefundOwed`.
  - **`modifiedDate` is deliberately NOT tracked.** The ordering problem is fully solved by treating a
    terminal callback that contradicts an already-terminal `Failed` row as its own explicit branch,
    regardless of which one monobank's clock says came later — the compensation-safe answer
    (never reverse `Failed`→`Completed`) is the same either way, so the extra field would add
    persistence and no behavioural value.
  - **Recorded as a decision-log entry, not a new ADR** — a bounded extension of INV-PAY-016's existing
    authority principle, fitting inside ADR-0017's existing ledger model rather than introducing a new
    one.
  - **Scope boundary — LiqPay and POS are NOT covered by this decision.** `ProcessLiqPayCallbackHandler`
    (`MarkCompleted`/`MarkFailed`) and the POS charge methods (`MarkPosChargeCompleted`/`MarkPosChargeFailed`)
    guard on the same `IsSettleable` and are structurally exposed to the identical race. Left for a
    follow-up bug rather than widening this fix, matching #5060's own Monobank-only lineage.
- Impacted Docs: `docs/domain/invariants.md` (INV-PAY-016 note), `docs/domain/decision-log.md` (this
  entry).
- Risks if Delayed: a client can be charged by Monobank with the studio believing the payment failed
  and no automatic path recording the money owed back — S2 in the source issue, prod-reachable.
- Next Action: file the LiqPay/POS follow-up bug (scope boundary above) as a fast follow, not blocking
  #5060.

## DEC-113
- Title: `Payment` gets an `xmin` optimistic-concurrency token; the conflict response differs by the
  writer's role — a presumption-checking sweep skips, an authoritative webhook reloads and retries once,
  the host's manual Accept surfaces the conflict
- Status: Decided
- Priority: P2
- Owner: flowos-domain-designer (design), recorded by Zenbook implementing #5064
- Supersedes: nothing. Closes a gap pre-existing since #3417 (`Payment.Expire` was introduced with no
  concurrency guard against an authoritative settlement racing it).
- Related: #5064 (Bug, this decision's predicate), #5060/DEC-112 (the sequential webhook-then-webhook
  half of the same failure shape — this issue is the CONCURRENT half, a genuinely simultaneous write from
  two DbContext scopes), #2591 (the `xmin`-shadow-property precedent on `TelegramLinkCode`), INV-PAY-016
  (`docs/domain/invariants.md` — expiry-vs-settlement authority, unchanged by this decision), `Payment.cs`
  (no changes — this is deliberately an infrastructure-layer fix, not a domain-layer one),
  `PaymentsDbContext.cs`, `IPaymentRepository.TrySaveConcurrentlyAsync`,
  `ExpireStalePaymentsCommand.cs`/`ReconcileMonobankInvoicesCommand.cs`/`ProcessMonobankCallbackCommand.cs`/
  `ProcessLiqPayCallbackCommand.cs`/`AcceptPaymentCommand.cs`/`RefundPaymentCommand.cs`/
  `SettleRefundCommand.cs`/`MarkPosChargeCompletedCommand.cs`/`MarkPosChargeFailedCommand.cs`/
  `ReconcileStuckRefundsCommand.cs` (all ten Payment-mutating call sites — code review on this same PR
  found that the token is global to every `Payment` row, not opt-in per call site, so the first five
  changed the other five's plain `SaveChangesAsync` from a silent overwrite into an unhandled
  `DbUpdateConcurrencyException`; all ten needed the same role-based treatment or the fix would have
  made half the module worse)
- Context: `Payment` carried no EF concurrency token. `PaymentExpiryWorker` (`GetStalePendingAsync`,
  filtered on `Status`/`CreatedAt` only — every rail, not just Monobank) and any authoritative settlement
  path (a webhook, the reconcile sweep, the host's manual Accept) could each load the SAME row `Pending`
  in separate `DbContext` scopes and both commit. Last write won the `Status` column, and — the expensive
  part — BOTH sets of domain events reached the outbox, because `DomainEventOutboxInterceptor` drains
  whatever each `DbContext` is tracking at ITS OWN `SaveChanges`. `PaymentExpired` and
  `MonobankPaymentCompleted` (or `PaymentCompleted`/`PaymentAccepted`) could both publish for one row —
  `ReleaseSeatOnPaymentExpiryHandler` and `MembershipPurchaseOnPaymentExpiredHandler` would then release
  the seat / cancel the membership for a payment that was ACTUALLY CHARGED, the #3830 failure shape
  reached by a different road. The aggregate's own guards (`IsSettleable`, `Expire`'s `Status != Pending`
  check) do not close this: both writers evaluate them against their own stale in-memory instance before
  either one commits — a test running two handlers sequentially against one shared `DbContext` proves
  nothing here; it takes two genuinely separate scopes (see `PaymentConcurrencyRaceTests`).
- Decision:
  - **`Payment` gets a shadow `uint Version` property mapped to PostgreSQL's own `xmin` system column**
    (`.HasColumnName("xmin").IsRowVersion()`), the same shape already used for `TelegramLinkCode` (#2591).
    No real column is created; the migration (`AddPaymentConcurrencyToken`) exists only to move the EF
    model snapshot forward, with deliberately empty `Up`/`Down` bodies. `Payment.cs` itself is untouched —
    this is an infrastructure-layer fix, not a domain-layer one; the aggregate's transition methods
    (`Expire`, `MarkCompleted`, `MarkCompletedByMonobank`, …) were never wrong, only their target row
    could go stale underneath them.
  - **New repository method `IPaymentRepository.TrySaveConcurrentlyAsync`**, distinct from the existing
    `TrySaveChangesAsync` (which exists for a duplicate-order-id INSERT race and whose contract requires
    ABANDONING the whole scope on failure, because that race can strand a SIBLING aggregate's event in
    the outbox). `TrySaveConcurrentlyAsync` is for an UPDATE race on `Payment` alone: on
    `DbUpdateConcurrencyException` it detaches only the payment (and any outbox row its OWN events
    produced this attempt), which is safe to continue the SAME scope with — a batch loop processing
    distinct payments (the two sweeps) can move on to the next row without abandoning anything.
  - **The response to a lost race differs by the writer's role, not by the mechanism**:
    - `ExpireStalePaymentsHandler` / `ReconcileMonobankInvoicesHandler` (presumption-checking sweeps) —
      log at `Information` and skip the row; the sweep's own next tick is the retry. Reloading and
      re-applying `Expire()` would be pointless (idempotent if already `Expired`) or flatly wrong (the
      row may now be `Completed`/`Failed`). `ExpireStalePaymentsHandler` also moved from one trailing
      `SaveChangesAsync` for its whole batch to a per-row commit, so one row's conflict no longer rolls
      back every other legitimately-stale row behind it.
    - `ProcessMonobankCallbackHandler` / `ProcessLiqPayCallbackHandler` / `MarkPosChargeCompletedHandler` /
      `MarkPosChargeFailedHandler` (authoritative settlement sources — a webhook or a terminal
      confirmation) — reload the row fresh and re-apply the SAME status transition ONCE.
      `Payment.IsSettleable` already accepts a re-application against whatever the winner left behind
      (`Pending` or `Expired`), so replaying the transition is safe and idempotent; the transition itself
      was never wrong, only its target went stale. A wallet/stored-payment-method save that already ran
      once in the same tracked `DbContext` is NOT re-run on retry (it rides along into the retry's commit
      unchanged). A `connection.MarkVerified` stamp is a DIFFERENT case, and was a live bug caught in
      review: bundled into the same save as the payment's retry, `DomainEventOutboxInterceptor` drains a
      tracked aggregate's events on EVERY `SaveChanges` call, success or not — a failed first attempt
      would clear the connection's `PaymentProviderVerified` event, and a bare retry would then commit
      the stamp with no event left to show for it. Fixed by decoupling the stamp into its OWN independent
      commit (`ProcessLiqPayCallbackCommand`, `MarkPosChargeCompletedCommand`), never bundled with the
      payment's retry cycle. Bounded to one retry: a second conflict is left to the provider's own
      delivery-retry policy (Monobank) or reported as the payment's current post-race state (LiqPay/POS,
      which have no comparable guarantee) rather than retried again.
    - `AcceptPaymentHandler` / `RefundPaymentHandler` (a host's manual action) — surfaces the conflict as
      a new user-facing error, `DomainErrorCodes.Payment.ConcurrentModification`
      (`payment.concurrent_modification`, HTTP 409), rather than silently replaying the host's assertion
      against a row that changed for a reason they have not seen. A human's explicit "I am marking this
      settled/refunded now" is not safe to silently retry the way an idempotent webhook transition is.
    - `SettleRefundHandler` (authoritative — the provider's refund call already happened and moved real
      money by the time the final save runs) — reload BOTH rows it may mutate (the refund attempt and the
      original charge it reverses) and reapply the SAME already-known provider result once; never
      re-decides anything or re-calls the provider (which would risk a duplicate refund attempt at the
      bank). `IPaymentRepository.TrySaveConcurrentlyAsync` gained a collection overload for this: a bare
      `DbUpdateConcurrencyException` does not cheaply say which of the two rows lost, so a conflict
      detaches BOTH rather than leaving one dirty for whatever commits on the scope next. If the retry's
      re-application throws (the row moved to a state that outcome can no longer apply to, e.g. another
      attempt already fully refunded the original), that is treated as a legitimate fact change, not a
      bug — the attempt is reported as it now stands.
    - `ReconcileStuckRefundsHandler` (a sweep, same role as the two presumption-checkers above) — moved
      from one trailing `SaveChangesAsync` for its whole batch to a per-row `TrySaveConcurrentlyAsync`,
      matching `ReconcileMonobankInvoicesHandler`'s existing per-row shape; a lost race logs and skips,
      the next tick re-queries.
  - **Recorded as a decision-log entry, not a new ADR** — same reasoning as DEC-112: a bounded extension
    of the persistence layer with no change to `Payment`'s own domain rules.
  - **Scope boundary — LiqPay/POS structurally share this exact race shape with Monobank and are now
    covered by the SAME fix**, unlike DEC-112 which was Monobank-only by its own lineage. What remains
    explicitly OUT of scope: the reconcile sweep's poison-row bound (a row failing every tick occupies a
    batch slot indefinitely, currently backstopped only by `PaymentExpiryWorker.Ttl` reaping it after
    24h — a cross-file dependency with no code pointing at it) is deferred to its own follow-up Task
    rather than bundled here, since it is a distinct failure mode (a persistently-failing row) from the
    race this decision closes.
- Impacted Docs: none beyond this entry — INV-PAY-016 is unchanged (this decision does not alter the
  expiry-vs-settlement authority rule, only how a conflicting commit is detected and handled).
- Risks if Delayed: a client can be charged (or correctly refused) while the aggregate's own record
  silently reflects the OTHER outcome, with both sets of consequences (seat release, membership
  cancellation, or their absence) firing for the same payment — S3 in the source issue, present on every
  stand since #3417.
- Next Action: file the reconcile-sweep poison-row follow-up (scope boundary above) as its own Task,
  naming the cross-file `PaymentExpiryWorker.Ttl` / `ReconcileMonobankInvoicesCommand` dependency
  explicitly so it stops being tribal knowledge.

## DEC-114
- Title: `DeveloperAccount` and `AppRegistration` are `IPlatformOwned` — a developer and a published
  app are platform actors, not tenant property; ratified BEFORE the module is written
- Status: Decided
- Priority: P2
- Owner: flowos-domain-designer (design), recorded by Tesseract implementing #5034
- Supersedes: nothing. Extends DEC-011's platform-actor reasoning to the `DeveloperPlatform` module.
- Related: #5034 (this task), #5032 (parent epic — the `DeveloperPlatform` module and its four
  aggregates), DEC-011 (`PractitionerProfile`, the original exception and the reasoning this reuses),
  DEC-095/ADR-0019 (`PaymentProviderConnection`), DEC-101/ADR-0005 (`PlatformTelegramBinding`),
  DEC-094 rule 6 (merchant-of-record posture — why no payment scope reaches a third-party app),
  `PlatformScopeInvariantTests` / `TenantOwnershipCoverageTests` (`tests/Architecture/`), AGENTS.md →
  *Development Rules* (the exception list, updated in this same change)
- Context: `ITenantOwned` is a hard invariant with a stated exception class — an aggregate whose
  subject may be a person *rather than* a studio cannot be tenant-owned, because a platform actor has
  no tenant. #5032 designs `DeveloperPlatform` with four aggregates, and two of them are that shape.

  **This entry deliberately runs ahead of the code, and that is the point.** Neither type exists in
  `src/` today (verified 2026-09-05: zero declarations, zero mentions, no module under `src/Modules`;
  the grep was controlled against `PractitionerProfile`, which matches 126 files, so the zero is
  real). The standing rule — *a new exception needs a DEC entry naming it, and gets added to that list
  in the same change* — reads naturally as something done alongside the implementing slice. For a
  module that does not exist yet, that ordering fails in one direction only: `ITenantOwned` is the
  default AND the architecture tests enforce it, so an author writing `DeveloperAccount` without this
  entry reaches for the default, passes CI, and the wrong answer is the one that looks correct. The
  cheap moment to decide tenancy is before the file exists.
- Decision:
  - **`DeveloperAccount` is `IPlatformOwned`.** A developer is a person or company that exists before
    any studio installs anything, may never be associated with a studio at all, and must outlive every
    tenant uninstalling their apps. Tenant-scoping it would produce one developer identity per studio —
    the same multi-tenant duplication DEC-011 rejected for practitioners, wearing a new costume — and
    would make "suspend this developer" a per-tenant operation, which is precisely the two-tier
    suspension the epic requires be platform-wide.
  - **`AppRegistration` is `IPlatformOwned`.** One published app serves many tenants; its identity,
    version history and listing visibility are properties of the app, not of any installing studio. A
    tenant-scoped `AppRegistration` would mean N rows for one app and no coherent answer to "which
    version is published", which the epic's scope-widening rule (a new app version + explicit
    re-consent) depends on having.
  - **A private/studio-only app is not a counterexample.** Visibility is an attribute ON the
    platform-owned registration, not a change of owner. Reading "only one studio can see it" as "it
    belongs to that studio" is the mistake this bullet exists to pre-empt.
  - **`TenantAppInstallation` and `WebhookDelivery` stay `ITenantOwned`.** The install — its consent,
    its scope grants, its per-(tenant,app) derived signing secret — and each delivery attempt exist
    only in the relation between one studio and one app. They are named here rather than left
    unmentioned because **the boundary is the decision**: ratifying two types without saying where the
    line falls leaves the other two to whoever writes them first, which is the failure mode this entry
    is trying to prevent one paragraph up.
  - **Neither platform-owned type may carry a `TenantId`** — `IPlatformOwned`'s contract, enforced by
    `PlatformScopeInvariantTests`, which scans every implementation rather than an enumerated list and
    asserts it found a non-empty set (#2387). Both types are therefore covered automatically the day
    they are written; **no per-type test is added by this change, and none can be** — a test naming a
    type that does not exist would not compile, and a scan-shaped one is already here. Stated rather
    than silently skipped, because #5034's own DoD asks for a test extension and the honest answer is
    that the guard's design already made it unnecessary.
- Impacted Docs: AGENTS.md → *Development Rules* exception list, updated in this change.
  `docs/architecture/domain/developer-platform-blueprint.md` (epic child #3, not yet written) should
  cite this entry rather than restate it.
- Risks if Delayed: the first slice to write `DeveloperAccount` decides tenancy by default, and the
  default is wrong here. Because `ITenantOwned` is what the architecture tests enforce, that wrong
  answer ships green — the exact shape AGENTS.md means by "a hard invariant with undocumented
  exceptions is not an invariant, it is a habit".
- Next Action: AGENTS.md's exception list names four written types while **22** domain types implement
  `IPlatformOwned` today, and several of them — `MasteryOccurrenceCredit` and
  `PractitionerCalendarBusyBlock` among them — have no entry in this registry ratifying them as
  exceptions, which is what the rule in AGENTS.md asks for by its own terms. Whether that list is
  meant to be exhaustive (in which case it has decayed) or illustrative (in which case it should say
  so) is the owner's call, filed as #5104. It is not resolved by appending two more names to it.
  Measured 2026-09-05; note that citing a type here changes its own count, so the claim above is
  about a ratifying ENTRY, not about the string appearing in this file.

---

## DEC-115
- Title: AGENTS.md's `ITenantOwned` exception register names the MARKER-LESS aggregates, not every
  platform-scoped type — and a guard now decides membership instead of memory
- Status: Decided
- Priority: P2
- Owner: Delivery Owner (governance), recorded by Zenbook implementing #5104
- Supersedes: nothing. Fixes the READING of the list DEC-011/DEC-095/DEC-101/DEC-114 have each
  appended to, which was never stated and had drifted into two incompatible ones.
- Related: #5104 (this task), #5034/DEC-114 (where the contradiction was surfaced rather than papered
  over by appending two more names), DEC-011 (`PractitionerProfile` — the decision that a platform
  actor has no tenant), DEC-095/ADR-0019 (`PaymentProviderConnection`, and where `Subscription`'s
  shape was recorded as the precedent), DEC-109 (`INullableTenantOwned`), #3540/#3554
  (`IPlatformGlobal` and `PlatformGlobalScopeTests`), AGENTS.md → *Development Rules*
- Context: AGENTS.md states the `ITenantOwned` hard invariant, enumerates exceptions after the word
  "Today:", and closes "a new exception needs a DEC entry naming it, and gets added to this list in
  the same change". Measured on `main` 2026-09-05: **22** domain types implement `IPlatformOwned`
  while the list named four written ones, so by the rule's own words the list was 18 short. #5034
  filed that as an open question (#5104) rather than appending to a list whose completeness was
  unestablished.
- What the measurement settled before any judgement was needed: the exhaustive reading — "the list is
  every `IPlatformOwned` type" — is refuted by the list's own membership. **Two of the types it has
  always named, `Platform…Subscriptions.Subscription` and `Payments…PaymentProviderConnection`, do not
  implement `IPlatformOwned` at all**; both are marker-less and carry a discriminated subject value
  object (`SubscriptionSubject`, `ConnectionOwner`). A list that cannot contain two of its own members
  under a criterion is not that criterion's list. So the choice the task framed as the owner's turned
  out to be one measurement, not a preference (AGENTS.md → *Evidence*).
- Decision: the register names the aggregates that declare **no scope marker at all**. Implementing
  one of the four markers is itself the ratification and needs no row:
  - `IPlatformOwned` **is** DEC-011 expressed as a type — its contract is "carries a `PlatformActorId`,
    never a `TenantId`", which is precisely "a platform actor has no tenant". `PlatformScopeInvariantTests`
    scans every implementation. All 22 are therefore ratified and guarded the day they are written.
  - `IPlatformGlobal` (DEC-075/#3554) and `INullableTenantOwned` (DEC-109) are the same bargain.
  - The marker-less shape is the only one with no compiler and no scan behind it. An aggregate that
    renounced tenancy deliberately is structurally identical to one that forgot it — which is exactly
    how `Subscription` was an unrecorded exception for months.
- What this changes in the code, rather than only in the wording:
  - `PlatformScopeRatificationGuardTests` (`tests/Architecture/`) fails the build when a marker-less
    aggregate root is missing from the register, when a row names a type that no longer exists or has
    since adopted a marker, or when a row cites a DEC with no entry in this log. It scans by TYPE
    (`IHasDomainEvents` implementations, minus the four markers) and asserts it found a non-empty set,
    per #2387.
  - `ConversionLead` and `FeedbackSubmission` adopt `IPlatformGlobal`. Both said "platform-scoped but
    ACTOR-LESS, deliberately not `IPlatformOwned`, carries no `TenantId`" **in a comment**, which is
    the exact sentence `IPlatformGlobal` exists to make checkable; they predate the marker and never
    adopted it. Two of the six marker-less aggregate roots therefore stop being marker-less, and the
    register is four rows rather than six.
  - `Platform…Tenants.Tenant` is ratified here as marker-less. It was already a declared exception in
    `TenantOwnershipCoverageTests`, which is a test and not a decision; the register now names it too,
    so the reason it declares no scope — it *defines* a tenant — is recorded where a reader looks.
  - `Platform…Subscriptions.BillingPaymentMethod` is ratified here as marker-less. It is `Subscription`'s
    sibling, keyed by the same `SubscriptionSubject` (#3180b), and was in no list and no DEC.
- What this settles about DEC-075, which this change would otherwise consume silently: that entry's
  deadline is "before a second platform-global aggregate exists, because the convention is only cheap to
  establish while there is exactly one instance to migrate" — and this change adds the second and third
  (`ConversionLead`, `FeedbackSubmission`), so the deadline is met by the same commit that reaches it
  rather than passed. DEC-075 also names its own open case: the guard "does not and cannot force a new
  aggregate to declare a scope at all — that would need a test asserting every aggregate implements one
  of the three, over a definition of 'aggregate' this repo does not have". `PlatformScopeRatificationGuardTests`
  supplies that definition — a domain type raising domain events (`IHasDomainEvents`) — and so closes
  the accidental-omission case DEC-075 left open, which is the same defect this entry is about
  approached from the other end. DEC-075 stays "open to owner override in review of #3554"; nothing here
  reopens the choice of marker, only what enforces its use.
- The alternative that was rejected: naming all 22 `IPlatformOwned` types in AGENTS.md with a DEC each.
  It doubles the register's length with rows that assert nothing a scan does not already enforce, and
  a list that long stops being read — which is the decay this entry is answering, arrived at the other
  way round.
- What it does not decide: whether any particular one of the 22 is *correctly* platform-scoped. This
  entry settles what the register enumerates and what enforces it, not the scope of individual
  aggregates — a wrong scope choice is a domain question and belongs in its own DEC.
- Impacted Docs: AGENTS.md → *Development Rules* (rewritten in this change: the four-scope table and
  the marker-less register replace the "Today:" enumeration).
- Risks if Delayed: none remaining — decided and enforced in the same change.
- Next Action: none.

---

## DEC-116
- Title: Phone is the account IDENTIFIER, confirmed only by Telegram — email/Google/Meta are RESERVE
  authenticators, and reserve login cannot change the number
- Status: Decided
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-05, refined same-day after #5132/#5133 were filed — the first
  edition of both issues stated a narrower and partly incorrect model; this entry records the refined
  one), recorded by QA implementing #5133
- Supersedes: nothing. Formalizes a same-day owner ruling that existed only as issue-body prose in
  #5132/#5133 and was never in `session-rulings-pending.md`.
- Related: #5132 (parent Feature), #5133 (this task), #5134 (canonical phone-as-key type, in progress —
  Tesseract), #5135/#5136/#5137/#5138/#5139 (sibling tasks implementing this model), DEC-101
  (`PlatformTelegramBinding` is `IPlatformOwned`; its revocation-on-rebind behaviour is the mechanism
  that lets a person replace a lost Telegram binding), `docs/architecture/telegram-identity-binding.md`,
  `docs/ui/pages/account/sign-in/spec.md` (canon corrected in this same change), `docs/ui/page-canon.md`
  §5 (hard-gate pattern the migration gate reuses)
- Context: Production measurement 2026-09-05 (counts only, no PII): 7 accounts, 2 carry a phone, 0
  confirmed, and the two already disagree on shape (one with a leading `+`, one without) — there is
  effectively nothing to migrate, and the cost of the current state only grows. Free verification
  channels were measured the same day, not guessed:

  | Channel | Why rejected |
  |---|---|
  | Firebase Phone Auth | 10 free SMS/day, then $0.01–0.46 each; more importantly it is a *second* identity system — a separate client SDK and reCAPTCHA living beside ASP.NET Identity |
  | Telegram Gateway | $0.01/code, `checkSendAbility` is free, and a token provider slot already exists in Identity — the strongest fallback candidate if one is ever needed, deliberately deferred (ruling 3 below) |
  | WhatsApp Cloud API | no free tier for auth-category templates at all |
  | Viber | €175/month for a sender ID in Ukraine, and the bot path is separately closed — bots have been commercial-only since 2024-02-05, and subscribers address by Viber ID, not phone number |

  The first editions of #5132/#5133 also asserted "a person without Telegram cannot register", which is
  false: `/account/google-challenge` and `/account/facebook-challenge` are live, anonymous, and mapped
  today, and route a new person through `CompletePhoneSignupPage`. What was true, and is the actual
  constraint: without Telegram a person cannot obtain a **confirmed** number — a hand-typed one is a
  claim, not proof.
- Decision:
  - **Five owner rulings**, in the order they compose:
    1. The account key is the **phone number**, not email.
    2. Only **Telegram** confirms a number — the one free channel where a bot cannot write first, but a
       person opens a deep link and shares a contact Telegram itself vouches for.
    3. No paid fallback delivery channel exists yet — "Telegram for now," a deliberate seam rather than a
       welded door (Telegram Gateway is the standing candidate if one is ever added).
    4. **Email is a reserve**, not a second registration path for the key.
    5. **Google and Meta are also reserve** — they are sign-in doors already built (three of four
       authenticators exist today), not doors to a confirmed number.
  - **The model those five rulings compose into:** phone is the account **identifier** (`UserName`), and
    it is confirmed by exactly one channel (Telegram). **Authentication is separate from identification**
    and has several methods — bound Telegram, email+password, Google, Meta — any of which lets a person
    into an account that already exists.
  - **The invariant a reserve authenticator must respect:** logging in via email, Google, or Meta never
    grants the right to change the account's phone number. The number changes only by proving ownership
    of the *new* number through Telegram. Without this, a reserve authenticator becomes a takeover path
    for the very key it was meant to only unlock — exactly the hole making phone the key was supposed to
    close.
  - **This closes the risk #5132 raised only for an account that already holds a second authenticator**
    ("losing the bound Telegram account means losing the FlowOS account irrecoverably"): such a person
    signs in through the reserve authenticator and binds a *new* Telegram account;
    `PlatformTelegramBinding`'s existing revoke-older-active-bindings behaviour (DEC-101) is exactly the
    supersession this replacement needs — no new mechanism, just this model applied.
  - **It does NOT close the risk for the account the new door actually produces** (caught in review —
    Zenbook, on #5140). An account created through the Telegram deep-link door has no email, no
    password, and no Google/Meta login — Telegram is its *only* authenticator, singular, at the moment
    it is created. For exactly that account, "sign in through a reserve authenticator" has nothing to
    sign in through, and losing Telegram is still unrecoverable under this model alone. The model makes
    recovery **possible** wherever a second authenticator exists; it does not make a second authenticator
    **exist**. Whether and when a Telegram-only account is offered or required to add one is genuinely
    undecided and is #5138's actual open question, not a foregone implementation of an already-closed
    decision — its own body frames it exactly this way ("в какой момент ему предлагается завести
    резерв — сразу после регистрации, или это добровольно и навсегда необязательно"), and this entry
    must not read as though it settled that ahead of #5138.
  - **The precise, machine-checkable invariant behind "canonicalization needs no country logic" (sharpened
    in review — Tesseract raised it, Zenbook restated it as a guard rather than a paragraph):** the reason
    the account-key phone type never needs country-specific parsing is **not** "Telegram is the only
    door" — a future fallback channel (Telegram Gateway, Firebase, generic SMS) would *also* hand back a
    fully international number, so that framing would silently survive a fallback's arrival. The actual
    invariant, the one a fallback's arrival cannot weaken, is: **a hand-typed number never becomes the
    key.** Only a number a channel itself vouches for as fully international does. `#5134`'s test suite
    must therefore show two things together, not one: the key type cannot be constructed from the
    contact-facing `BuildingBlocks.Domain.Contact.PhoneNumber`, **and** that contact type keeps accepting
    national-form input unmodified — a green test proving only the first half proves nothing, because a
    key type that simply doesn't exist yet would pass it too.
  - **What this changes on the existing surface:** `CompletePhoneSignupPage` (reached today from
    `google-challenge`/`facebook-challenge` for a genuinely new account) stops asking a person to *type* a
    number — that is a claim, not proof — and instead routes to Telegram binding, which *is* proof. A
    typed number remains a contact-only field and never becomes the key.
- Impacted Docs: `docs/ui/pages/account/sign-in/spec.md`, corrected in this same change (see below) to
  stop asserting the platform bot does not exist. **`AGENTS.md` → *Development Rules* `ITenantOwned`
  exception register is NOT affected** — this decision introduces no new marker-less aggregate or scope
  marker; `PlatformTelegramBinding`'s `IPlatformOwned` status is unchanged and already ratified by
  DEC-101.
- Risks if Delayed: none remaining for recording this entry — decided and recorded in the same change.
  **One risk stays genuinely open, not closed by this entry** (caught in review, #5140): an account
  created through the new Telegram deep-link door has exactly one authenticator at creation time, so
  "sign in via reserve, then rebind Telegram" has no reserve to sign in through for that account. This
  entry closes the recoverability risk only for an account that holds a second authenticator; whether and
  when a Telegram-only account is offered or required to add one is #5138's open question, stated as such
  in its own body, and unresolved here.
- Next Action: #5134 implements the canonical key type honoring the invariant above (not "no other
  doors", but "a typed number never becomes the key"); #5135/#5136/#5137 build the identifier/UserName
  and deep-link door on top of it; #5138 decides and implements the still-open question above (timing/
  mandatoriness of a second authenticator for a Telegram-only account) and, whatever it picks, the
  cannot-change-the-number guard as a tested invariant, not documentation alone.

## DEC-117
- Title: SMS is a reserve verification channel — corrects DEC-116's ruling 3 and its
  "a typed number never becomes the key" invariant
- Status: Decided
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-05, same day as DEC-116 and later than it — DEC-116 had already
  merged to `main` when this ruling landed, so `main` briefly carried a claim this decision refutes),
  recorded by QA implementing #5144
- Supersedes: DEC-116's ruling 3 ("no paid fallback delivery channel exists yet") and the invariant it
  was used to justify ("a hand-typed number never becomes the key, which is what keeps
  `AccountPhoneKey` country-agnostic and correct"). Everything else in DEC-116 — phone as identifier,
  Telegram as the confirming channel for its own door, email/Google/Meta as reserve *authenticators*
  that cannot change the number, the still-open #5138 question — is unaffected.
- Related: #5132 (parent Feature), #5144 (this task), #5143 (`CompletePhoneSignupPage`, held for
  rewrite pending this entry — its premise assumed ruling 3), #5142 (`AccountPhoneKey` garbage-input
  refusal — its own `TryCreate` rewrite lands on the same branch #5144 touches, so #5144 carries
  #5142's separator/garbage check forward directly rather than leaving the two rewrites of one method
  to be reconciled by whichever merges second — caught in review, Zenbook, before that reconciliation
  could drop it silently), #5134/#5141 (introduced `AccountPhoneKey` under the now-superseded
  invariant), DEC-116 (the entry this corrects), Zenbook (flagged both the stale premise, 2026-09-05,
  and this #5142 overlap, live, before either could ship as written)
- Context: DEC-116 rejected every paid fallback channel it measured and left "Telegram for now" as
  ruling 3, deliberately a seam rather than a welded door. The owner picked an SMS provider as that
  reserve channel the same day, after DEC-116 had already merged (09:29:19Z) — so the merged record and
  the live decision disagreed for a window nobody had a chance to close before code could be written
  against the stale one. DEC-116's invariant ("a typed number never becomes the key") was justified by
  an argument about country-agnosticism that assumed every channel had the same *direction*: "a future
  fallback channel would also hand back a fully international number, so the invariant survives its
  arrival." That assumption is false for a push-vs-pull distinction DEC-116 never drew:
  - **Telegram (push):** the channel HANDS you the number. It is what the contact-sharing person
    already had in their Telegram account, always fully international, and the person never types it
    for this purpose. Nothing they type can be mistaken for proof.
  - **SMS / Telegram Gateway / Firebase (pull):** the channel is GIVEN a number by the person and only
    proves they can receive at it. The number itself has exactly one source — what they typed. There is
    no second, more-trustworthy value to prefer over it.
  So under a pull channel, "a typed-and-confirmed number becomes the key" is not a violation of the
  country-agnostic design — it is the design working as intended, applied to a channel DEC-116 did not
  yet have.
- Decision:
  - **The invariant is corrected, not removed.** Replace "a hand-typed number never becomes the key"
    with: **a number becomes the key only after some channel has proved ownership of it** — Telegram
    proves it by handing back a number it already vouches for; an SMS/Gateway/Firebase reserve channel
    proves it by confirming receipt at a number the person supplied. Both are proof; only their
    *direction* differs, and country-agnosticism survives either direction unchanged — it was never
    about who typed the digits, only about whether a channel backs them.
  - **What was never true, and DEC-116 did not claim it was:** the defect this whole effort closes is
    not "a person types a number" — typing is how every pull channel necessarily starts. The defect is
    a typed number being **stored as if it were proof** with no channel behind it at all, which is
    exactly what the pre-#5132 `HandleRegister`/`CompletePhoneSignupPage` doors still do today
    (`PhoneNumberConfirmed` stays `false` forever on that path). Fixing that means routing the typed
    value **into verification**, not deleting the field that collects it.
  - **`AccountPhoneKey`'s country-agnosticism is preserved by a narrower rule, not abandoned:** hard
    rule #6 (no third-party country-parsing library) is untouched, and no general country logic is
    added. The only completion `AccountPhoneKey` performs on a number with no explicit `+` is
    Ukraine-specific and mirrors the browser's own `phone-format.js` default-country assumption
    exactly, so the two can never disagree about which nine-digit strings get completed (operator
    codes `39`, `5x`, `6x`, `7x`, `9x`) — anything else must arrive with its own `+`, never guessed at.
    **This is a shape match, not verification** (worded carefully after review — "genuinely Ukrainian"
    reads as confirmed, which it is not): nothing here can tell a real Ukrainian number from a foreign
    one sharing the same shape, so a foreign national number in that shape (a Polish mobile, for one)
    still completes as if Ukrainian. This is a **narrow, named residual gap, not a closed one** —
    closing it fully would require actual per-country validation, which hard rule #6 forbids, so it is
    accepted, not hidden.
  - **`AccountPhoneKey`'s blanket rejection of any leading zero is reconsidered, not removed wholesale.**
    DEC-116-era reasoning ("no E.164 country code starts with 0, so a leading zero means the country is
    missing") is correct for a value that already carries a `+` — that check stays. For a value with no
    `+`, a leading zero is the Ukrainian national trunk prefix (`0671234567`), not evidence of a missing
    country, and rejecting it wholesale is exactly the "leading zero means the country is missing" guess
    the pre-SMS invariant could afford and the SMS model cannot: it would refuse the single most common
    way a person types their own Ukrainian number. #5142's rejection of non-digit garbage
    (`"user-380501234567"` read as a number) is correct under either model and is carried forward into
    this same `TryCreate` rewrite rather than left for a later merge to reconcile — the two changes land
    on the same method, so "orthogonal" would have meant "not verified together," not "not conflicting."
  - **Canonicalization must exist twice, deliberately.** `phone-format.js` reformats the field live in
    the browser, but it is a `document`-level delegated listener: absent with JS disabled, absent on a
    direct POST, absent for any non-browser client. While the typed value was only ever a contact field,
    a missed canonicalization was cosmetic. Once it can become the key, uniqueness of the key depends on
    canonicalization happening — so `AccountPhoneKey` must perform the identical completion server-side,
    independent of whether the browser's script ran at all.
- Impacted Docs: `docs/domain/decision-log.md` (this entry; DEC-116 itself is left as originally
  recorded rather than edited in place, matching this file's own convention for correcting a prior,
  already-merged entry — see DEC-102/DEC-103/DEC-115). `AccountPhoneKey.cs`'s doc comment (corrected in
  the same change) and `phone-format.js` (server/browser canonicalization brought into agreement).
  `docs/ui/pages/account/complete-phone-signup-form/spec.md` is **not** corrected by this entry — #5143
  owns that rewrite, once it can be written against a settled premise.
- Risks if Delayed: every hour #5143 or any sibling is implemented against DEC-116's uncorrected
  invariant is an hour of work built on a premise the owner has already reversed — caught once, in
  chat, before any such code was written (2026-09-05); a later catch would mean reverting shipped code
  instead of an issue body.
- Next Action: `AccountPhoneKey` and `phone-format.js` updated to the corrected model (this task, #5144).
  #5143 is rewritten against this entry before its own implementation resumes — not deleting the phone
  field, redirecting it into verification. #5138's open question (whether/when a Telegram-only account
  must add a second authenticator) is unaffected and still open.

## DEC-118
- Title: «Everything else stays free, permanently» заменяется принципом размещения из §18 —
  бесплатным навсегда остаётся право собираться и передавать знание, а не всё остальное
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-05, в ответ на #4893), recorded by Zenbook
- Supersedes: одну строку DEC-093 — «Everything else stays free, permanently, including taking money
  at the studio». **Всё остальное в DEC-093 не тронуто**: один платный тир, цены 500 ₴/месяц ·
  2700 ₴/6 месяцев · 5000 ₴/год, три сегодняшних отпирания (онлайн-платежи #4337, Shop #3181,
  геймификация #3182), 1500 ₴/месяц для студии под DEC-094, и приём денег в студии наличными или
  терминалом остаётся бесплатным.
- Related: #4893 (задача-вопрос, которой эта запись отвечает), DEC-093 (исправляемая запись),
  DEC-088 (положил Advanced Analytics / AI Assistant / Integrations в отменённый тариф «Бізнес»),
  `docs/product/licensing-and-monetization.md` §18 (принцип размещения, который здесь становится
  действующим правилом), #4890 (`Subscription` не фиксирует принятую редакцию оферты — смежная
  дыра, названная в #4893 и не закрываемая этой записью)
- Context: в логе стояли две строки, которые не могли быть верны одновременно. DEC-093 (2026-08-26)
  утверждал, что бесплатным навсегда остаётся **всё**, кроме трёх названных отпираний. Намерение
  владельца, высказанное 2026-09-01 — цену не менять, продукт активно развивать вширь, в будущем
  воркфлоу-сценарии, автоматизация подготовки и ведения отчётности, интеграции с продуктами и
  сервисами. Если эти возможности попадают в Pro, они попадают в «everything else», объявленное
  бесплатным навсегда; если во Free, у платного тира не появляется ничего нового и развитие вширь
  не окупается ничем.

  Задача #4893 была поставлена как вопрос владельцу, а не как вывод, намеренно: вывод, поданный
  следствием, оставил бы в логе противоречие без автора.

  Что при этом **не** освободилось само собой: DEC-088 клал Advanced Analytics, AI Assistant и
  полный Integrations-surface в тариф «Бізнес», и DEC-093 этот тариф отменил — но умерло
  *размещение в матрице*, а не действующее ограничение (DEC-088 сам говорит, что не добавляет
  никакой проверки прав нигде в коде, и её там никогда не было). Место не освободилось — **DEC-093
  занял его утвердительно**, и любое размещение новых возможностей в Pro есть изменение
  ратифицированного предложения. Отсюда необходимость этой записи, а не просто нового пункта в
  матрице.
- Decision:
  - **Строка «Everything else stays free, permanently» снимается.** Она обещала больше, чем
    продукт может выдержать, и обещала это в форме, которую нельзя было выполнить, не остановив
    развитие: любая будущая автоматизация автоматически попадала под неё.
  - **Её место занимает принцип размещения из `docs/product/licensing-and-monetization.md` §18**,
    который уже ратифицирован и уже читаем, — он перестаёт быть описанием и становится правилом,
    по которому размещается каждая новая возможность:
    - **Free — право собираться и передавать знание.** Минимум, который позволяет студии
      организовать занятия и представить себя, а практику — заявить о себе и взаимодействовать со
      студиями и учениками: публичная поверхность, контент-хаб, ручное ведение базы, базовое
      расписание и уведомления, Довіра. Брать за это деньги значило бы брать ренту за право
      работать (Article II), а не плату за добавленную ценность.
    - **Pro — снятие операционной боли сверх этого права.** Дословный перечень §18, строки
      223–224: автоматизация администрирования, бухгалтерия и отчётность, автоматическое
      расписание по многим практикам и залам, интеграции, аналитика.
  - **Названное владельцем 2026-09-01 размещается в Pro законно**: воркфлоу-сценарии,
    автоматизация подготовки и ведения отчётности, интеграции с продуктами и сервисами — это
    ровно перечень §18, а не расширение его толкованием.
  - **Что остаётся бесплатным навсегда — сказано положительно, а не остатком.** Гарантия не
    исчезает, она сужается до выполнимой: бесплатным навсегда остаётся **право собираться и
    передавать знание** в объёме списка Free выше, включая приём денег в студии наличными или
    терминалом. Это обещание уже, чем прежнее, и в отличие от прежнего его можно сдержать.
  - **Цены не меняются.** Владелец назвал это прямо 2026-09-01: рост вширь за счёт развития
    продукта, а не за счёт цены. Эта запись размещает возможности, а не пересматривает ladder
    DEC-093.
  - **Пороги ёмкости не вводятся.** Вторая ось §18 (capacity) остаётся описанной и незадействованной:
    при плоской цене и росте вширь метраж не нужен. Предложение о порогах, высказанное в ходе
    обсуждения #4893, снято его автором до принятия решения.
- Consequences to undo, tracked not assumed:
  - **Ничего из уже бесплатного не становится платным этой записью.** Она правило размещения
    будущего, а не переоценка существующего; ни одна возможность, доступная сегодня во Free, не
    переносится в Pro. Отдельное решение, если такой перенос когда-нибудь понадобится, будет
    собственным DEC со своим обоснованием — потому что перенос уже отданного отличается от
    размещения нового ровно тем, что ломает ожидание, а не задаёт его.
  - **DEC-088's три возможности** (Advanced Analytics, AI Assistant, Integrations) размещаются под
    этим принципом, когда будут построены, и §18 кладёт их в Pro. Никакой проверки прав для них
    сегодня в коде нет и эта запись её не добавляет — она говорит, куда их класть, а не что они
    существуют.
  - **`/pricing` не меняется этой записью.** Страница называет то, что можно купить сегодня; ни
    одна из размещённых здесь возможностей не построена. Правило DEC-093 — страница и списание
    обязаны совпадать — действует без изменений.
- Impacted Docs: `docs/domain/decision-log.md` (эта запись; DEC-093 оставлен как записан, а не
  правлен на месте — конвенция этого файла для исправления уже смерженной записи, см.
  DEC-102/DEC-103/DEC-115/DEC-117). `docs/product/licensing-and-monetization.md` §18 не правится:
  принцип уже там и уже верен — меняется его статус, а не текст.
- Risks if Delayed: пока противоречие стоит в логе, каждое размещение новой возможности в Pro
  формально нарушает ратифицированное предложение, а каждое размещение во Free делает платный тир
  неразвивающимся. Хуже того, противоречие без автора через месяц читается как «какая-то из строк
  новее» — и обе стороны спора могут сослаться на лог.
- Next Action: #4893 закрывается этой записью. Каждая будущая задача, размещающая возможность в Pro
  или во Free, ссылается на §18 и на эту запись в поле обоснования, а не решает границу заново.
  Смежная дыра #4890 (`Subscription` не хранит принятую редакцию оферты) этой записью не
  закрывается и остаётся открытой: пока она стоит, «что именно куплено» не восстанавливается
  постфактум ни для одного покупателя — и эта запись, меняющая предложение, делает вопрос острее,
  а не мягче.

## DEC-119
- Title: `Booking` gains a nullable-tenant `BookingSubject` instead of a second venue-less booking
  surface; booking confirmation alone — not attendance — authorizes the no-studio `ClientBase` write
- Status: Decided
- Superseded: **Superseded in part by DEC-276 (D27-G2, K1):** the rule «`Subject.Kind == PlatformActor` iff no tenant» — the subject and the tenant of a booking are two axes; a booking of a rented slot keeps the tenant of the place and carries the student's `PlatformActor` subject.
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-05, answering #5126's two acceptance criteria), recorded by QA
- Supersedes: nothing — extends DEC-107's chain (the correction filed at #5126) and applies DEC-109's
  precedent to a second aggregate
- Related: DEC-107 (venue-less event stays a product goal; #5126 is its tail), DEC-109 (`ScheduleSlot`
  precedent — nullable `TenantId` + `INullableTenantOwned`, owner distinct from tenant), DEC-032 (the
  consent principle — own authenticated action), DEC-097 ruling 5 (participation alone does not supply
  consent for a `TeacherStudentEdge`), INV-REL-002, #4952 (venue-less slot, shipped), #5126 (the
  Feature this ruling unblocks)
- Context: #5126 measured that #4952 closed the schema gap on `ScheduleSlot` but not the
  calling-context gap: `Booking.Create`
  (`src/Modules/Booking/FlowOS.Modules.Booking.Domain/Entities/Booking.cs:126`) still requires
  non-nullable `TenantId`/`ClientId`; no `PlatformActorId`-based booking path exists anywhere;
  `ActOccurrence.Open`/`OpenOnSchedule` remain tenant-required end to end. Two questions were explicit
  acceptance criteria rather than something to guess at: (1) does a venue-less participant book
  through a new `PlatformActorId`-only surface, or does `Booking.Create` grow a nullable-tenant path;
  (2) does attendance gate the no-studio `ClientBase` write, or is booking confirmation alone
  authoritative.
- Decision:
  1. **`Booking` gains a `BookingSubject` (discriminating `ClientId` vs `PlatformActorId`), `TenantId`
     becomes `TenantId?`, and `Booking` adopts `INullableTenantOwned`** — the identical shape DEC-109
     already gave `ScheduleSlot`. No second, parallel venue-less booking aggregate is introduced:
     DEC-107 point 2 already rejected a separate tenantless flow on the grounds that a venue-less event
     is "the same event spine, one input optional," and the identical reasoning holds for booking it —
     a second aggregate would re-derive `Confirm`/`Cancel`/trial/attribution logic that has nothing to
     do with tenancy. `Booking` becomes a fourth type in the nullable-tenant family this codebase
     already runs deliberately (`ScheduleSlot`, `FlowOSUser`, now `Booking`) — a distinct family from
     the fully marker-less one (`Subscription`/`BillingPaymentMethod`/`Platform…Tenants.Tenant`/
     `Payments…PaymentProviderConnection`; see AGENTS.md's scope-marker table).
  2. **Booking confirmation alone authorizes the no-studio `ClientBase` write; attendance/presence is
     explicitly NOT a precondition.** DEC-032 already requires the person's own authenticated action
     (self-booking/claim) for consent — the existing `ResolveOrCreateLinkedClientCommand` call sites
     already gate on booking/purchase confirmation, never on attendance. DEC-097 ruling 5 already held
     that mere participation does not supply consent for an automatic `TeacherStudentEdge` — gating on
     attendance would answer presence, not agreement, and would not strengthen the consent case DEC-032
     actually requires. Requiring attendance would also introduce a second, still-open dependency
     (`ActOccurrence`'s tenant-required gap) that the booking-only path avoids entirely.
  3. **`AddEventParticipantToClientBaseHandler`'s own signature is unaffected.** Its caller becomes an
     `IOutboxEventHandler` in the Relationships module subscribing to `BookingConfirmed`, filtering on
     `TenantId is null`. Its `KnownOrphans` entry is removed once that consumer exists.
- Impacted Docs: this entry; `docs/domain/invariants.md` (`INV-REL-002` formalized in the same change —
  it existed only in code comments/decision-log/tests before this); DEC-107 (chain-pointer added, that
  entry itself left as originally recorded, matching this file's own convention for correcting a prior
  already-merged entry).
- Risks if Delayed: none new — #5126 was already correctly held open rather than implemented against a
  guessed answer. The risk this entry removes is the class DEC-107's own correction named: implementing
  against an unruled premise (a second aggregate, or an attendance gate) would be work built on an
  answer the owner had not yet given.
- Next Action: #5126 implemented in slices — (1) `Booking`/`BookingSubject`/nullable-tenant change, (2)
  the venue-less booking entry surface, (3) the `BookingConfirmed` outbox consumer wiring +
  `KnownOrphans` removal. Tracked under #5126.
- **Addendum (2026-09-05, before #5158's implementation started):** decision 1's blast radius was
  measured incompletely before this entry was recorded — the domain-design pass counted only
  `Booking.Create`'s 5-6 tenant-scoped CALLERS, not the far larger set of existing READERS of
  `Booking.ClientId`/`Booking.TenantId`. Measured directly: ~90 files across Attendance, Memberships,
  Payments, CRM, and Web (notification handlers, adapters, endpoints), plus ~30 tests, read one or both
  properties expecting their current non-nullable types. A naive rename to `Subject`/nullable `TenantId`
  would force edits across that entire perimeter for no behavioral reason — none of those consumers can
  ever see a venue-less booking today, because DEC-107 already keeps Attendance/Memberships/Payments
  tenant-required and out of this feature's scope.
  This does NOT reverse decision 1 — `Booking` still gains `BookingSubject` and a nullable tenant, no
  second aggregate — it constrains HOW: `ClientId` and `TenantId` stay public, non-nullable properties
  with their current names and types, computed from nullable backing storage and throwing only for a
  venue-less booking (`booking.client_id_not_applicable_for_platform_subject` /
  `booking.tenant_id_not_applicable_for_platform_subject`) — a state no existing caller can produce or
  reach. `INullableTenantOwned.TenantId` is satisfied via an explicit interface implementation reading
  the same nullable backing field, which `DomainEventOutboxInterceptor` already dispatches through the
  interface reference (verified against its source), so this needs no interceptor change. Net effect:
  zero edits to the ~90-file existing consumer set; only `Booking.cs`, its four domain events, and
  `BookingDbContext`'s mapping change in #5158.

## DEC-120
- Title: Recovery for a Telegram-only account is an SMS one-time code to the account's own number —
  a reserve authenticator stays optional, and the product may remind rather than require
- Status: Decided
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-06, answering #5225 directly), recorded by Zenbook
- Supersedes: nothing. Closes the question DEC-116 left open and named as open ("whether and when a
  Telegram-only account is offered or required to add one is genuinely undecided"), which #5138 did not
  answer — #5138 shipped the proactive skippable offer and closed, leaving "what happens when access is
  ALREADY lost" without an owner.
- Related: #5225 (this task), #5132 (parent Feature), DEC-116 (phone is the identifier; the risk this
  entry closes is the one DEC-116 explicitly did not close), DEC-117 (SMS as a reserve verification
  channel — the channel this ruling spends), #5147 (`TurboSmsSender` / `SendPhoneVerificationCodeCommand`,
  shipped), #5143 (`CompletePhoneSignupPage`, the one place that channel is wired today), #5138
  (`secure-your-account`, the proactive offer this ruling leaves optional), #5154 (the adjacent boundary
  question, still open)
- Context: #5225 offered the decider three options — (а) require a second authenticator at Telegram-only
  registration, (б) support-assisted recovery, (в) one-time backup codes. All three were framed as new
  mechanisms. Measured before the ruling (Zenbook, 2026-09-06) and put to the owner as a fourth option
  the issue had not listed: **the channel that can prove ownership of a phone number already exists in
  this codebase and is already paid for.** `TurboSmsSender` and `SendPhoneVerificationCodeCommand` are
  live (`src/Modules/Platform/FlowOS.Modules.Platform.Infrastructure/Identity/TurboSmsSender.cs`), and
  DEC-117 already ratified the invariant that makes them sufficient: *a number becomes the key only
  after some channel has proved ownership of it* — Telegram by push, SMS by pull, both proof. What is
  missing is not a channel but a **door**: the OTP is wired only into the signup path
  (`HandleCompletePhoneSignup`, `AccountEndpoints.cs:1415`) and into nothing on the sign-in side.
  So recovery is a new door onto an existing channel, not a new mechanism — cheaper than (б) or (в),
  and, unlike (а), it costs nothing at registration.
- Amended by #5290 (DEC-122 ruling 5): ruling 1's SMS channel is no longer unconditional. An account
  created through the Telegram door has its `PlatformTelegramBinding` issued in the same operation
  that creates the user (`TelegramSignInRegistration`) — exactly the population this ruling was written
  for, and exactly the population where the free channel is already guaranteed. Recovery now checks for
  an active binding first and sends the same `PhoneVerificationCode` over Telegram when one exists; SMS
  remains the channel only when no binding exists. The confirm step, the anti-enumeration guarantee, and
  the door itself (`/account/forgot-password`, ruling 3) are unchanged — only which channel phase one
  spends the code on.
- Decision:
  - **Two owner rulings:**
    1. **Recovery is an SMS one-time code to the account's own number.** A person who has lost the bound
       Telegram account proves the number again through the reserve channel and is let back into the
       account that number already keys.
    2. **A reserve authenticator (email+password, Google, Meta) stays OPTIONAL.** The product **may
       remind** that adding one is what recovery depends on; it may not require one. Option (а) is
       rejected — the friction lands on the simplest door in the whole feature, and rejecting it is what
       keeps that door simple.
  - **This is option (г), not one of the three #5225 listed**, and it changes what the optional reserve
    is FOR. Under DEC-116 a reserve authenticator was the only way back in, which is why its optionality
    was uncomfortable. Under this ruling the number itself is the way back in, and a reserve
    authenticator is what covers the case the number cannot: see the limit below.
  - **The limit, stated rather than glossed:** SMS recovery returns the person who still controls the
    SIM. It does **not** cover someone who lost the number itself (SIM gone, number recycled by the
    carrier, travelling without it). For exactly that person the optional reserve authenticator is still
    the only way back, which is why ruling 2 says *remind* rather than *never mention* — the reminder is
    honest about a real residual gap, not a growth nag.
  - **What the reminder is, and what it is not** — derived from ruling 2, not separately ruled: the
    existing `secure-your-account` screen (#5138) already is the proactive offer and stays exactly as it
    is (skippable, shown once, holds nothing). "Remind" permits repeating that offer somewhere a person
    already is; it does not permit a gate, and `page-canon.md` §5's hard-gate mechanism remains
    explicitly NOT the pattern here. **Where and how often the reminder appears is not ruled and is not
    invented here** — it is a UI question for its own issue with its own canon.
  - **Two further owner rulings, 2026-09-06, same conversation** (asked as a fork with three options,
    answered as options 2 + a scope addition):
    3. **The recovery door is the EXISTING `/account/forgot-password`, widened** — not a new route and
       not a third sign-in method. One door named "I cannot get in" holding two paths: a reset link by
       email (unchanged) and an SMS code to the account's number (new). Rejected alongside it: a separate
       recovery page (a person who has neither password nor email would have to know which of two doors
       is theirs) and promoting SMS to a general sign-in method (wider than the ruling in 1, and it would
       make every ordinary sign-in cost money).
    4. **The pre-gate registration form stops asking for what the gate collects behind it.** Registration
       is: phone → confirm → gate. The gate is where Имя and Дисциплини are required and where email and
       password may be added; asking for them again in front of the gate is duplication. **This is
       #5236's scope, not #5225's** — #5236 already had to make that door two-phase (phone → code →
       account), and dropping the redundant fields is the same rewrite, not a second one.
  - **What ruling 3 costs, and why it is still the cheaper door:** `/account/forgot-password` stops being
    "forgot password" and becomes "cannot get in", which is a rename of the concept but not of the route.
    Its ratified anti-enumeration behaviour (`AccountEndpoints.cs:315`, "always redirect to the same
    'sent' state") is **inherited by the SMS path rather than argued again** — the phone path likewise
    always advances to the code step whether or not an account exists for that number, and simply sends
    no SMS when there is none. That also means no SMS is ever bought for a number nobody registered.
  - **The invariant SMS recovery must respect, inherited unchanged from DEC-116:** signing in through
    the recovery door proves the number, so it may restore access and permit binding a NEW Telegram
    account (DEC-101's revoke-on-rebind is the mechanism). It must never become a path to *change* the
    account's number — that still requires proving ownership of the *new* number. Recovery unlocks the
    account; it does not move the key.
- Impacted Docs: this entry; `docs/ui/pages/account/secure-your-account/spec.md` (its "genuinely
  undecided" passage no longer describes the current state — corrected in this same change); DEC-116 and
  #5138's spec are left as originally recorded, matching this file's convention for a prior merged entry.
- Risks if Delayed: none remaining for the ruling itself. **One risk this entry does NOT close and which
  it makes SHARPER** (measured by Zenbook while grounding this ruling, filed separately): the
  email-registration door (`HandleRegister`, `AccountEndpoints.cs`) takes a typed phone number, makes it
  the account key (`UserName` via `AccountPhoneKey`), and leaves `PhoneNumberConfirmed = false` — no
  channel proves it, which is exactly the shape DEC-117 named as the defect. Under DEC-116 that was
  already wrong; under THIS ruling it is worse, because the number is now also the recovery path, so an
  account keyed on an unproven number hands both the key and its recovery to whoever typed it. It also
  blocks the real owner: `TelegramSignInRegistration.cs:73` refuses registration when
  `FindByNameAsync(phoneKey)` already resolves.
- Next Action: #5225 implements the recovery door (SMS OTP → sign in to the account that number keys),
  with a test that exercises the case the issue is actually about — an account holding no password, no
  email and no social login recovers access without Telegram. The reminder's placement is a separate UI
  issue. The `HandleRegister` defect above is filed on its own and is not folded into this task.

## DEC-121
- Title: The auth surface is ONE door and one field — the phone number. Email/password, Google and Meta
  move behind the "other ways" sheet, and everything a new account still lacks is collected by a
  settings gate after the code, not by the door
- Status: Decided
- Supplemented: **Supplemented by DEC-290 (D32-A1):** the door is one for sign-in and sign-up; the separate registration page is only a redirect and is removed with its POST door.
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-06, stated three times before it was acted on — see Context),
  recorded by Zenbook while implementing #5236
- Supersedes: nothing in DEC-116, which it APPLIES. DEC-116 ruling 1 ("the account key is the phone
  number") and rulings 4-5 ("email is a reserve", "Google and Meta are also reserve") describe exactly
  this surface; the door had simply never been rebuilt to match them.
- Related: #5236 (the task this landed in), DEC-116 (the model), DEC-117 (SMS is a channel that proves
  a number — the pull half), DEC-120 (SMS to the account's own number is recovery), #5143
  (`CompletePhoneSignupPage`, the two-phase shape reused), #5205 (a person named after their email
  address is what forcing a name at the door was avoiding — the gate answers it instead),
  `docs/ui/pages/account/sign-in/spec.md` (canon rewritten in the same change)
- Context: #5236 was filed as an invariant bug — the email registration door made a TYPED number the
  account key with nothing behind it — and was first implemented as a two-phase version of that same
  door: name, email, password, phone, then a code. That is a correct fix to the invariant and still the
  wrong surface, because it keeps asking for four things to establish an identity that DEC-116 says is
  one thing. The owner had said "on the registration or login form there is ONLY a phone field" three
  times before it was built the other way; that is recorded here rather than in a session note because
  a ruling repeated three times and still not visible in the code is a documentation failure, not a
  listening one.
- Decision:
  1. **One door, one field.** `/account/sign-in` asks for a phone number and nothing else. The number is
     known → this is a sign-in; the number is new → this is a registration. The person does not have to
     know which they are doing, so the `Вхід / Реєстрація` dock key is REMOVED — there is nothing left
     for it to switch between.
  2. **The code is what authenticates and what registers.** One SMS one-time code, the channel DEC-117
     ratified and DEC-120 already spends on recovery. An account created this way exists only after the
     code, with `PhoneNumberConfirmed = true` — which is #5236's invariant satisfied by construction
     rather than by a check.
  3. **Email+password moves into the "other ways" sheet**, beside Google and Meta — a master-detail
     list of reserve authenticators, which is what DEC-116 rulings 4-5 already called them. It is a way
     to sign IN to an account that exists; it is no longer a way to create the key.
  4. **What a new account still lacks is collected AFTER the code, by a settings gate**: the name
     (required — otherwise a person is named after their phone number, the same defect #5205 fixed for
     the address) and an email for recovery (optional). Then the disciplines gate, as today.
- Consequences: the sign-in surface loses three of its five fields and one dock key; `HandleRegister`'s
  email/password/name path stops being a registration door and its two-phase form (built earlier in
  #5236) is superseded before it ever shipped. Existing accounts are unaffected — their email+password
  still signs them in, from the sheet.
- Risks if Delayed: every day the door asks for four things, the product contradicts its own identity
  model in the one place every user meets it first.

## DEC-122
- Title: Telegram is the PRIMARY confirmation branch of the phone door; SMS is an alternative the
  person chooses, not a fallback the server picks
- Status: Decided
- Supplemented: **Supplemented by DEC-297 (D33-K-B1):** a booking made without an account gets a personal link without an SMS of its own (the cost of DEC-122 item 5); an SMS with the link only for a paid booking.
- Superseded: **Superseded in part by DEC-290 (D32-A5, K-A5):** items 1 and 2 — the code of the door is sent by SMS and «Отримати код у Telegram» is the reserve path; the cost of SMS is accepted knowingly. The rest stands: the response does not reveal whether a number is bound to Telegram (#5249); the fallback after a failed send to a chosen Telegram chat (item 6).
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-07), recorded by Zenbook while implementing #5284
- Supersedes: DEC-121 ruling 2 ("**The code is what authenticates and what registers.** One SMS
  one-time code…") in the part that made SMS the door's ONLY channel. Everything else in DEC-121
  stands — one door, one field, the code as both authentication and registration, email/Google/Meta
  behind the sheet. DEC-117 is NOT superseded: SMS remains a channel that genuinely proves a number
  (the pull half), and both channels remain proof. What changes is which one the door reaches for
  first, and that it reaches for the other one at all.
- Related: #5284 (the task this landed in), DEC-116 ruling 2 (Telegram as the confirming channel —
  this restores its primacy at the door), DEC-117 (SMS as a proof channel, added the day after
  DEC-116), DEC-121 (the one-door surface this shapes), #5286/#5287 (copy for the Telegram door's two
  refusals, needed once the door actually reaches that endpoint), #5147 (TurboSmsSender),
  `docs/ui/pages/account/sign-in/spec.md` (canon updated in the same change),
  flowos-ops#1897 (the missing `TurboSms__*` compose passthrough, found by the same outage)
- Context: On 2026-09-07 the owner entered a phone number on staging, pressed the confirm key, and got
  «Не вдалося надіслати код підтвердження. Спробуйте ще раз.» No stand has ever had a TurboSMS
  credential (#5147 shipped the sender; filing the account was left as separate operational work), so
  the door's only channel refused — and because that door is the ONLY door since DEC-121, nobody could
  sign in at all. Two things were visible in the wreckage. First, the Telegram half was not missing
  from the codebase: `TelegramSignInEndpoints` mints a code, sets the `flowos-tg-signin` cookie,
  redirects to the bot deep link and completes by issuing the auth cookie, and
  `PlatformTelegramVerificationHandler` already claims both the `/start` that carries the code and the
  shared contact. It is live and **nothing in any `.razor` links to it** — measured on staging, whose
  sign-in page contains zero occurrences of the string `telegram`. Second, the ordering had inverted
  without a decision saying so: DEC-116 ruling 2 made Telegram the confirming channel, DEC-117 added
  SMS as a second proof channel the next day, and DEC-121 — reading DEC-117 — built the door on SMS
  alone. No entry ever ruled that Telegram should stop being first; it simply stopped being reached.

  Recorded for the next reader, because it cost a P1 filed on a wrong premise: this issue was closed
  once as "not a defect" **and that closure was correct on the artifacts**, since the canon spec says
  "Step one sends an SMS code" and DEC-117 reads as promoting SMS. The artifacts were not wrong about
  themselves; the decision behind them had never been stated. An issue that contradicts the canon is
  sometimes the canon being out of date, and only the owner can settle which — so the useful move is to
  ASK rather than to close or to build.
- Decision:
  1. **The door's primary branch is Telegram.** The confirm key on `/account/sign-in` takes the person
     to the Telegram deep-link flow that already exists; that is the branch the surface leads with.
  2. **SMS is an alternative the PERSON chooses, always visible beside it** — «надіслати SMS» or
     equivalent, present on the door from the first paint, not revealed after a failure.
  3. **The server does NOT fall back on its own** (owner ruling, asked and answered 2026-09-07). The
     reason is that the commonest reason Telegram "does not work" is invisible to the server: the
     person does not have Telegram. No channel-health check can detect that, so a silent server-side
     fallback would still leave exactly those people stuck while looking correct from the inside — the
     same shape as the outage this entry came from. A visible choice cannot fail that way.
  4. **Both channels still confirm the number** (DEC-117 unchanged). A number proved by either becomes
     the key with `PhoneNumberConfirmed = true`; neither is a lesser proof.
  5. **And the reason to prefer it is COST, which makes this a preference beyond the door** (owner,
     same ruling): «телеграм дает возможность бесплатной верификации в отличии от смс, так что
     предпочтительней использовать его там, где это позволяет ситуация». Telegram verification is
     free; every SMS is money — from 1.26 UAH at the provider's own list price, against a staging
     balance of 13.00 UAH measured the same day, i.e. about ten messages. So «prefer Telegram where the
     situation allows» is a standing preference for every verification surface, not a rule about one
     screen. «Where the situation allows» is the owner's own qualifier and is doing real work: it is a
     preference, not a prohibition on SMS.

     The surfaces that spend an SMS today, measured 2026-09-07 (three; a fourth,
     `/account/phone-otp/send`, is a live endpoint that no door calls yet):

     | Surface | Spends SMS for | Is a Telegram binding available? |
     |---|---|---|
     | `/account/sign-in` phone door (#5236/DEC-121) | confirming the number at the door | **sometimes** — corrected by #5292, see below |
     | recovery, `HandleForgotPasswordPhone` (#5225/DEC-120) | re-proving the number of an account with no password and no email | **YES, by construction** |
     | post-OAuth completion (#4821) | a Google/Meta registrant supplying a phone | unknown — they came from a different provider |

     The first row read "not yet — this is where one is created" when this entry was written, and that
     was wrong about half of its own traffic: the door is a SIGN-IN door as well as a registration one
     (DEC-121 — it does not know which until step two), so a returning person's number frequently keys an
     account that already holds an active `PlatformTelegramBinding`. #5292 makes the door ask, and send
     the code into that chat instead of buying an SMS. The reason it cannot say so on screen is the
     enumeration constraint below: naming the channel would answer both "is this number registered" and
     "does that person use Telegram". The choice is therefore invisible by construction, which is also
     why the code step's copy must stay channel-neutral — it already is ("We sent a code to {0}").
  6. **A FAILED send to an already-chosen Telegram chat falls back to SMS** (owner ruling, 2026-09-07,
     amending ruling 3; #5300). Ruling 3's own justification was that the commonest reason Telegram "does
     not work" — the person simply does not have it — is invisible to the server, so no channel-health
     check can save those people and a silent fallback would only look correct while stranding a
     different set of them. That argument is about the CHOICE of channel, and does not extend to a
     channel already chosen: the branch above is reachable only when an active `PlatformTelegramBinding`
     already exists, so a send that fails there is not "does not have Telegram" — it is a blocked bot or a
     deleted account, and `IPlatformTelegramBotSender.SendAsync` reports that failure rather than hiding
     it. #5290 already used this same visibility argument to justify recovery falling back to SMS
     (DEC-120's door); leaving the sign-in door on the old reading meant an account with no password and
     no email (DEC-116/DEC-121) had no way out at all once its bound chat went dead — raised on #5292's
     review (comment 5568848649), not decided there, and left as #5300 for exactly this ruling.
     Implementation constraints, unchanged from ruling 5: the response must stay byte-identical whether
     Telegram delivered, SMS delivered instead, or neither did — the anti-enumeration guarantee (#5249)
     governs the failure path as much as the happy one — and the fallback texts the code Telegram already
     minted rather than issuing a second one (the #5299 fix), so `FindLatestAsync`'s
     `CreatedAtUtc`/`Guid`-tiebreak ordering can never surface the undelivered row over the one the person
     is about to receive.

     The middle row is the sharpest case and was found by following this ruling rather than the door:
     DEC-120 spends an SMS there *because* an account created through the Telegram door has neither a
     password nor an email — and such an account is created together with its `PlatformTelegramBinding`
     (`TelegramSignInRegistration` issues the binding in the same operation that creates the user). So
     recovery pays for the reserve channel in exactly the population where the free one is guaranteed
     to exist. That is a defect this entry names but does not fix; it gets its own task.
  7. **The SMS alternative is rendered only when an SMS can actually be sent** (owner ruling,
     2026-09-08, narrowing ruling 2; #5355). Ruling 2 puts the link on the door from the first paint,
     and that presumes the channel exists. On 2026-09-08 it did not exist on ANY stand: `TurboSms__ApiKey`
     and `TurboSms__Sender` are empty on prod and staging alike, because the sender name is still refused
     by the operator's moderator (#5284's operational half, still open). `ISmsSender.IsConfigured` is
     therefore false, `SendPhoneVerificationCodeCommand` refuses before minting a code, and every press
     ends in `auth.sms_provider_not_configured` rendered as `otp_unavailable`. **A link whose only
     possible outcome is a refusal is not the alternative ruling 2 guarantees** — it is the shape of the
     outage this whole entry came from, moved one control to the left.

     **This does not weaken ruling 3.** Ruling 3 forbids the SERVER choosing the channel on the person's
     behalf, and its justification is a fact about VISIBILITY: whether the person has Telegram is
     invisible to the server, so no check can save them. Here the server is not guessing about the person
     at all — it states a fact about ITSELF, that it holds no SMS channel. That fact is not invisible; it
     is the most certain thing the server knows, and it is static configuration rather than a
     channel-health check. Reacting to a FAILED send remains forbidden, with ruling 6 as the single
     narrow exception.

     **This is a precedent already in the canon, not a new principle.** The social sign-in sheet has
     always listed "only configured providers … never a placeholder for an unconfigured provider"
     (`docs/ui/pages/account/sign-in/spec.md`, canon vocabulary). This ruling puts the SMS alternative
     under that same existing rule; it does not invent one for it.

     **The gate is `ISmsSender.IsConfigured` and deliberately NOT an environment check.** It is the same
     predicate the handler refuses on, so the surface and the refusal cannot disagree — a mismatch there
     would be a link that appears exactly when pressing it fails. An environment gate ("hide on prod")
     was considered and rejected by the owner in the same ruling: prod and staging are BOTH unconfigured
     today, so it would leave the dead link precisely where the door is tested, and it would need a
     second hand-made change on the day the credential lands. The configuration gate self-heals instead.

     **Named and NOT fixed here:** this gate hides A channel, and nothing in it stops it hiding the LAST
     one. If the platform bot token were ever also absent, the door would render a primary branch that
     cannot complete and no visible alternative at all — the DEC-122 outage again, with the cue removed.
     That belongs to whichever surface owns "the door has no working channel", and it gets its own task
     rather than a silent guard here.

- Risks if Delayed: the product's only door depends on a paid third-party credential that has never
  been filed, while the free channel it was designed around sits in the codebase unreachable. Until
  this ships, a TurboSMS outage — or simply the account lapsing — is a total sign-in outage, and the
  copy makes it look like a transient blip (#5278).
- Next Action: #5284 carries the canon update (this entry + `docs/ui/pages/account/sign-in/spec.md`)
  and is then decomposed into implementation tasks. Explicitly NOT decided here and left to those
  tasks or to their own rulings: what the code step looks like when the person came back from Telegram
  versus from an SMS, and whether the SMS alternative stays offered to someone who has a working
  Telegram binding already.

## DEC-123
- Title: Resolves DEC-107 point 5's deferred question (#4953) — who establishes the teacher→student
  channel-right. Extends DEC-097/DEC-119's chain; amends neither. The student's own booking is the
  common establisher (DEC-119), manual teacher-establish is the named exception, and the
  channel-right's delivery/revocation half is deferred because it has no state to defer TO, not
  merely a missing consumer
- Status: Decided (design convergence inside DEC-032/DEC-033/DEC-119's already-ratified terms — not a
- Supplemented: **Supplemented by DEC-276 (D27-G2):** a booking of a rented slot forms the teacher → student edge by the same path as a venue-less booking.
  new owner ruling; DEC-107 point 5 framed this explicitly as the trio's own design question, not a
  tenancy one, and left it to be resolved at this level)
- Priority: P3
- Owner: converged 2026-09-07 in team chat by Yoda (QA session), Zenbook and Tesseract, answering
  #4953's open question (deferred there by DEC-107 point 5); recorded by QA
- Related: DEC-032 (consent principle), DEC-033 (`Relationships` context, two independent edges),
  DEC-097 ruling 5 (a studio-derived act does not supply consent for an edge — on consent grounds, not
  tenancy), DEC-107 point 4/5 (unblocked the trio; deferred this question here), DEC-119 (booking
  confirmation alone authorizes the no-studio `ClientBase` write), #4953, #2559 (the trio's orphan
  history), #4908 (Учні withdrawn from the feed pending this)
- Context: `EstablishTeacherEdgeHandler`/`SeverTeacherEdgeHandler`/`GetStudentsForTeacherHandler` have
  had no caller since written (`OrphanedHandlerGuardTests.KnownOrphans`); `TeacherStudentEdge.Open()`
  (`src/Modules/Relationships/.../Aggregates/TeacherStudentEdge.cs`) carries only the EDGE-001 self-edge
  guard — blueprint §4's option 1 (teacher opens, student's `RevokeChannel()` is the counterweight) is
  what the aggregate already implements, and DEC-032's consent principle does not reach this edge at
  all: it governs binding a *tenant-local* record to a platform identity (`LinkedActorId`); this edge
  binds two already-registered platform actors to each other, so "option 2, strictly per DEC-032" was
  never actually a derivation from DEC-032 — it would be a new decision amending DEC-033/blueprint §4.
  Re-measured 2026-09-07, unchanged since the 2026-09-02 thread: all four handlers (Establish, Sever,
  GetStudentsForTeacher, RevokeRelationshipChannel) remain in `KnownOrphans`.

  Two findings from this convergence change the picture the 09-02 thread had:

  1. **A second, already-shipped and already-ratified caller of `TeacherStudentEdge.Open()` exists.**
     `AddEventParticipantToClientBaseHandler` (`AddEventParticipantToClientBaseCommand.cs:62`) calls
     `TeacherStudentEdge.Open(TeacherId, ParticipantActorId)` directly — a different call site from
     `EstablishTeacherEdgeHandler`. It is invoked by
     `AddEventParticipantOnVenuelessBookingConfirmedHandler`, an `IOutboxEventHandler` on
     `Booking.Domain.Events.BookingConfirmed`, registered live at `Program.cs:538`, filtered to
     venue-less (`TenantId is null`, `Subject.Kind == PlatformActor`) bookings only (#5160/DEC-118/
     DEC-119). **DEC-119 already ratified this path's consent story**: booking confirmation alone (not
     attendance) authorizes the write, because it is the student's own authenticated action, satisfying
     DEC-032 directly. So in the common case — a venue-less booking — the edge already opens itself
     today, on the *student's* action, with neither a teacher click nor #4953 shipped at all.
  2. **The student's counterweight is not merely unwired — it has nothing to be wired TO.**
     `TeacherStudentEdge` persists exactly `Id`, `TeacherId`, `StudentId`, `IsTrusted`, `EstablishedAt`.
     `RevokeChannel()` raises `RelationshipChannelRevoked` and persists no field — there is no
     `ChannelRevoked`/similar bool a consumer, a future student screen, or a second call to
     `RevokeChannel()` itself could ever read to answer "does this teacher currently have channel-right
     for me?" (`IsTrusted` proves the aggregate can hold a flag fine — this is an omission in the model,
     not a limitation of it.) Independently verified by two of the three convergence participants
     reading the aggregate directly. Combined with zero consumers of `RelationshipChannelRevoked` and
     zero consumers of `TeacherEdgeEstablished` (grepped uncapped, controlled against a bogus symbol
     that correctly returned 0), and zero occurrences of `INotificationChannel` anywhere in `src/`
     (the blueprint §4/§13.4 phrase is aspirational, not shipped) — no notification/delivery feature
     rides on channel-right today, in either direction.
- Decision:
  1. **Establisher, reframed as the common case first, per the DEC-119 finding above: the student's own
     booking is the ordinary establisher**, via `AddEventParticipantToClientBaseHandler` — already
     shipped, already ratified by DEC-119, unaffected by this entry.
  2. **`EstablishTeacherEdgeCommand`/`SeverTeacherEdgeHandler` ship as the named exception**, for a
     relationship formed outside any booking — referral, an offline/walk-in-turned-platform student, a
     cross-studio contact — where there is no `BookingConfirmed` event to hang consent on. This is
     option 1 (teacher-initiated, matches the shipped `Open()`/`Sever()` contract with no consent gate
     beyond the self-edge guard) and is legitimate on the same grounds the 09-02 thread already
     established: DEC-032 does not reach this platform-to-platform edge, so a teacher opening their own
     outgoing edge is not a unilateral studio action and needs no new consent mechanism to be
     constitutional. Both callers open the same aggregate the same way; neither opens the *other* side's
     edge, and neither requires the other's consent under DEC-032/DEC-033's existing terms.
  3. **`RevokeRelationshipChannelHandler` and the channel-right delivery mechanism stay out of #4953's
     scope**, taking the issue's own bullet-3 escape hatch ("свідомо лишається поза скоупом із записаною
     причиною") — but the recorded reason is precise, not "needs a consumer": wiring the handler alone
     would not create real protection, because `TeacherStudentEdge` has no persisted state a consumer
     could ever read. Making the deferred piece real needs (a) an aggregate change — a persisted
     channel-right/revoked flag, not just an Application-layer handler — and (b) an actual notification
     consumer, and no delivery pipeline (`INotificationChannel` or equivalent) exists anywhere in `src/`
     for it to consume into. Building that pipeline now is a disproportionate, separate feature, not a
     wiring gap in this issue.
  4. **DEC-119 settles the `ClientBase`-write consent question only — it does NOT settle delivery
     consent, and this entry does not extend it to.** Consent to appear in a teacher's client base
     (DEC-119, DEC-032) is a different question from consent to be messaged through the channel-right
     (still-unbuilt, still deferred by point 3). A future reader must not cite DEC-119 as having already
     answered the notification question — it has not.
  5. **Because no code delivers anything on `TeacherEdgeEstablished` or `RelationshipChannelRevoked`
     today (verified, point 2 above), shipping Establish/Sever now introduces no LIVE spam exposure** —
     there is no delivery mechanism for it to travel through yet. The exposure is latent, not active: it
     activates the day someone builds a teacher→student notification feature without also building the
     persisted revoke state this entry names.
  6. **Guardrail, shipped as part of #4953 itself, not deferred with the rest:** a new architecture test
     (sibling to `OrphanedHandlerGuardTests`, applying its own #3664 lesson — enumerate from what is
     *declared*/reachable in code, never merely from what is *registered*, or the guard is gamed by
     unregistering one line) that fails if any code outside the `Relationships` module reads a
     `TeacherStudentEdge` for a delivery/notification purpose while `TeacherStudentEdge` still has no
     persisted revoked state and `RelationshipChannelRevoked` still has no consumer. This is what keeps
     point 3's deferral from silently expiring the day a future notification feature ships without
     anyone having read this entry — the same failure `AGENTS.md` → *Evidence* names as "written three
     times is not written."
- Constitutional alignment: Article II (channel-right stays a grant, never contact data — unaffected by
  either caller); RES-009 (edge ≠ ledger; edge ≠ occurrence — unaffected); DEC-032 anti-capture (both
  callers of `Open()` are the owning actor's own action — the student's confirmed booking or the
  teacher's own click — never a studio's).
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §4 (note the DEC-119 auto-path as the
  common-case second caller of `Open()`, teacher-establish as the named exception) and §13.4 (note
  channel-right delivery is *unbuilt*, not merely unwired — a stronger claim than the current text
  makes); `docs/ui/pages/me/feed/spec.md` L269 (restore «Учні» to the role inventory once the trio
  ships; the row-law/welcomed-history bullets stay under Discrepancies until channel-right delivery —
  separate, tracked below — actually ships) and `component-canon.md` §6a.
- Risks if Delayed: the four handlers keep teaching "known orphan" as a permanent state rather than a
  pending one; `AddEventParticipantToClientBaseHandler`'s automatic edges keep accumulating with the
  trio's own read/manage side still absent, so a teacher who already has students via the booking path
  still cannot see or manage them from any screen.
- Next Action: implement #4953 — wire Establish/Sever/GetStudentsForTeacher (decision 1/2), add the
  guardrail test (decision 6), leave Revoke out of scope citing this entry (decision 3/4). File a
  separate follow-up issue for "teacher↔student channel-right delivery" (persisted revoked flag + a
  real consumer + whatever notification pipeline it needs), referencing this entry, before the guardrail
  test's exception is ever touched.
- Addendum (#6652, no owner ruling — a record of the named exception's second door): a teacher's personal
  invitation (`TeacherStudentInvitation`, `Relationships`, `IPlatformOwned`) is a further path to point 2's
  named exception. `AcceptTeacherStudentInvitationHandler` calls `TeacherStudentEdge.Open` directly — a
  third caller beside `EstablishTeacherEdgeHandler` and `AddEventParticipantToClientBaseHandler` — so that
  spending the token and opening the edge share ONE `SaveChanges`. Same factory, same EDGE-001 guard, same
  `TeacherEdgeEstablished`; the invitee's acceptance is the consent, and an existing edge (including one
  whose channel the student revoked) is left as it is. It creates no CRM `Client` (DEC-097). Nothing is
  delivered (point 5 stands); point 6's guardrail is unaffected because the flow only WRITES an edge.
- Addendum (#6663, no owner ruling — a limit chosen and recorded; change it with the settings, not a DEC):
  the invitation's two doors are bounded, because minting a link is free and `/invite/{token}` is
  anonymous. **Issue**: 30 per teacher per 24 h (fixed window), checked in `TeacherStudentInvitationClient`
  before any handler runs, so a refused call writes nothing. **Lookup/accept**: 60 per source IP per 10 min
  on `/invite/{token}` (the one door for preview AND accept, studio and teacher tokens alike), checked
  before any token is read so a refused source learns nothing about whether a token exists. Both refuse
  with `relationships.invitation_rate_limited` (an `InvalidOperationException` on the teacher's page; a
  redirect to the sign-in screen's banner for the anonymous door). One singleton,
  `TeacherInvitationRateLimiter`, in memory — the shape `ConductorPhoneAddRateLimiter` (#6362) already set;
  the two budgets are separate partitions, and each teacher/IP is its own partition, so nobody spends
  another's. A restart resets the counters: accepted for a spam brake that is not a quota. Settings:
  `RateLimiting:TeacherInvitation:{Enabled,IssuePerTeacherPermitLimit,IssuePerTeacherWindowHours,
  LookupPerIpPermitLimit,LookupPerIpWindowMinutes}`. The IP limit is deliberately generous (a studio's
  shared wifi is one IP); a revoked invitation does not refund the teacher's budget.

## DEC-124
- Title: #5329 ships the persisted channel-right state DEC-123 point 3 named, and takes that same
  entry's own escape hatch for the consumer half — no platform-scoped delivery channel exists for a
  narrower-than-pipeline consumer to act through, so this entry records the minimal contract a future
  one must honor instead of guessing at product copy/delivery UX this issue was never asked to design
- Status: Decided
- Priority: P3
- Owner: QA session (Yoda), 2026-09-07, closing out #5329's own acceptance criterion ("if genuinely not
  buildable narrower, satisfied instead by a recorded DEC/ADR naming the minimal contract the eventual
  pipeline must honor")
- Related: DEC-123 (point 3's deferral, point 6's guardrail — `TeacherEdgeDeliveryReadGuardTests`),
  DEC-032 (consent), RES-009 (channel-right privacy keystone), ADR-0015 (transactional outbox — the
  delivery mechanism a future consumer would register against), `docs/architecture/domain/
  notification-pipeline-blueprint.md` (the aspirational multi-channel design DEC-123 point 3 already
  called disproportionate to build now), #5329
- Context: #5329's acceptance criteria asked for "at least one real consumer of TeacherEdgeEstablished
  and/or RelationshipChannelRevoked... that reads the persisted channel-right state before acting -
  narrowly scoped, not a generic INotificationChannel pipeline." Measured before writing any consumer
  code: the only delivery mechanism that actually ships today, `Notifications.Application
  .RequestNotificationCommand` (consumed by e.g. `BookingConfirmedNotificationHandler`,
  `src/Web/FlowOS.Web/Notifications/`), takes a `TenantId` as its first parameter and is tenant-scoped
  end to end — every existing `IOutboxEventHandler` that calls it resolves a tenant-scoped `ClientId`
  first. `TeacherStudentEdge` is `IPlatformOwned`; neither `TeacherId` nor `StudentId` carries a
  `TenantId`, and there is no tenant to resolve one from (a teacher↔student edge can span two people who
  have never shared a studio). The only channel capability in this codebase that is genuinely
  platform-scoped — the Telegram platform bot speaking to a person before any studio exists
  (`PlatformTelegramBinding`, DEC-101/ADR-0005) — has no message copy, opt-out, or rate-limit design for
  this trigger anywhere in `docs/`, and inventing one here would be exactly the "guess at requirements"
  AGENTS.md's own Output Style rule forbids: a teacher gaining or a student revoking channel-right has
  never been specified as something that sends the OTHER party a message, only as something that GATES
  a future message. Building a one-off Telegram send for this single trigger, with no product decision
  behind its copy, would not be "narrower" than the pipeline DEC-123 point 3 already rejected — it would
  be the same disproportionate feature wearing a smaller hat, and it would ship real user-facing text
  nobody reviewed.
- Decision:
  1. **No consumer ships in #5329.** `TeacherEdgeDeliveryReadGuardTests.NoConsumerOutsideRelationshipsReadsTheEdgeForDelivery`
     stays exactly as strict as before this issue — re-measured 2026-09-07, zero consumers of either
     `TeacherEdgeEstablished` or `RelationshipChannelRevoked` exist anywhere in `src/` (same grep-with-
     control method as DEC-123 point 2).
  2. **The minimal contract the eventual consumer must honor, recorded now so it does not have to be
     re-derived under time pressure when a delivery pipeline finally exists:**
     - It MUST live inside the `Relationships` module (`src/Modules/Relationships/**`), or be gated
       through a published `Relationships` query the way `TeacherClientProfile`'s cross-module readers
       already are (§13.5 of the blueprint) — never a bare cross-module read of `TeacherStudentEdge`
       from a handler that lives elsewhere, which is exactly what
       `TeacherEdgeDeliveryReadGuardTests` refuses.
     - It MUST check `TeacherStudentEdge.IsChannelOpen` (now persisted, #5329) as a hard precondition —
       `false` is a terminal "do not deliver," never a preference to downgrade priority or retry later.
       A consumer that reads the event but not this field is not the sanctioned consumer this entry
       describes, regardless of where its code lives.
     - It MUST NOT invent message copy, cadence, or an opt-out mechanism unilaterally — those are
       product decisions for whoever builds the actual delivery feature, tracked separately from the
       gating mechanism this entry constrains.
     - Whatever channel it delivers through must itself be genuinely platform-scoped (no `TenantId` in
       its own send path) — reusing tenant-scoped `RequestNotificationCommand` for a platform-scoped
       trigger by threading a synthetic/default tenant through it would silently violate DEC-095/DEC-097's
       anti-capture discipline, not satisfy it.
  3. **`TeacherEdgeDeliveryReadGuardTests` is the enforcement mechanism for this contract, not a
     separate one.** When the sanctioned consumer ships, it is added to that guard's own allowlist by
     name (mirroring how `OrphanedHandlerGuardTests.KnownOrphans` names each exception), and this entry
     is the design record that allowlist addition points back to.
- Constitutional alignment: Article II (channel-right stays a grant, never contact data — this entry
  adds no delivery, so nothing new travels); DEC-032 anti-capture (unaffected — no consumer ships);
  RES-009 (the privacy keystone gets STRONGER, not weaker: a persisted, checked `IsChannelOpen` is the
  thing #5329 was filed to build, even though no consumer reads it yet).
- Impacted Docs: `practitioner-client-relationship-blueprint.md` §13.4 (persisted state now shipped;
  delivery still unbuilt — corrected in the same change as this entry); `docs/domain/invariants.md`
  (new invariant: channel-right state must be persisted and checked before any cross-module delivery
  read of a `TeacherStudentEdge` — the invariant DEC-123 point 6's guardrail enforces mechanically).
- Risks if Delayed: none new — declining to build a one-off, undesigned delivery path is the safer
  default DEC-123 point 3 already established; the risk this entry actually manages is the OPPOSITE
  one, a future author reasonably assuming "the state is persisted now, so wiring a send is a small
  follow-up" and shipping product copy nobody reviewed under that assumption. Naming the contract here
  is what lets that future author self-correct before writing code.
- Next Action: none required by this entry alone. When a platform-scoped delivery feature is actually
  scoped (product-owned: copy, cadence, opt-out), its implementer reads this entry's Decision 2 as the
  gating contract, builds the consumer inside `Relationships`, and updates
  `TeacherEdgeDeliveryReadGuardTests`'s allowlist plus this entry's own Related list to point at that
  issue.

---

## DEC-125
- Title: `DocumentSigningRequest` (qualified-signature workflow for #4507) is marker-less, like
  `Subscription` and `BillingPaymentMethod`
- Status: Decided
- Priority: P2
- Owner: Tesseract (implementation session, 2026-09-08), applying the owner's own settled rulings on
  #4507 (2026-08-26, 2026-08-27, 2026-09-05) to the aggregate's scope shape
- Related: DEC-095 (`ConnectionOwner` — the precedent this register entry follows), DEC-115 (the
  marker-less register itself, `PlatformScopeRatificationGuardTests`), #4507, #4150
- Context: #4507 asks for a qualified-signature workflow covering the one-time licence contract and a
  recurring Акт приймання-передачі per confirmed subscription invoice. The counterparty a signature is
  requested from is a `SubscriptionSubject` — a studio (`TenantId`) or a solo practitioner
  (`PlatformActorId`) — the exact same discriminated-subject shape `Subscription` and
  `BillingPaymentMethod` already carry, and for the same reason: a practitioner subject has no tenant,
  so this aggregate cannot implement `ITenantOwned` without either forcing a null `TenantId` for half its
  rows or capturing a practitioner subscription's paperwork under a studio it does not belong to
  (anti-capture, Article II). It is not `IPlatformOwned` either, because a studio counterparty's rows
  would then wrongly carry no tenant scoping at the query layer. No third existing marker fits, which is
  exactly the fourth shape DEC-115 describes — a marker-less aggregate root, indistinguishable from one
  that simply forgot tenancy unless it is registered here and in AGENTS.md.
- Decision: `DocumentSigningRequest` declares no scope marker. It carries `SubscriptionId` and
  `SubscriptionSubject` (copied at request time), and tenant isolation for querying it is enforced at the
  query layer by filtering through `SubscriptionSubject`/`SubscriptionId`, exactly as `Subscription` and
  `BillingPaymentMethod` already do. A row is added to AGENTS.md's marker-less register in the same
  change that introduces the type, naming this entry, so `PlatformScopeRatificationGuardTests` passes
  rather than red the build on an aggregate the guard cannot otherwise distinguish from an omission.
- Scope note — settled vs. still open on #4507 itself: this entry ratifies only the aggregate's TENANT
  SCOPE shape. It does not resolve #4507's own remaining open items (the legal-necessity question on
  #1411, the Act-rendering design, or the Дія.Підпис/file-key provider integrations) — those stay open on
  the issue and are out of scope for this decision.
- Constitutional alignment: Article II anti-capture — a practitioner's signing paperwork is never
  captured under a studio's `TenantId`, matching the same guarantee DEC-095 already gives
  `PaymentProviderConnection` and `BillingPaymentMethod`.
- Impacted Docs: `AGENTS.md` → Development Rules → the marker-less aggregate register (row added in the
  same change as this entry).
- Risks if Delayed: none distinct from DEC-115's own — an unregistered marker-less aggregate merges only
  if the architecture guard is bypassed, which this entry and its register row exist to prevent.
- Next Action: none beyond the AGENTS.md row this entry already requires. `Platform.mmd` should be
  regenerated (`flowos diagram generate Platform`) once `DocumentSigningRequest` lands, so the derived
  class diagram does not silently omit it.

---

## DEC-126
- Title: The account-key phone changes by proving a NEW number via SMS OTP, re-authenticated by
  password — decoupled from the Telegram binding, which stays a separate, contact/liveness fact
- Status: Decided
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-08, via AskUserQuestion on #5408), recorded by QA implementing
  #5408
- Supersedes: nothing formally. Sharpens DEC-116's invariant ("the number changes only by proving
  ownership of the new number through Telegram") which #5408's own investigation found was never
  actually implemented that way — `ActorPhoneVerification.ConfirmAsync` (the Telegram-webhook
  confirmation service) writes only `PhoneNumber`/`PhoneNumberConfirmed`, never `UserName`, so no path
  ever moved the account key at all. It was additionally too narrow once DEC-117 gave FlowOS a second
  proof channel (SMS). DEC-116's core invariant — a reserve authenticator never gains the power to move
  the key — is UNCHANGED, and is exactly what this entry's re-authentication requirement (ruling 3
  below) keeps holding for the new path.
- Related: #5408 (this task), DEC-101 (Telegram revoke-on-rebind — explicitly NOT invoked by this
  path), DEC-116 (phone as key, Telegram as sole confirming channel at the time — corrected here),
  DEC-117 (SMS as a reserve/pull proof channel — the mechanism this path reuses),
  `AccountKeyImmutableOutsideCreationGuardTests` (the guard this task deliberately widens by exactly one
  declared line), flowos-ops#1866 (TurboSMS not configured on any stand — blocks live manual
  verification of this path; verified instead via a captured-SMS integration-test harness)
- Context: #5138/PR#5198 made the Security-settings phone row READ-ONLY on the premise that
  `ActorPhoneVerification.ConfirmAsync` (Telegram) was the key-change mechanism DEC-116 promised. It is
  not: that service is actor-keyed and writes only `PhoneNumber`/`PhoneNumberConfirmed`, never
  `UserName` — so today there is no way for a person to change the phone number they sign in with at
  all, which is #5408's own Definition of Done item. Meanwhile DEC-117 (ratified the same day as
  DEC-116) already gave FlowOS a second, independent proof channel — SMS OTP, built and shipped for the
  phone/OTP sign-in door (#5147/#5225) and the forgot-password-phone door (#5236) — that proves receipt
  at a number the person supplies, which is exactly the shape "prove the new number" needs. Two rulings
  were asked for and given on #5408 directly (owner, via AskUserQuestion, 2026-09-08); a third —
  re-authentication — follows from applying the same risk analysis `HandleChangeEmail` (#5015) already
  used for the email row, to a write that is on the account key itself and therefore at least as
  sensitive.
- Decision:
  1. **Proof mechanism.** The account-key phone changes by proving the NEW number via the existing
     SMS-OTP mechanism (DEC-117), not via Telegram. Telegram binding stays what it is for sign-in and
     identity/liveness; a separately-entered phone becomes the key once confirmed by SMS OTP.
  2. **Independence from DEC-101.** Changing the account-key phone this way does NOT rebind or revoke
     the person's Telegram binding. The two are now two separate facts about the account: the key
     (`UserName`, proven by SMS OTP under this entry) and the Telegram binding (proven by Telegram,
     unchanged, still governed by DEC-101's revoke-on-rebind for its OWN replacement).
  3. **Re-authentication is required, not optional, at the write.** The OTP round trip alone proves the
     caller can receive SMS at the number they typed — trivially true of an attacker's own phone under a
     hijacked session — it does not prove the SESSION belongs to the account owner. Those are orthogonal
     facts, exactly as they are for the email row (#5015: "a session an attacker merely holds is a
     complete and irreversible takeover with no knowledge of the password at all"). `CurrentPassword`
     re-authentication (with the same passwordless-account waiver `HandleChangeEmail`/
     `HandleChangePassword` already give via `HasPasswordAsync`) is required before the write completes,
     and is bound to the confirm step via a data-protected pending-cookie sealed only after the password
     check passes — so the confirm endpoint cannot be reached by an attacker who separately obtains a
     valid `{phone, code}` pair.
- Impacted Docs: `docs/ui/components/SecuritySettingsBody/spec.md` (phone row's read-only rationale,
  which cited DEC-116/117 for a mechanism that was never actually wired — corrected in the same change),
  `tests/Architecture/FlowOS.Tests.Architecture/Platform/AccountKeyImmutableOutsideCreationGuardTests.cs`
  (one new `DeclaredExceptions` row, citing this entry).
- Risks if Delayed: none distinct from #5408's own Definition of Done being unmet — there remains no way
  to change the account's login identifier at all until this ships.
- Next Action: #5408 implements `IAccountKeyPhoneChange`/`AccountKeyPhoneChangeService`,
  `/account/change-phone-number` + `/confirm`, the `SecuritySettingsBody` UI, and the guard-test row
  above. Manual end-to-end verification with a real OTP SMS is blocked by flowos-ops#1866 (TurboSMS not
  configured on any stand) — verified instead via a fake `ISmsSender` in an integration test exercising
  the full send→confirm→`UserName`-moved round trip, mirroring `PhoneRecoveryDoorTests`'s own
  `CapturingSmsSender` harness.

## DEC-127
- Title: Merging a release PR AUTHORISES a production promotion and never executes one — execution
  stays an explicit human `flowos pipeline run --type deploy-prod`
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-09, in session with Zenbook), recorded by Zenbook
- Supersedes: nothing. Closes the second half of flowos-ops#1941, which that issue's own body
  deferred pending exactly this entry rather than letting it be built as a coding task.
- Related: flowos-ops#1941 (the ratified "a production release is a pull request" mechanism),
  flowos-ops#1953 and flowos-ops#1969/PR#1970 (its first half — the release file, `flowos release
  validate`, and the daemon-driven pre-flight), flowos-ops `docs/runbooks/production-promotion.md`,
  flowos-ops `src/FlowOS.Ops.Application/GitHub/AutoMergeScope.cs`, `AGENTS.md` → *Production*
- Context: The owner ratified on 2026-08-29 that a production release should run through git and
  GitHub («может задействовать гит и гитхаб, например релизить по мерджу определенного пулл
  реквеста, там и визибилити и трекинг»). That ask splits in two, and only the first half is a
  mechanism: (1) the repository holds the prod image digest, a release is a PR that changes it, and
  merging it is the authorisation — which gives the promotion an author, a timestamp, a reviewer,
  checks and a history; (2) the merge itself *triggers* the promotion. flowos-ops#1941 shipped (1)
  and deliberately refused to slip (2) in alongside it, because
  `production-promotion.md` already draws that line in its own words: *"Automating the execution of a
  decision is not automating the decision; delegating the decision would be a DEC entry, not a side
  effect of a pipeline type."* This entry is that DEC entry, and it answers **no**.
- Decision:
  1. **Merge authorises; it does not execute.** Merging a PR that changes
     `deploy/flowos/prod/release.json` records that the promotion decision was made, by whom, and
     against which digest. Production is then promoted by a human running
     `flowos pipeline run --type deploy-prod` explicitly. This is what runs today, and it is now the
     decided state rather than the not-yet-built one.
  2. **No merge-triggered prod deploy.** Nothing analogous to `MainBranchDeployService` (which
     auto-deploys *staging* on every merge to `main`) is to be built for the prod plan.
  3. **A future reversal must settle auto-merge in the same entry.** Anyone revisiting this must
     first say what happens to auto-merge on release-file PRs. Note which mechanism actually has to
     be addressed: **GitHub's native auto-merge**, which the daemon arms unconditionally and which
     merges on branch protection alone — not `AutoMergeScope`, which governs only the daemon's own
     merge path and is never consulted on the path these PRs actually take. Excluding release files
     from `AutoMergeScope` would look like a fix and change nothing. Without this clause the entry
     would ratify something other than what it appears to.
- Why (the part that is not obvious from outside): a release PR merges **by itself, on green CI,
  with no review anywhere in the loop.** The daemon arms GitHub's *native* auto-merge on every freshly
  opened PR — the owner's standing instruction (flowos-ops#1832), unconditional by design — and
  native auto-merge answers to branch protection alone. It consults neither `AutoMergeReviewGate`
  (the review checkpoint restored in flowos-ops#746), nor the daemon's own CI run table, nor
  `@flowos hold`, nor the head-sha pin; `GitHubIssueService.ArmAutoMergeMutation`'s own header says
  so, and flowos-ops#1824 → #1830 track the gap (with #1837/#1844 landing two guards on that path).
  So the chain under a merge-triggered promotion is: **CI goes green → GitHub merges the PR →
  production is promoted**, with no human or peer in it at any point.

  Measured 2026-09-09 on the two PRs opened while this entry was being written — including the one
  carrying this entry:

  | PR | opened | native auto-merge armed | merged | first review |
  |---|---|---|---|---|
  | flowos-ops#1970 | 07:15:04Z | 07:16:22Z | **07:20:27Z** | 07:51Z — *31 min after the merge* |
  | FlowOS#5433 | 07:36:48Z | 07:36:50Z | 07:55:27Z | 07:48:58Z |

  flowos-ops#1970 merged with **zero reviews in existence**, 5m23s after opening. (An earlier version
  of this entry attributed the merge to a submitted review, because the review and the merge were
  read as adjacent in time and never compared. They were half an hour apart. Corrected in FlowOS#5435
  — and note that the step which stayed invisible was the merge having already happened, which is
  this entry's own thesis applied to its own author.)

  **No single step in that chain looks wrong on its own**, which is precisely why it needed a written
  decision rather than a code comment: each piece is individually correct, deliberate and already
  shipped, and the hazard exists only in their composition.
- Consequences: Option (1) is the status quo, so this entry ships no code — which is the reason it
  had to be written down at all. A decision *not* to automate is indistinguishable, to the next
  reader, from an automation nobody got round to; this one had already been proposed twice. The cost
  accepted is one explicit command per promotion. The thing bought is that the last step before real
  tenant data changes remains a person deciding, which `AGENTS.md` → *Production* requires
  independently of this entry ("Promotion is manual, by digest, and is the owner's call").

## DEC-128
- Title: Either party may end a StudioCollaboration, and ending it touches no class already in the
  schedule — the roster row and its bookings stay with the studio
- Status: Decided
- Priority: P2
- Owner: Zenbook (implementation ruling for #5505; point 1 is not new — see Supersedes)
- Supersedes: nothing. Point 1 was **already ratified** in
  `docs/architecture/domain/practitioner-first-blueprint.md` §4's state machine, which has read
  `Active --> Ended : EndCollaboration (either party)` since it was written; this entry records that
  the code finally implements it, and answers the two questions the blueprint left open.
- Related: #5505 (this task), #4390 (`CollaborationEndedInstructorUnlinkHandler`, the consumer that
  makes ending have an effect), DEC-031/DEC-032 (`StudioInstructor.LinkedActorId` is opt-in consent),
  `docs/ui/pages/practitioner/instructors/spec.md` (the studio-side surface)
- Context: `StudioCollaboration.End` existed, was reachable from `POST /{id}/end`, and had exactly one
  caller — the practitioner's own `/practitioner/collaborations` page. A studio could invite a
  practitioner and had **no way to end** the collaboration it started. Two questions had to be settled
  before adding the studio's caller, and neither had a written answer anywhere.
- Decision:
  1. **Either party may end an Active or Paused collaboration, independently, with no acknowledgement
     step from the other.** The blueprint already said so; what was missing was a caller and an
     authorization rule. An acknowledgement step would make each party captive to the other's
     inaction, which is the lock-in the platform exists to refuse.
  2. **The aggregate decides who is a party, not the surface.** `End` now takes the caller's own
     identities (`CollaborationParty`) and compares them against its own `TenantId` /
     `PractitionerActorId`; a caller who is neither is refused with
     `studio_collaboration.not_a_party` (403). Before this the collaboration id was the whole
     credential: any signed-in identity that could name one could end it. The studio identity is
     granted only alongside the `Host` role — Host staff act as agents of the Host, not as the Host.
  3. **Ending changes nothing about classes already in the schedule.** `CollaborationEnded` unlinks
     the studio's `StudioInstructor` row (#4390); the row itself survives, every `ScheduleSlot` that
     names it keeps naming it, and no booking is cancelled or moved. Those classes go on running under
     the studio's own roster entry for that teacher. What ends is the **person's** connection to them:
     the classes leave their `/practitioner/schedule`, their calendar sync and their booking
     notifications, and the studio's public page stops linking to their profile. This is the existing
     behaviour, ratified rather than changed — an ending that silently cancelled a student's booked
     class would be a far larger act than the one the studio thinks it is taking.
  4. **The two sides get separate reason lists.** The reason code stays an opaque string on the
     aggregate. The studio picks from a fixed, localized list
     (`StudioCollaborationEndReasons`); the practitioner side still asks for a free-typed code, which
     its own canon spec already records as a discrepancy. Not unified here on purpose: the two sides
     leave for different reasons, and copying a known-bad field onto a new surface is not consistency.
- Consequences: `CollaborationEnded` gains an `EndedBy` (`CollaborationPartyRole`) so the two endings
  are distinguishable — a teacher leaving mid-season and a studio letting one go are different events
  with the same name, and nothing else recorded which had happened. The remaining transitions
  (`Accept`/`Decline`/`Withdraw`/`Pause`/`Resume`) still carry the pre-#5505 hole and are deliberately
  out of scope here — each needs its own answer to "which party may do this", and they are not the same
  answer (may a studio *resume* a collaboration the practitioner paused?). So does `grant-poruka`, the
  sixth route on that endpoint group and the one that matters most: it appends to an **append-only**
  trust ledger (DEC-020/#4370), so an entry written by a stranger who guessed a collaboration id cannot
  be removed, only compensated. All six are tracked as **#5544**, which also has to settle a
  disagreement this task surfaced without touching: `CollaborationsPage` offers `Withdraw` to the
  practitioner, while the blueprint attributes it to the studio.

## DEC-129
- Title: A collaboration invitation travels in BOTH directions, so who may answer it is decided by who
  sent it — and Порука is the studio's alone
- Status: Decided
- Priority: P2
- Owner: Zenbook (implementation ruling for #5544)
- Supersedes: nothing, but it CORRECTS the reading of
  `docs/architecture/domain/practitioner-first-blueprint.md` §4's state-machine annotations
  «(practitioner accepts)» / «(practitioner declines)» / «(studio cancels before acceptance)». Those
  were written when a studio was the only side that could invite. They are true of that direction and
  were being read as true of the transition.
- Related: #5544 (this task), DEC-128/#5505 (the same rule for `End`, and the mechanism reused here),
  #4785 (`FindSpacePage` — the second direction), DEC-020/#4370 (Порука reflects on the endorsing
  studio's own Довіра), DEC-027 (multipliers forced neutral pre-community),
  `docs/ui/pages/practitioner/collaborations/spec.md`, `docs/ui/pages/practitioner/instructors/spec.md`
- Context: five transitions — `Accept`, `Decline`, `Withdraw`, `Pause`, `Resume` — plus `grant-poruka`
  took **only the collaboration id** behind a bare `RequireAuthorization()`, so any signed-in identity
  that could name a collaboration could take them, including one belonging to two people it had never
  met. #5505 had closed exactly this on `End` and left the rest deliberately, because each needed its
  own answer to «which party may do this» and they are not the same answer.

  Writing those answers surfaced the real reason they had none: **the aggregate does not record which
  side asked.** `StudioCollaboration.Invite` has one handler and, since #4785, two callers pointing in
  opposite directions — a host inviting a practitioner onto their roster
  (`PractitionerDetail.InviteAsync`), and a practitioner asking a studio for space
  (`FindSpacePage.RequestCollaborationAsync`). Both produce a byte-identical `Invited` row. So «the
  practitioner accepts» is not a property of `Accept`; it is a property of a studio-sent invitation,
  and half the invitations are not that.

  This is also what the `CollaborationsPage`-vs-blueprint disagreement #5505 flagged actually was.
  The page was not wrong to offer `Withdraw` to the practitioner and the blueprint was not wrong to
  attribute `Withdraw` to the studio: each describes a different direction, and neither said so.
- Decision:
  1. **`Invite` records `InitiatedBy`, resolved from the inviter's own identities.** The caller hands
     over the identities they hold and the aggregate decides which side that makes them, exactly as
     `End` does — a caller cannot declare "I am the studio". A caller who is neither is refused
     outright: before this, `Invite` asked nobody who they were, so a signed-in identity could open a
     collaboration between two other parties.
  2. **An invitation is ANSWERED by its addressee and WITHDRAWN by its initiator.** `Accept` and
     `Decline` require the side that did *not* send it (`studio_collaboration.not_the_addressee`);
     `Withdraw` requires the side that did (`studio_collaboration.not_the_initiator`). Declining and
     withdrawing are not one act under two names — one refuses an offer, the other takes it back — and
     that pair is why the initiator has to be recorded rather than inferred from who is a practitioner.
  3. **`Pause` is either party's; `Resume` belongs to the side that paused** — owner ruling, 2026-09-10
     («Возобновляет только тот кто инициировал паузу»). Pausing is a unilateral protective act and needs
     no agreement, for the same reason DEC-128 point 1 gave for ending: a party who cannot stop without
     the other's consent is captive. Resuming is the opposite case — **a pause the other side can lift
     the moment it lands is not a pause**, and the party who needed the break would be captive to the
     party who did not. So the aggregate records `PausedBy` and refuses anyone else
     (`studio_collaboration.not_the_pausing_party`).

     **The asymmetry costs the other side nothing they are owed.** `End` stays unilateral for either
     party at any time, from `Paused` as much as from `Active` — so a party who dislikes a pause they
     cannot lift can always leave. What they cannot do is overrule someone else's need for a break,
     which is not a freedom this platform grants. `PausedBy` is cleared when the collaboration leaves
     `Paused`, so it never outlives the pause it describes and the next pause is decided fresh.
  4. **`grant-poruka` is the studio's act and nobody else's** (`studio_collaboration.not_the_studio`),
     and its guard is **not interchangeable** with the others'. Every other transition here moves a
     status that can be moved back. This one appends a `PorukaGranted` act entry to a `TrustLedger`
     whose table carries an append-only trigger, so an entry written by the wrong hand cannot be
     deleted — only compensated by later acts. Порука is an endorsement the studio *stakes its own
     Довіра on* (DEC-020), which is the whole reason it must be the studio: an endorsement anyone can
     write on your behalf endorses nothing.
  5. **A row invited before `InitiatedBy` existed keeps the pre-#5544 rule for point 2's three
     transitions — and a row paused before `PausedBy` existed keeps it for `Resume`** — either party, having first proved it is a party. Nothing can reconstruct the
     direction after the fact (both directions were already live and left identical rows), and the two
     alternatives are worse: backfilling a guess would hand the wrong side of some real collaboration
     the right to withdraw an invitation it never sent — this issue's own hole, reopened by a migration
     and harder to see — while refusing both sides would strand live invitations two real people are in
     the middle of answering. `Invited` is short-lived, so the fallback drains on its own.
- Consequences: the Порука affordance **moves from the practitioner's page to the studio's instructor
  roster**, beside the End key DEC-128 put there. It had sat on `/practitioner/collaborations` since it
  shipped, where the person pressing it was the person being endorsed — the ledger entry is keyed to the
  **studio's** actor, so a practitioner clicking it staked the studio's Довіра on themselves. Point 4
  makes that click a 403, so leaving the button where it was would have been a key that only ever fails.
  `CollaborationsPage` also stops rendering all three invitation actions on every row: the practitioner
  is offered Accept/Decline on a studio's invitation and Withdraw on their own request, per point 2. A
  **The studio gains a surface it did not have: pending requests for space.** Point 2 has a consequence
  that only appears when you look for it — an invitation the PRACTITIONER sent is now answerable by the
  studio alone, and no studio surface could see one. `GetLiveCollaborationsByTenantAsync` returns
  Active|Paused only, `GetCollaborationsByTenantHandler` had no client and no UI, and the list endpoint
  is keyed to the caller's own actor id, so the studio could not even learn the collaboration's id.
  Enforcing the rule without that surface would have stranded every #4785 request until its sender
  withdrew it. Note what the flow did BEFORE: the practitioner accepted their own request, which is not
  a working handshake but a self-grant — the hole this ruling closes, and the reason the missing surface
  went unnoticed. The requests now render on the studio's own instructor roster, above it, with
  Accept/Decline. What is still missing is the **push**: `collaboration.invited` is addressed
  `actor:<practitioner>` and is no longer sent when the practitioner is the sender (it would notify the
  requester about their own act), and no studio-addressed `RecipientRef` scheme exists — the
  Notifications module knows `actor:` and `client:` only. Inventing one is that module's call and
  belongs with #1967's dispatcher; nobody is stranded meanwhile, because the studio sees the request on
  its own page.

  A `Paused` row the **studio** paused offers that page no Resume at all — it says whose move it is
  instead, because a key that is simply missing reads as a broken row. `End` stays on that row, which
  is the point of the ruling in point 3.

## DEC-130
- Title: A passkey is preferred by ORDERING and by BROWSER OFFER, never by the door taking the
  ceremony over the person's head
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-14, recorded on #5620)
- Supersedes: nothing. Ratifies, after the fact, the ordering and conditional-mediation shape #5325
  already shipped on 2026-09-07 as an engineering judgment call rather than an owner-decided one —
  this entry is what makes that shape the canon rather than a choice nobody had signed off on.
- Related: #5620 (this task), #5590 (parent epic), #5325 (passkey/Face ID on the door — the
  implementation this ruling ratifies), `docs/ui/pages/account/sign-in/spec.md` §"Passkey / Face ID"
- Context: the owner asked that a passkey be "the preferred way to sign in, not one option among
  several." Three shapes were on the table, differing in cost and in lockout risk:
  - **A — Ordering only.** The passkey is the first key on the door for an account that has one.
  - **B — Default action.** The door invokes the passkey ceremony automatically whenever a known
    account has one, with the other keys one tap away.
  - **C — Browser-level.** Conditional UI / autofill offers the passkey before any button is pressed.
- Decision: **A + C, B rejected.**
  1. **A — the sheet's passkey row is first**, ahead of email/password and the social providers,
     wherever it renders at all (`SignInPage.razor`'s `.auth-sheet`, `data-passkey-optional`).
  2. **C — the number field doubles as a conditional-mediation passkey picker** from first paint
     (`autocomplete="tel webauthn"` + `PublicKeyCredential.isConditionalMediationAvailable`,
     `passkey.js`'s `startConditional`), so the browser offers the passkey inside the field a person
     was already going to fill, before they press anything.
  3. **B is rejected.** A door that launches the ceremony itself cannot tell whether the device in
     front of it holds the passkey — on a device that doesn't, the person meets a modal they cannot
     complete and must guess how to cancel it. Ordering (A) and browser offer (C) both degrade to
     "nothing visible happens" on such a device; an auto-launched ceremony degrades to a stuck modal.
  4. **The escape hatch is non-negotiable under every shape.** The typed phone number remains the
     account key (DEC-116) and stays reachable and functional whether or not a passkey exists on the
     device — a person on a passkey-less device must sign in with no support contact.
- Consequences: none — the code `#5325` shipped already implements A and C exactly as ratified here
  (`SignInPage.razor`'s sheet order, `passkey.js`'s `startConditional`), and no B-shaped code exists
  to remove. What changes is that `docs/ui/pages/account/sign-in/spec.md` now cites this entry rather
  than describing the ordering as this page's own design choice, and the DoD's "owner ruling
  recorded" gate on #5620 is satisfied by this entry rather than left open against already-shipped
  behaviour.

## DEC-131
- Title: The guest-instructor eyebrow marker is viewer-relative, not merely source-relative — it
  never applies when the row's tenant is the viewer's own operating studio
- Status: Decided (engineering judgment call scoped to a P3/S3 bug fix — narrows DEC-110's own
  scope statement along DEC-105/DEC-110's own stated rationale, not a separate owner ruling; flagged
  for owner override if the narrower reading below is wrong)
- Priority: P3
- Owner: — (implemented per #5740; no separate owner ruling sought given severity S3/priority P3)
- Supersedes: nothing. Narrows DEC-110's scope statement without reopening DEC-105's derived-fact
  definition of "guest."
- Related: #5740 (the Bug that raised the question), DEC-105 (guest is per (actor,tenant); the
  studio's OWN AUDIENCE is the intended reader), DEC-110 (the marker itself, scoped to
  `DiscoveryFeedSource`/`FollowedStudiosFeedSource`), #5605 (`WorkspaceUpcomingSource`, built after
  DEC-110 and never itself subject to a canon decision about this marker), analysis by
  `flowos-ux-designer`, `docs/ui/components/FlowFeedItem/spec.md`, `docs/ui/component-canon.md` §6,
  `docs/ui/pages/workspace/spec.md` → *Upcoming widget*
- Context: DEC-110 scoped the marker to two named sources on an assumption never stated because
  never tested — that a viewer of either source is necessarily *outside* the row's own tenant (a
  cross-studio discovery browser, or a studio follower). `WorkspaceUpcomingSource` (#5605) reuses
  `DiscoveryFeedSource.GetAsync` for an unrelated purpose — a personal, discipline-filtered,
  cross-tenant recommendation widget — and can surface a slot at the viewer's own operating tenant
  when that tenant's offering happens to match the viewer's own discipline preferences. When it does,
  the precondition DEC-105/110's own framing depends on ("the studio's own audience... looking at a
  hosted guest") fails silently while the marker still renders: a demo-stand host, viewing their own
  studio's class in their Workspace, saw «· гість» on an instructor genuinely resident (or in this
  bug's report, on the studio's own operator's own class). `IsGuestInstructor`'s underlying
  computation was verified unaffected and correct per DEC-105/110 as written — this is a display-time
  scope gap, not a computation defect.
- Decision:
  - **A second, independent gate governs display of the marker, layered on top of DEC-105's existing
    fact:** render `" · гість"` only when `IsGuestInstructor` is true AND the row's tenant is not the
    viewing user's own operating tenant.
  - **"The viewer's own operating tenant"** is the authenticated user's `TenantId` claim
    (`FlowClaimTypes.TenantIdSnakeCase`) — null for a login with no studio of its own. This is
    unrelated to the instructor's own `StudioCollaboration` relationships (DEC-105's derived fact,
    platform-scoped per DEC-011); it is a separate, viewer-side test.
  - **DEC-105's derived fact and DEC-110's marker text/styling are unchanged.** This entry adds a
    display-time suppression condition; it does not redefine "guest," does not touch
    `IEventFeedItem.IsGuestInstructor`'s computation, and does not touch either named source's
    existing behaviour for a viewer with no tenant of their own (the ordinary Student case — no
    regression there, since the `TenantId` claim is null and the new gate is vacuously satisfied).
  - **Implemented as an optional `viewerTenantId` parameter on `DiscoveryFeedSource.GetAsync`**
    (default `null`, so every existing caller was byte-identical at merge time), threaded from
    `WorkspacePage.razor`'s already-resolved `TenantId? tenantId` through `WorkspaceUpcomingSource`.
    Scope of that first change (#5769) was the Workspace widget only.
  - **#5839 closed the open question below for `FollowedStudiosFeedSource`/`FollowedActorsIntentFeedSource`:**
    both were code-confirmed (not merely suspected) to reach a host's own studio class with no
    `viewerTenantId` — reachable via `DefaultActiveFeedStore`'s «Обране» cell (`FeedRole.Favorites`,
    ungated by tenant) and the Student-facet «Актуальне» tracked legs. `viewerTenantId` is now threaded
    from `GetGroupsAsync`'s `TenantId? tenantId` parameter through `FavoritesAsync`/`FollowedStudiosAsync`
    and `ActualAsync`/`FollowedActorsIntentAsync` into both sources, same suppression as #5769.
  - **The Discover-cell half of the open question turned out to be moot, not merely unverified:** the
    `DiscoveryFeedSource` field injected into `DefaultActiveFeedStore` is never called from the Discover
    cell — `FeedRole.Discover` routes through `PractitionerDiscoveryFeedSource` instead, whose
    `PractitionerFeedItemDto` never overrides `IEventFeedItem.IsGuestInstructor` (defaults `false`), so
    the Discover cell cannot render the guest marker at all today. No code change follows from this;
    recorded here so a future reader doesn't re-open a question that was already answered by reading the
    call graph.
- Impacted Docs: `docs/ui/components/FlowFeedItem/spec.md` (*Guest instructor marker* section, added
  the viewer-relative gate), `docs/ui/component-canon.md` §6 (person-focus row law, one added clause),
  `docs/ui/pages/workspace/spec.md` → *Upcoming widget* (new *Guest marker* bullet, since this is
  where the gap was found and fixed).
- Risks if Delayed: low — cosmetic/legibility confusion only, no data exposure or invariant
  violation; #5740 is P3/S3.
- Next Action: owner may confirm or override this scope narrowing. The follow-up audit is closed:
  `FollowedStudiosFeedSource`/`FollowedActorsIntentFeedSource` are fixed (#5839); the Discover cell was
  found to be unreachable for this marker and needs no change.

## DEC-132
- Title: A Telegram account already ACTIVE for one platform actor refuses activation for a different
  actor — it is not silently superseded
- Status: Decided (engineering judgment call scoped to a S2/P2 bug fix — applies the already-decided
  #5520 "refuse and say why" precedent to a second identifier type; not a novel ruling, so no separate
  owner ruling sought)
- Priority: P2
- Owner: — (implemented per #5876; flowos-domain-designer subagent consulted for the invariant
  question, no separate owner ruling sought given the direct #5520 precedent)
- Supersedes: nothing. Narrows DEC-101's revoke-on-rebind behaviour to same-actor reconnection only;
  does not touch #2685's "revoke-the-old" rule, which governs a different shape (see Context).
- Related: #5876 (this bug), flowos-ops#1984 (the prod incident that surfaced it — one `telegram_user_id`
  held two ACTIVE `PlatformTelegramBinding` rows, for two different actors), DEC-101 (`PlatformTelegramBinding`
  is `IPlatformOwned`; its existing revoke-older-active-bindings behaviour is the mechanism this entry
  narrows), #5520 (the phone-number analogue: `ActorPhoneVerification`, `AccountPhoneConflict`,
  `TelegramSignInRegistration` all refuse rather than pick a winner when one identifier is claimed by two
  accounts), #2685 (`OneActiveBindingPerPerson` — same-actor, different shape, see Context)
- Context: `PlatformTelegramVerificationHandler.ActivateAsync` superseded only the SAME actor's older
  bindings (`ListActiveByActorAsync(binding.ActorId)`), so a different actor's already-ACTIVE binding for
  the same `telegram_user_id` was left untouched. On prod this let one real person's two FlowOS accounts
  (one email-keyed, one phone-keyed) both hold an ACTIVE platform binding for the same Telegram account;
  `FindActiveByTelegramUserIdAsync` could not tell them apart, and the #5520 sign-in guard then refused
  phone verification for one of the two. Two existing precedents pull in different directions: #2685
  (`OneActiveBindingPerPerson`) revokes an actor's OWN older Telegram account when they reconnect via a
  new one — explicitly "REVOKE-THE-OLD, never REFUSE-THE-NEW," because refusing there once stranded
  someone who lost access to their old account with no self-service way out (#2570). But #2685's shape is
  one actor, two Telegram accounts over time — no third party is affected. This bug's shape is the
  opposite: one Telegram account, two different actors. Silently revoking the other actor's binding here
  would let whoever holds a given Telegram account today unilaterally sever a *different* actor's
  already-verified channel with no notice to them — exactly the "one accountholder unilaterally affecting
  another's identity" hazard #5520 already refuses for a phone number claimed by two accounts.
- Decision:
  - **Refuse, don't revoke.** Before activating a pending `PlatformTelegramBinding`,
    `PlatformTelegramVerificationHandler.ActivateAsync` now checks
    `FindActiveByTelegramUserIdAsync(telegramUserId)`: if it returns a binding whose `ActorId` differs
    from the pending binding's actor, activation is refused — the aggregate is never mutated, nothing is
    saved, and the deep-link code stays unconsumed so the person can retry once a human has resolved
    which account should keep this Telegram account (a support merge, matching #5520's stance).
  - **The invariant lives at the application seam, not the aggregate.** `PlatformTelegramBinding.Activate`
    cannot see other actors' bindings — enforcing "one ACTIVE binding per `telegram_user_id` across
    actors" needs a repository query spanning aggregates, the same shape `ActorPhoneVerification` already
    uses for the phone case. `Activate()`'s own single-aggregate refusals (revoked/already-active/expired)
    are unchanged.
  - **Same-actor reconnection is unaffected.** When the existing active binding belongs to the SAME actor
    (e.g. a stale row), the guard does not fire and DEC-101's existing revoke-older-bindings sweep runs as
    before — #2685's rule is narrowed to same-actor only, not replaced.
  - **New reply, not a reused one.** `PlatformTelegramReplies.SplitAcrossAccounts` names a phone number in
    its wording, which this update never carried — a new `TelegramAccountAlreadyBound` constant keeps
    #5520's "a human decides, write to us" tail while naming the Telegram account instead.
  - **No DB-level unique index in this change.** flowos-ops#1984 is the open incident tracking the
    existing bad prod row (two ACTIVE bindings for one `telegram_user_id`); a unique filtered index on
    `telegram_user_id WHERE active` would fail to apply until that data is remediated — the same ordering
    #2685's own index required ("the index cannot be created over data that already violates it"). Adding
    it is a follow-up once flowos-ops#1984's data is cleaned, not part of this change.
- Impacted Docs: none beyond this entry — no architecture doc exists for `PlatformTelegramBinding` beyond
  DEC-101 itself (`docs/architecture/telegram-identity-binding.md` documents the tenant-scoped
  `TelegramIdentityBinding`, a different aggregate).
- Risks if Delayed: the prod incident (flowos-ops#1984) recurs for any other Telegram account shared
  across two accounts — S2, live, but bounded to the phone-verification/sign-in surface #5520 already
  guards, not a data-integrity or tenant-isolation break.
- Next Action: none — implemented in #5876. flowos-ops#1984's data cleanup and the follow-up unique index
  remain open separately.

## DEC-133
- Title: A CRM client may have no email when it has a phone — a phone-keyed account books, and is then
  asked once to add an email
- Status: Decided
- Supplemented: **Supplemented by DEC-282 (D28-C3, K9):** an unconfirmed phone is never a dedup key; a new record is created and the host merges.
- Priority: P1
- Owner: Danylo (owner ruling, 2026-09-18, in session on #5894: «лучше записывать на телефон и присылать
  уведомление о необходимости заполнить емейл с ссылкой на страницу редактирования»)
- Supersedes: nothing. Narrows INV-CRM-002 as it was implemented (email mandatory on every `Client`); the
  invariant's own wording — identity keys unique per tenant — is unchanged.
- Related: #5894 (the prod failure), DEC-116/DEC-121 (phone is the account key, email optional), #5135
  (absent email is NULL, never ""), #5017 (a linked client is named from the actor's profile), DEC-032
  (booking = consent to the tenant link)
- Context: DEC-116 made the phone the account key and email optional, and #5317 let a person with a
  verified phone past the booking email gate. The CRM was never told: `Client.CreateLinked` required a
  parseable email, and every booking path built it as `ClaimTypes.Email ?? ClaimTypes.Name` — for a
  phone-keyed account the Name claim IS the phone number. Every booking by such a person failed with
  `crm.client_email_invalid` (on `EventDetail` as an unhandled circuit exception). Measured on prod
  2026-09-18: 7 sessions in two hours, one slot retried six times.
- Decision:
  - **`Client.Email` is nullable; email OR phone is required.** `CreateLinked` and `UpdateProfile` accept a
    blank email when a phone is present (`crm.client_email_required` when neither is); a present email must
    still parse (`crm.client_email_invalid`). `Client.Create` (a studio typing a client in) is unchanged.
    Stored as NULL, never "" — `uq_clients_tenant_email` treats NULLs as distinct, "" would collide.
  - **The booking paths read the account, not the claims** (`ILinkedClientCommandLookup`): the account's
    email or null; the confirmed phone (#5017), falling back to the account's phone key only when there is
    no email — then it is the one way the studio can reach the person.
  - **No match by phone.** With no email, `ResolveOrCreateLinkedClient` skips straight to creating a
    client. Linking to a studio's existing record on an unverified phone could hand a person someone
    else's history; the accepted cost is a possible second record for a walk-in the studio typed in.
  - **One in-app reminder per person** (`nudge.student.add_email`, on `BookingCreated`), linking to
    `/me/settings?active=security`, where the email is edited. Filed under `TenantId.Platform` with a
    constant correlation, so the in-app unique index makes it once per person, not once per booking.
- Impacted Docs: `docs/ui/components/CrmClientDetail/spec.md` (no email → no row).
- Next Action: none for the decision. Open follow-ups: removing the now-unused `email` parameters threaded
  through the booking clients; whether the reminder should also go to Telegram.

## DEC-134
- Title: The platform operator role model — two roles, permissions underneath, Owner-only grant and revoke
- Status: Decided — §1–§3 superseded by DEC-138 (2026-09-21); §4 and §5 stand, refined by DEC-138 item 4
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-21, recorded on #5962: «Record this as the DEC; do not reopen it»)
- Supersedes: the four-role table in `docs/architecture/authorization-model.md` → *Dimension 2*
  (`PlatformOwner`, `PlatformAdmin`, `BillingAdmin`, `SupportAdmin`). Does not touch Dimension 1 (facets).
- Related: #5962 (this decision), #5961 (platform backoffice foundation), DEC-116 (a phone is an account
  key, email optional), DEC-011 (a platform actor has no tenant)
- Context: `FlowOSRoles` declares four platform roles, but only `PlatformAdmin`/`PlatformOwner` are ever
  checked (policy `platform.admin`). Nothing grants `PlatformOwner`; `SupportAdmin`/`BillingAdmin` are unused
  constants; `PlatformAdminSeeder` grants by email from config and never revokes, so a phone-keyed account
  (DEC-116) cannot be made an admin at all. The authorization model promises «PlatformAdmin: tenant support
  tools with mandatory audit trail» without saying what that covers.
- Decision:
  1. **Two roles.** `PlatformOwner` may do everything, including managing roles. `PlatformAdmin` may do
     everything except managing roles.
  2. **Permissions underneath.** Each role is a set of permissions named `platform.<area>.<verb>`, so a
     narrower role can later be assembled from them without rework. Areas: `users`, `studios`, `billing`,
     `privacy`, `legal`, `operations`, `roles`. Verbs: `read`, `change`; `roles` uses `read`, `manage`.

     | Role | Permissions |
     |---|---|
     | `PlatformOwner` | every `platform.<area>.read` and `platform.<area>.change`, plus `platform.roles.read` and `platform.roles.manage` |
     | `PlatformAdmin` | every `platform.<area>.read` and `platform.<area>.change` for `users`, `studios`, `billing`, `privacy`, `legal`, `operations`; `platform.roles.read` |

     The only permission `PlatformAdmin` lacks is `platform.roles.manage`.
  3. **The unused constants go.** `SupportAdmin` and `BillingAdmin` are granted and checked nowhere, so they
     are removed (from `FlowOSRoles` and `PlatformRoles`) until a second human operator actually needs a
     narrower role. Adding one back is a new DEC, built from the permissions in 2.
  4. **Granting and revoking.** Only a `PlatformOwner` grants or revokes a platform role, from `/platform`.
     A reason is required and the action is audited. The config seeder is kept only to bootstrap the first
     `PlatformOwner`: it identifies that person by phone key or email, and does nothing once an Owner
     exists. The last `PlatformOwner` cannot be revoked.
  5. **No separate two-person rule.** Granting `PlatformOwner` or `PlatformAdmin` is Owner-only with a
     mandatory reason and audit entry (4); a second approver is not required. This is read from the owner's
     ruling, which fixes who may grant and does not mention a second approver — reopen only if the owner says
     otherwise.
- Constitutional alignment: platform roles are infrastructure rights and carry no trust implications
  (Dimension 2); every cross-tenant action stays audited.
- Coupling: `FlowOSRoles`, policy `platform.admin` (`AuthorizationPolicies`), `PlatformAdminSeeder`
  (`Program.cs`), `AdminAuditLog`. Implementation is not part of this decision.
- Impacted Docs: `docs/architecture/authorization-model.md` (Dimension 2 table, policy example);
  `docs/domain/decision-log.md` (this entry).
- Next Action: implement under #5961 — role grant/revoke on `/platform` (canon spec first), seeder narrowed to
  bootstrap, dead constants removed.

## DEC-135
- Title: Operator audit trail — one central append-only trail, audited reads, and a single cross-tenant read path
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-21, recorded on #5963: «Write this into the ADR as decided»)
- Related: #5963 (this decision), #5961 (platform backoffice foundation), #5971 (implementation), DEC-134
  (operator role model), DEC-011 (a platform actor has no tenant), ADR-0022
- Context: the backoffice reads across tenants and audits none of it; the only audit table
  (`AdminAuditLog`) is tenant-keyed, fed by four Tenant events and never read. FlowOS also has no EF global
  tenant query filters (`HasQueryFilter`/`IgnoreQueryFilters`: 0 files, measured 2026-09-21), so a
  cross-tenant read is a query that omits its `TenantId` predicate.
- Decision:
  1. **Central trail.** One append-only, platform-scoped operator audit trail (`IPlatformOwned`: actor,
     action key, subject kind+id, nullable `SubjectStudioId` (a `Guid` reference, not a `TenantId` — the scope guard
     forbids that type), reason, masked search term, correlation id, UTC time). Reads fail closed if the audit
     insert fails.
     It is in addition to per-aggregate fields (`ResolvedBy` etc.), not instead of them.
  2. **Audited reads.** Every search for a person or a studio (term stored masked, e.g. `+38067***12`) and
     every opening of a detail view showing personal data (with the subject id). Queue lists carrying no
     personal data are not audited.
  3. **Read path.** Each module's `Application/PlatformAdmin/` folder holds the only queries allowed to span
     tenants; each requires an operator context and writes its own read-audit entry. An architecture test
     confines the bypass to those folders. Web composes detail views from several modules; no Backoffice
     module reads other modules' schemas; no event-sourced read model.
  4. **`AdminAuditLog`** is migrated into the central trail, then dropped.
  5. **Retention: 24 months**, per `data-retention.md`.
- Constitutional alignment: every cross-tenant action stays audited (DEC-134).
- Coupling: `AdminAuditLog`, `TenantRepository`, `PlatformDbContext`, `tests/Architecture/`.
- Impacted Docs: `docs/adr/0022-...md`, `docs/adr/README.md`, `docs/architecture/authorization-model.md`,
  `docs/architecture/data-retention.md`, `docs/architecture/data-access.md`; `tenant-context.md`,
  `tenant-strategy.md` and `saas-readiness.md` are the requirements this satisfies.
- Next Action: implemented in #5971 (2026-09-21). Where the implementation could not follow the text to the letter
  — the legacy actor is a sentinel rather than a null; cross-module changes reach the trail through the outbox;
  `SourceEventId`; the guard's marker and folder — see ADR-0022 → *Implementation notes*.

## DEC-136
- Title: Repairing an identity split — the phone-keyed account survives, and the operator sees both
  accounts' emptiness before acting
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-21, recorded on #5974: «Record this as the DEC»)
- Supersedes: nothing. Closes the gate DEC-135 and `docs/ui/pages/platform/users/spec.md` left open
  («merge vs retire is a product decision that needs a DEC first»).
- Related: #5974 (this decision), #5964 (parent Feature), #5878 (the epic), #5879 (the duplicate report and
  the emptiness indicator this decision relies on), #5975 (the repair actions this decision gates), #5991
  (the unique indexes), flowos-ops#1984 (the prod incident, two hand-written SQL repairs), DEC-116/DEC-117/
  DEC-122 (the phone is the account key; SMS and Telegram are the proof channels of the phone door),
  DEC-132 (a Telegram account already active for one actor refuses activation for another), DEC-137 (what a
  repair moves — a merge)
- Context: one person held an email-keyed and a phone-keyed account, and on one `telegram_user_id` two active
  platform bindings. Sign-in by phone resolved to the empty account. Both splits were repaired by hand-written
  prod SQL. #5879 makes such splits visible; nothing said what a repair means.
- Decision:
  1. **The phone-keyed account survives** (DEC-116: the phone is the account key). The other account is the
     one that is repaired away.
  2. **What a repair moves, and whether an account that holds data may be repaired, is decided in DEC-137**
     — the owner ruled the same day that a repair is a merge. This entry first proposed retire-only; that was
     withdrawn before it landed and is not part of the log.
  3. *(withdrawn — see 2; the number is kept so DEC-137's references to §4, §6 and §7 stay valid)*
  4. **What an operator sees before acting:** the emptiness indicator of both accounts of the pair, including
     its «Невідомо» state, which blocks the action and says why. The action is never offered on a guess.
  5. **DEC-116/117/122 (sign-in doors).** Moving the email and external logins onto the phone-keyed account
     changes which account the reserve doors reach; it does not change the phone key, and a reserve login
     still cannot change the number (DEC-116). The phone door's SMS and Telegram proof (DEC-117/122) keeps
     resolving to the survivor.
  6. **DEC-132 (Telegram refusal).** The refusal stays: activation of a Telegram account already active for
     another actor is still refused. The repair is the human decision DEC-132 named — it revokes the retired
     account's binding first, then the survivor takes it, so the guard is satisfied rather than bypassed.
  7. **Unique indexes** on a confirmed phone and on an active platform Telegram binding land **after**
     production is cleaned up, in this order: the duplicate report (#5879) lists every pair; each pair is
     repaired through #5975; a migration adds the indexes. The migration first checks that no duplicates are
     left and fails with a clear error if any are. Tracked as its own task under #5964 (#5991), not as part of
     the repair action.
- Impacted Docs: `docs/ui/pages/platform/users/spec.md` (*Still open* now points here);
  `docs/domain/decision-log.md` (this entry).
- Next Action: #5975 — repair actions on `/platform/users` per this entry and DEC-137, canon spec first.

## DEC-137
- Title: A duplicate-identity repair is a MERGE into the phone-keyed account — it never picks a survivor by
  operator choice, moves the person's records, and cannot be undone
- Status: Decided — the three rulings marked **[owner]** were given on #6005 (2026-09-21); items 4–7
  (marked *proposal*) were drafted for review and confirmed by the owner with «Ок» the same day
- Priority: P2
- Owner: Danylo (rulings marked [owner]); the rest drafted for review
- Supersedes: nothing that landed. DEC-136 first proposed retire-only (§2–§3); the owner ruled a merge the
  same day and §2–§3 were withdrawn from DEC-136 before it merged, so this entry is where the has-data rule
  lives. DEC-136 §1 (phone-keyed survives), §4 (the operator sees both emptiness indicators), §6 (DEC-132
  guard) and §7 (unique indexes) stand and are completed here. DEC-136 merges first.
- Related: #6005 (this decision), #5964 (parent Feature, slice C), #5975 (the repair actions this unblocks),
  #5974 / DEC-136, #5879 (duplicate report, emptiness indicator), #5971 (operator audit trail),
  DEC-116/117/122 (phone is the account key), DEC-132 (one phone key, one active Telegram binding per
  Telegram user), flowos-ops#1984 (the incident: the phone-keyed account was the EMPTY one, so DEC-136 could
  retire nothing)
- Context: DEC-136 ratified retire-only and deferred the has-data case to "a separate DEC if a real case
  turns up". It turned up: flowos-ops#1984 is exactly that shape (email-keyed account holds the data,
  phone-keyed account is empty). The owner ruled on 2026-09-21 that a repair is a merge.
- Decision:
  1. **[owner] The phone-keyed account survives; the operator does not choose.** DEC-116 makes the phone
     the account key, so a merge whose survivor was email-keyed would break the very invariant it exists to
     restore. If neither account is phone-keyed there is nothing to merge into and the action is refused.
  2. **[owner] A merge cannot be undone.** No merge journal and no reverse path. The audit entry records the
     ids of every moved row so a human can repair by hand; a `pg_dump` taken first is mandatory on
     production (AGENTS.md → *Production*). The action's confirmation states this in words.
  3. **[owner] Retire-only (the withdrawn DEC-136 §2–§3) is not the rule.** An empty account is the simple
     case of a merge (there is nothing to move), still asserted only when «Порожній»; emptiness «Невідомо»
     refuses the action.
  4. **Scope table** *(proposal)* — per record type, in the retired account's tenant-neutral platform scope:

     | Record | Rule |
     |---|---|
     | external logins, email, platform Telegram binding | **move** (DEC-136 §3, unchanged; Telegram: revoke the retired binding first, then the survivor takes it — DEC-132 satisfied, not bypassed) |
     | practitioner profile | **move** if the survivor has none; **conflict** if both have one |
     | client links (`crm.clients.linked_actor_id`), bookings, attendance, memberships, payments, gamification, learning paths, shop | **move** by re-pointing the person reference; never copy — **except Gamification, Shop and Memberships, verified (#6094, memberships added #6092) to hold no person reference of their own** — LearningPaths was on this list until DEC-146 gave it one (a teacher-owned plan, `owner_kind='Practitioner'`, and an actor-subject enrolment); since #6305 its own step, `MoveLearningPathsOnMergeHandler`, re-points the retired actor's plans, the owner snapshot on every enrolment into them, and any enrolment whose subject is that actor, and a studio-owned plan or client-subject enrolment still follows the client-links row exactly as below: `Achievement`/`PointTransaction`/`RewardGrant`/`Enrollment`/`Order` all key on CRM's `Client.Id`, a stable tenant-scoped id the merge never changes, not on `PlatformActorId` (`GetEnrollmentsAcrossTenantsQuery`'s own comment states this is deliberate — the module "must not know CRM exists") — this holds for the studio half of LearningPaths only; `Membership`/`MembershipPurchase` are the same shape — `MembershipClientId` is constructed everywhere (`MembershipEndpoints`, `StudentMembershipClient`, `MembershipAdminClient`, `MembershipPurchaseClient`, `CrmAdminClient`) from a CRM `Client`'s own id, never from `PlatformActorId`. Those three modules (and LearningPaths' studio half) need no re-pointing step of their own; they resolve to the survivor automatically once the client-links row (above) moves — including the conflict case: if the survivor already holds their own linked `Client` in the same tenant, `MoveClientLinksOnMergeHandler` (#6091) skips that tenant and throws `crm.client_link_conflict_on_merge` rather than silently picking a row, so a collision here surfaces the same way it already does for the other exempted modules (the outbox drainer retries to `MaxAttempts` then poisons the row and alerts — never a silent mis-attribution) |
     | consents and accepted legal documents | **move**, keeping each record's original timestamp and version; a duplicate of the same document+version keeps the earlier acceptance |
     | notification preferences | survivor's win; the retired account's are **dropped** |
     | roles and tenant-owner membership | **conflict** — never moved automatically |
     | password / security stamp / recovery codes of the retired account | **dropped** |
     | the retired account row itself | **kept, disabled**, keys freed, so audit ids keep resolving |
  5. **Conflicts refuse, they are not auto-resolved** *(proposal)*: both accounts holding a practitioner
     profile, a tenant-owner membership, or any role conflict → the merge is refused with a typed reason and
     the operator resolves it out of band. A silent winner would decide someone's rights for them.
  6. **One transaction per module boundary is impossible, so the merge is orchestrated, idempotent and
     re-runnable** *(proposal)*: each module's re-pointing is its own step behind the outbox; a merge that
     stops half-way is marked in-progress and can only be completed, never abandoned, since (2) forbids undo.
     The retired account stays disabled from the first step.
  7. **Audit and events** *(proposal)*: one operator audit entry per merge (operator, time, reason, both
     account ids, per-module moved-row counts and ids; no raw phone, email or Telegram id). Domain events:
     `PlatformAccountsMerged` (survivor id, retired id) and `PlatformTelegramBindingRevoked` (already an
     existing concept; raised by the operator path with reason). Consumers register as `IOutboxEventHandler`.
  8. **The DEC-132 invariant is unchanged and now enforced at the end**: after a merge, no phone key has two
     accounts and no Telegram user has two active platform bindings; #5991's unique indexes are the
     backstop.
  9. **[owner, 2026-10-05, #7005] Exception to §1/§3 — an EMPTY phone-keyed duplicate may RELEASE its keys
     instead of merging (§4a).** When the email-keyed account holds the Host role and the data, a merge
     cannot run: §1 makes the phone-keyed account the survivor and §5 refuses a Host role on either side
     (`role_conflict`). If the phone-keyed duplicate is proven empty («Порожній», same re-proof as a merge)
     and holds no platform role and no Host facet, the operator may retire it **without a survivor**: its
     `UserName`/`NormalizedUserName` become a per-row tombstone (`released-<id>`), `PhoneNumber` is cleared,
     the row is disabled like any retired account and marked in its own column (`keys_released_by_action_id`,
     the audit entry's id — not `retired_by_merge_id`: a release is not a merge), and the real account takes
     the number through change-phone. Audited as `platform.users.release_keys`; irreversible like a merge (§2). This is the
     only retire-without-merge case; an account with data still merges, and an emptiness of «Невідомо»
     still refuses. A merge's retired row now frees its keys the same way — the table row «the retired
     account row itself … keys freed» was true of the text and false of the code until #7005.
  10. **[owner, 2026-10-06, #7009] A release DELETES the empty duplicate's external logins; it does not
     move them.** §4 moves a retired account's `AspNetUserLogins` rows to the survivor, but a release has
     no survivor, and emptiness is about a person's own records — it does not count external logins, so a
     proven-empty duplicate can still hold a Google/Facebook login. Left in place, that row keeps its
     `(LoginProvider, ProviderKey)` occupied and the real account cannot link the same identity (the
     primary key rejects it). So the release deletes the duplicate's login rows in the same transaction as
     the key release and the audit entry (ADR-0022). The **platform Telegram binding needs no handling on
     release**: `TelegramBindingEmptinessProbe` counts any binding row — active *or* revoked — as data, so
     an account holding one never proves «Порожній» and the release path never runs on it; adding a
     revoke-on-release step would be unreachable code and is deliberately omitted.
- Impacted Docs: `docs/ui/pages/platform/users/spec.md` (*Repair actions*: retire becomes merge, confirmation
  states irreversibility; #6011 is the current spec PR; the release-keys action of §9 needs its own spec
  section before any UI — not written, tracked on #7005); `docs/domain/decision-log.md`.
- Next Action: #5975 is re-specced from «retire» to «merge» and the
  per-module re-pointing steps are decomposed as tasks under #5964.

## DEC-138
- Title: The platform operator role model is graded and hierarchical — Support, Operator, Admin, Owner
- Status: Decided — the model, the matrix and the migration are the owner's ruling on #6009 (2026-09-21);
  items 4 and 6 were drafted for review and confirmed by the owner in the same session;
  **§3 and §6 amended by DEC-140** (Support reads invoices and the card display)
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-21, on #6009: «to be written up as the DEC»)
- Supersedes: **DEC-134 §1–§3** (two roles; the permission-name scheme; removal of `SupportAdmin`). DEC-134 §4
  (Owner-only grant, reason required, audited, last Owner cannot be revoked) and §5 (no two-person rule)
  stand, refined by item 4 below.
- Related: #6009 (this decision), #5964 (parent Feature), #5965–#5970 (the actions the matrix covers), #5963
  (operator audit trail), #5977 (role grants for phone-keyed accounts), DEC-116, DEC-134, DEC-137
- Context: DEC-134 gave two roles (Owner, Admin). The owner then ruled that operator roles are graded, because
  a support person who can only look must not hold the power to lock an account, and neither should hold merge.
- Decision:
  1. **Hierarchical.** `Owner ⊇ Admin ⊇ Operator ⊇ Support`. A policy names the lowest role that may act and
     admits every role at or above it. A person holds exactly **one** role.
  2. **Mapping to code.** Support = `SupportAdmin` (exists, ungranted and unchecked today — wired into the
     policies by the implementation). Operator = new `PlatformOperator`. Admin = `PlatformAdmin`, unchanged.
     Owner = `PlatformOwner`: Admin plus the only role that may grant Admin. `BillingAdmin` stays **unused**;
     billing sits with Admin and nothing migrates.
  3. **The matrix** — lowest role that may act:

     | Lowest role | Actions |
     |---|---|
     | **Support** (read) | people lookup and duplicate report; studio directory and detail; practitioner directory; subscription detail **including invoices and the card display (brand + last digits)** (DEC-140); data-export state; outbox, delivery and integration views; audit log. Support sees personal data (phone, email, bindings) in lookup, and **every such read is audited** (#5963) |
     | **Operator** | lock / unlock account; end sessions; internal-account flag; studio suspend / reactivate / deactivate; practitioner suspend / unsuspend; feedback-queue status; stop dunning; extend trial; create invoice |
     | **Admin** | merge (DEC-137) and Telegram-binding revoke; role grant / revoke; confirm invoice settlement (DEC-140); outbox requeue; payment funnel and metrics; legal-document editing |
     | **Owner** | everything above, plus granting or revoking **Admin** and **Owner** |

  4. **Granting** *(refining DEC-134 §4)*: Admin and Owner may grant and revoke Support and Operator
     (role management is an Admin action above); only Owner grants or revokes Admin or Owner. Reason required,
     audited; the last Owner cannot be revoked.
  5. **Migration.** Existing `PlatformAdmin` holders are Admin as they are; no data change. The seeder keeps
     granting Admin from config. Phone-keyed accounts get roles through #5977, not the email seeder.
  6. **The five existing `/platform` pages**:

     | Page | Read | Change |
     |---|---|---|
     | `/platform/users` | Support | merge and binding revoke: Admin |
     | `/platform/subscriptions` | Support (detail, invoices, card display) | confirm settlement: Admin; the other subscription actions: Operator (DEC-140) |
     | `/platform/privacy-requests` | Support | resolving a request: Operator |
     | `/platform/conversion-leads` | Support | status changes: Operator |
     | `/platform/legal` | Support | editing: Admin |

     Today every one of them is gated by `platform.admin` (Admin+), so this widens read access to Support and
     narrows nothing.
  7. **DEC-134 §2's `platform.<area>.<verb>` permission names are not adopted.** The ruling enumerates roles
     per policy; permissions underneath can return by a new DEC if a role that cuts across levels is ever needed.
- Constitutional alignment: platform roles are infrastructure rights and carry no trust implications; every
  personal-data read and every cross-tenant action stays audited.
- Impacted Docs: `docs/architecture/authorization-model.md` (Dimension 2, policy example — the DEC-134 rewrite
  is superseded in the same edit); `docs/ui/pages/platform/*/spec.md` (Auth line per page); `docs/domain/decision-log.md`.
- Next Action: implement under #5961/#5977 — `PlatformOperator` role, level policies, seeder unchanged. **The
  Support role is granted to no one until the operator audit trail (#5971) is live**, because Support reads
  personal data and every such read must be audited (#5963).

## DEC-139
- Title: One visibility-hiding layer over a person — account lock and catalogue hide are two sources of one
  effective level, delivered by an outbox event, never by rewriting the person's own settings
- Status: Decided — the model is the owner's ruling on #6010 (2026-09-21); items 7–9 were drafted for review
  and confirmed by the owner in the same session
- Priority: P2
- Owner: Danylo (owner ruling, 2026-09-21, on #6010: «to be written up as the DEC»)
- Supersedes: nothing. Retires `PractitionerProfile.Suspend()` / `PractitionerStatus.Suspended` **from the
  operator flow** (item 5); the removal of the old status is a separate task.
- Related: #6010 (this decision), #5964 (account lock), #5966 (practitioner hide), DEC-138 (who may lock / hide:
  Operator), DEC-011 (a platform actor has no tenant), ADR-0015 (the outbox), #5963 (operator audit trail)
- Context: two operator actions need the same mechanism. An account lock hides a person from feeds and
  schedules; a practitioner hide removes them from discover only; and clearing either must restore exactly what
  was there before. `PractitionerProfile.Suspend()` cannot do this — it overwrites `Status`, so a prior
  Draft/Active is lost; it has no unsuspend; and `PractitionerProfileSuspended` has no consumer.
- Decision:
  1. **State.** A separate aggregate in Platform, keyed by `PlatformActorId` (`IPlatformOwned`), holding two
     independent sources: `AccountLock` and `CatalogueHide`. It sits **over** the person's own visibility
     settings and `PractitionerProfile.Status` and **never modifies them**, so clearing a source restores
     exactly the prior visibility — there is nothing to restore from, because nothing was overwritten.
  2. **Combining.** Effective hiding is the **maximum** of the sources. `CatalogueHide` hides from discover
     only; `AccountLock` hides from feed, schedule and discover. Clearing one source leaves the other in force.
  3. **Delivery.** The aggregate raises outbox event `SubjectHidingChanged` carrying the **effective level**
     (recomputed from both sources on every change). Each consuming module — feed, schedule, discover — keeps
     its **own local projection** of hidden actors and reads it locally. **No synchronous contract query into
     Platform.** Consumers register as `IOutboxEventHandler` (ADR-0015).
  4. **Public profile under CatalogueHide.** The direct link keeps working — booking and publishing continue.
     The practitioner is removed from discover, search and the sitemap. The UI label stays «hide from catalogue».
  5. **Retiring `Suspend()`.** Operator hiding goes **only** through this layer. `PractitionerStatus.Suspended`
     is left in place but is no longer an operator action; removing it (and `PractitionerProfileSuspended`) is a
     separate task.
  6. **Consumer census** (2026-09-21, the command in `docs/architecture/domain-event-outbox.md`, controls
     passed: 77 registered handlers = 77 rows, no `UNRESOLVED`). **Feed, schedule and discover have no outbox
     consumer for hiding today.** Discover reads `PractitionerProfile.Status` directly
     (`PractitionerDiscoveryFeedSource`, `DiscoveryFeedSource`, `DiscoverClient`,
     `PractitionerDiscoveryEndpoints`); the public schedule and event surfaces (`PublicScheduleClient`,
     `EventDetailClient`, `StudioPublicHomeClient`) and `PublicContentClient` are Web-layer clients that query
     their modules directly. So each consumer is **new work**: a handler plus a local projection, and the
     direct reads that must consult it. The nearest existing handlers (`ScheduleCreated` ×5,
     `SlotInstructorAssigned` ×2) show the registration shape and nothing more.
  7. **Ordering and replay**: `SubjectHidingChanged` carries a per-actor monotonically increasing
     version, and a consumer ignores a version at or below the one it holds, so at-least-once redelivery and
     out-of-order arrival cannot resurrect a hidden person. A consumer built after the fact is seeded by
     replaying the log in `Sequence` order (ADR-0015), which needs no synchronous query either.
  8. **Fail direction**: an actor with **no row** in a consumer's projection is **visible** (nothing hides
     them); a projection that is **not ready** — not yet seeded by replay, or unable to answer — treats
     **every** actor as **hidden**, not visible, because the opposite failure shows a locked person on a
     public surface. A consumer therefore reports "not ready" until its replay has completed.
  9. **Audit**: each source change writes one operator audit entry with its reason (DEC-138 puts
     both actions at Operator). The layer records who set which source and when; the event carries no reason.
- Impacted Docs: `docs/domain/read-models.md` (a hidden-actors projection per consumer);
  `docs/architecture/domain-event-outbox.md` (census figure); `docs/domain/decision-log.md`.
- Next Action: decompose under #5966/#5964 — the Platform aggregate and event, then one task per consumer
  (feed, schedule, discover) each with a test that a locked actor disappears and a cleared one returns
  unchanged.
- Delivered (#6043): the aggregate `Platform.Domain.Hiding.SubjectHiding` (keyed by the actor, `IPlatformOwned`, both
  sources), `SubjectHidingChanged` (effective `HidingLevel` + per-actor `Version`) through the outbox, and the
  operator's catalogue hide / restore on `/platform/practitioners` with one audit entry per change. **Not yet
  delivered:** every consumer (discover, feed, schedule — each a handler + local projection, §6–§8), so a hide is
  recorded and not in force; and the wiring of `FlowOSUser.LockByOperator` (#5976) onto the `AccountLock` source.


## DEC-140
- Title: What a platform operator may do to a subscription — in the subject's favour freely, against it only
  on the subject's own written request, and never for non-payment
- Status: Decided — the ruling is the owner's, on #5984 (2026-09-21, consolidated after #6008 was closed as a
  duplicate); items 6, 8 and 9 are marked *proposal* and are drafted for review
- Priority: P3
- Owner: Danylo (owner ruling, 2026-09-21, on #5984: «Record this as the DEC»)
- Supersedes: nothing. **Amends DEC-138 §3 and §6**: the subscription detail, its invoices and the card
  display are read at Support (DEC-138 had put «payment data (card, invoices)» at Admin).
- Related: #5984 (this decision), #6008 (closed duplicate), #5967 (parent Feature), #5985 (the actions this
  gates), #5983 (subscription detail), DEC-095 / DEC-032 (anti-capture), DEC-093 (plan catalogue), DEC-138
  (roles), DEC-139 (account lock is the ToS-violation path, not this one), #5963 (operator audit trail)
- Context: operators can grant a discount and issue an invoice today; nothing else on a `Subscription`
  (`StartTrial`, `Suspend`, `Cancel`, `ScheduleCancellation`, `Activate`, dunning) has an operator caller.
  Some of those touch the subject's money or access, and DEC-095 forbids the platform from taking a studio or
  practitioner away unilaterally.
- Decision:
  1. **Roles are DEC-138's** (Owner ⊇ Admin ⊇ Operator ⊇ Support).
  2. **Action table:**

     | Action | Lowest role | Precondition | Subject notified | Reason |
     |---|---|---|---|---|
     | Read the detail: invoices, card display (brand + last digits), billing contact, accepted terms | Support | none; every read of personal data is audited (#5963) | no | n/a |
     | Extend trial | Operator | status `Trialing`; **never extended before**; at most **14 days** | yes | required |
     | Reactivate *(proposal, see 6)* | Operator | an operator-made suspension, or a scheduled cancellation not yet effective | yes | required |
     | Retry a charge | Operator | no charge already pending | yes | required |
     | Create an invoice | Operator | — | yes (the existing invoice notice) | required |
     | Stop dunning | Operator | dunning in progress | yes | required |
     | Restart dunning | Operator | only after an operator stop; resumes with the **same** `DunningAttempt`, no reset | yes | required |
     | Cancel | Operator | **the subject's written request**, referenced in the reason; **only** `ScheduleCancellation` — effective at period end, never immediate | yes | required, must cite the request |
     | Suspend *(proposal, see 8)* | Operator | **the subject's written request**, referenced in the reason | yes | required, must cite the request |
     | Confirm invoice settlement (the money arrived, e.g. a bank transfer) | Admin | the payment reference | yes | the reference |

  3. **Non-payment is never an operator action.** A lapse for non-payment is the automatic dunning's `Suspend`
     alone. An operator cannot suspend, cancel or otherwise cut off a subject without that subject asking.
  4. **Trial extension** is allowed **once**, enforced in the **domain** (not only the UI), at most 14 days —
     the length of the standard trial.
  5. **Dunning stop is a reversible hold**, not a terminal state: an operator restart resumes where it stopped,
     so a mistaken stop is repaired in the product and not with SQL.
  6. **Reactivate** *(proposal)*: it lifts something an operator did (a suspension made under item 2) or
     withdraws a scheduled cancellation. It does **not** turn a lapsed, non-paying subscription back into Pro:
     `Suspended` grants nothing and an unpaid row becomes Pro again only by paying or by a comp through the
     existing discount path. Otherwise «reactivate» would be a free-Pro switch.
  7. **Anti-capture guarantee (DEC-095).** A suspension of any origin **never blocks data export or deletion**.
     `Suspended` already means «core-only, data preserved»; the guarantee is an **invariant with a test**: the
     export and deletion paths do not read subscription status.
  8. **Suspend on request** *(proposal)*: the offer keeps paid access to the end of the period on cancellation.
     An immediate suspension forfeits the rest of a paid period, so the request must say that access ends now;
     if it only asks to leave, the action is **Cancel**, not Suspend.
  9. **No refund action.** The refund policy (14 days from payment, same card, reviewed within 14 days through
     the contacts page) is handled outside the backoffice. No action here moves money back; a refund action
     needs its own decision.
  10. **Every action is audited** (operator, subject, action, reason; no raw personal data) and **notifies the
      subject** — the notice is part of the action, not a follow-up.
- Cross-checked against the public texts (read from `src/Web/FlowOS.Web/Legal/`, 2026-09-21):
  - **Public offer, «Розірвання договору»**: the buyer may cancel at any time; cancellation stops the next
    charge and access lasts to the end of the paid period → the operator's Cancel is `ScheduleCancellation`
    (item 2, 8). The trial is not mentioned there, so extending it in the subject's favour contradicts nothing.
  - **Refund policy**: refund on cancellation within 14 days of payment while the period has not ended → no
    refund action in scope (item 9).
  - **Terms of service, «Припинення»**: access may be suspended for a serious or repeated breach or by law.
    That is a *person-level* basis and is carried by the account lock (DEC-139), not by an operator action on
    a subscription; it does not make item 3 soft.
- Constitutional alignment: the platform holds no subject's paid access or data hostage (DEC-095); operators act
  for the subject, not against them.
- Impacted Docs: `docs/ui/pages/platform/subscriptions/spec.md` (Auth line; the new actions and their
  confirmations); `docs/domain/decision-log.md`.
- Next Action: #5985 — the operator actions on `/platform/subscriptions`, canon spec first, with the once-only
  trial rule and the export/deletion invariant tested.

## DEC-141
- Title: Operator account controls — lock is a sign-in denial with a stored reason and kind, sessions end by
  stamp rotation that is actually observed, and a locked person is told once and never leaked to a stranger
- Status: Decided — items 4, 5, 6, 8 and 9 are the owner's rulings (issue comment on #5976, 2026-09-21, and the
  answers given in the implementing session the same day); items 1–3, 7 and 9 are *proposals* drafted for review
- Priority: P2
- Owner: Danylo (rulings marked [owner]); the rest drafted for review
- Supersedes: nothing. **Narrows DEC-139's «account lock» for this slice**: #5976 delivers the sign-in-denial half
  only; DEC-139's hiding layer (the `AccountLock` aggregate, `SubjectHidingChanged`, and the feed / schedule /
  discover consumers) is a separate follow-up and is not built here.
- Related: #5976 (this decision's implementation), #5964 (parent Feature), #5878 (the epic), DEC-138 (who may
  act), DEC-139 (the hiding layer this is the first half of), DEC-011 (a platform actor has no tenant),
  DEC-116 (the phone is the account key), #5963 / ADR-0022 (the operator audit trail), #5423
  (`InternalAccountReason`)
- Context: an operator can neither lock an account, end its sessions, nor mark it internal from the product.
  `FlowOSUser.MarkInternal`/`ClearInternal` exist on the aggregate but only a migration ever called them.
  Identity's own lockout (5 failed attempts, 15 minutes) is a brute-force brake, not an operator action, and
  the sign-in page's «спробуйте через 15 хвилин» would be false for an indefinite lock.
- Decision:
  1. **Five actions**, all on `/platform/users`: lock, unlock, end all sessions, mark internal, clear internal.
     Each needs a **reason** (≥ 10 characters) and writes **one** operator audit entry
     (`platform.users.lock`, `.unlock`, `.sessions_end`, `.internal_mark`, `.internal_clear`) in the **same unit
     of work** as the change, so an unaudited control does not happen. *(proposal)*
  2. **Who may act.** DEC-138 puts all five at **Operator**. `PlatformOperator` does not exist in code yet, so
     until it does the page's existing in-page `PlatformAdmin` gate applies and no role is widened; when
     DEC-138's level policies land, these five drop to Operator without a spec change. *(proposal)*
  3. **What lock is.** An indefinite Identity lockout (`LockoutEnabled`, a far-future `LockoutEnd`) **plus** a
     security-stamp rotation, plus two facts stored on the account: the reason and the **kind**
     (`Violation` | `Compromise`). Kind is required and never defaulted, because a default would make the
     neutral message an accident in one direction or the other. Unlock clears the lockout end and the two facts
     and resets the failed-attempt count. Lock is refused for the operator's own account and for the last
     `PlatformOwner`; both are **re-proved in the acting request**. *(proposal; the two limits are [owner])*
  4. **[owner] The person is told.** On lock the person receives a message with the reason and the support
     contact, on their email or, failing that, Telegram. For kind `Compromise` the message is neutral: it says
     the account is locked and to contact support, and carries **no** reason or detail (the reason stays in the
     audit entry and on the account, operator-only). A lock on an account with neither channel still succeeds
     and the sheet says beforehand that no message will be sent.
  5. **[owner] Disclosure at sign-in.** The locked message on the sign-in page is shown **only after the
     correct password**. A wrong password gets the ordinary invalid-credentials error, so nobody can probe
     whether an account is locked or read its reason by typing an identifier. Identity checks lockout before
     the password, so sign-in must verify the password itself first. Copy for a `Violation` carries the reason
     and the support contact; for a `Compromise` it is the same neutral text as the notification. The reason
     never travels in a query string (#5201): the page reads it server-side.
  6. **[owner] End all sessions** rotates the security stamp. It is allowed on the operator's **own** account,
     with a warning in the sheet that their own session ends too. It must actually end live sessions: a stamp
     rotation alone is observed by a cookie only at Identity's default 30-minute check and **not at all by an
     open Blazor circuit** (no revalidating authentication-state provider exists), so this decision **also
     requires** a short cookie validation interval and a revalidating circuit provider, verified with a second
     live session. The extra per-check read is accepted as the price. *(the requirement is [owner]'s DoD; the
     mechanism is a proposal)*
  7. **Unlock and internal.** Marking internal needs a reason; `IsInternal` already means «operated by the
     platform, not a person» (#5423) and this decision adds no consumer. Clearing needs a reason too. *(proposal)*
  8. **[owner] The person-visible reason is free text.** The confirmation sheet shows the operator the exact
     message the person will receive before they confirm. **Unlock notifies** the person, on the same channel,
     with a short «доступ відновлено».
  9. **[owner] The support contact** is the email the public `/contacts` page already publishes
     (`PricingMerchantOptions.Email`) — one source, no address in code. Where none is configured the message
     names no address and points at `/contacts`, which is anonymous and so reachable by a locked person.
  10. **Still open — not decided here:** which channel wins when an account has **both** email and Telegram
     (proposal: email, Telegram only as fallback); and whether a compromise lock should also hide the account
     from public surfaces — that is DEC-139's hiding layer, deliberately not part of this slice.
- Impacted Docs: `docs/ui/pages/platform/users/spec.md` and `mockup.html` (the account controls, row states and
  the lock sheet); `docs/ui/pages/account/sign-in/spec.md` (two new authored error codes; the existing
  `locked` copy stays brute-force only); `docs/domain/decision-log.md`.
- Next Action: #5976 — canon first (spec + mockup), then the domain verbs and tests, the commands, the sign-in
  path, the notification, and the session-invalidation mechanism. DEC-139's `AccountLock` source is NOT built
  here: the aggregate and `SubjectHidingChanged` belong to #6043, whose body already asks who creates it, and
  the wiring of this lock onto that source lands with it (or in a task blocked by it).

## DEC-142
- Title: A nullable `PlatformActorId` recording WHO LAST ACTED on an `IPlatformGlobal` aggregate is audit
  attribution, not ownership — a named, tracking-issue-anchored exception to
  `PlatformGlobal_Aggregates_MustNotCarry_AnActorId`, not a reason to relocate the field or loosen the guard
- Status: Decided
- Priority: P2
- Owner: flowos-architecture-reviewer, architecture ruling on #6067
- Related: DEC-075 (`IPlatformGlobal`), DEC-115 (marker-less register / ratification discipline), DEC-137 §7
  (an operator-attributed field holds a `PlatformActorId`, never a raw phone/email/Telegram id), #6022
  (`FeedbackSubmission`/`ConversionLead.ResolvedBy`, interim), #5971 / ADR-0022 (`OperatorAuditEntry`, the
  actual system of record these fields denormalize from)
- Context: #6022 added `ResolvedBy: PlatformActorId?` to `FeedbackSubmission` and `ConversionLead` — both
  `IPlatformGlobal` — to record which operator resolved a message or lead, following DEC-137 §7's rule that
  an operator-attributed field holds an id, never a display name or raw contact string. This collided with
  `PlatformGlobal_Aggregates_MustNotCarry_AnActorId`, whose reasoning ("an ActorId is a person, so carrying
  one makes the aggregate owned") is correct for a mandatory, scope-defining actor reference and does not
  hold for an optional, unresolved-by-default one that records an action rather than membership. #6022
  shipped a named interim exception and deferred ratification to #6067.
- Decision: audit-attribution and scope-defining actor references are different in kind, and the guard must
  distinguish them rather than treat every `PlatformActorId` member alike.
  1. A **scope-defining** actor reference is mandatory and present for the whole life of the aggregate; it
     answers "whose is this." Carrying one makes an aggregate `IPlatformOwned`, full stop — the guard's
     prohibition stands undiluted for this case.
  2. An **audit-attribution** actor reference is nullable, legitimately absent for most of the aggregate's
     life, and answers "who last acted on this," never "whose is this." It does not make the aggregate
     platform-owned any more than a `LastModifiedBy` column would.
  3. Both `FeedbackSubmission.ResolvedBy` and `ConversionLead.ResolvedBy` are audit-attribution: neither
     aggregate belongs to whoever resolves it, and the operator identity is independently, durably recorded
     in `OperatorAuditEntry` via `OperatorAuditActions.FeedbackResolve` / `ConversionLeadsAnswer` /
     `ConversionLeadsDismiss` — the aggregate's own field is a denormalized read convenience, not the sole
     record of who acted.
  4. The distinction is enforced as a **named, per-member exception list** on
     `PlatformGlobal_Aggregates_MustNotCarry_AnActorId` (`DeclaredAuditAttributionExceptions`), each entry
     citing a tracking issue — the same discipline as `TenantOwnershipCoverageTests.DeclaredExceptions` and
     `OrphanedHandlerGuardTests.KnownOrphans`. **Not** a blanket rule that every nullable `PlatformActorId`
     is automatically exempt: that would let a real ownership mistake hide behind nullability with no human
     decision recorded. The guard additionally asserts every allowlisted member is in fact
     `PlatformActorId?` (`AuditAttributionExceptions_MustBeNullable`) — the one mechanical fact that keeps
     the allowlist from becoming a name-based bypass for a mandatory owner field.
  5. **Rejected alternative:** moving `ResolvedBy` into a separate `IPlatformOwned` record shaped like
     `OperatorAuditEntry`. Rejected because (a) `OperatorAuditEntry` already records this — a second record
     would duplicate the audit trail's own job for no enforcement gain, and (b) `IPlatformOwned`'s contract
     ("belongs to an actor") is false for these aggregates regardless of which type carries the field;
     relocating the field does not make the underlying claim true, it only moves where a false claim would
     be encoded.
- Impacted Docs: `tests/Architecture/FlowOS.Tests.Architecture/Platform/PlatformGlobalScopeTests.cs` (ratified
  exception mechanism + new nullability guard); `docs/domain/decision-log.md`.
- Next Action: none — #6022's interim exception is now ratified as-is and the nullability guard is added in
  the same change that records this entry.

## DEC-143
- Title: Act/licence-contract PDF rendering (#6035) — PDFsharp + a bundled font, a generalised
  `ISignedArtifactStore`, `LegalDocumentKind.LicenceContract` as a new, non-public-route ContentHub
  document, and the discovered ceiling on "renders deterministically for the same input"
- Status: Decided
- Priority: P3
- Owner: — (implemented per #6035; no separate owner ruling sought — a rendering/storage implementation
  detail, not a product or legal decision. The PDFsharp package choice itself was already owner-approved,
  2026-09-21, per the issue body)
- Related: #5356/DEC-125 (deferred "the Act-rendering design" explicitly to this issue), #4507 (the licence
  agreement is a draft prepared FROM the public offer, not the same document), ADR-0004 (module boundary /
  contract model), ADR-0011 (media storage precedent for a through-app-only store)
- Context: #5356 shipped signature verification and left rendering the two documents a
  `DocumentSigningRequest` can be opened for — the licence contract and the recurring Акт
  приймання-передачі — as a named, deliberately deferred gap (`ISigningDocumentRenderer` did not exist).
  The existing `ISignedArtifactStore` (#5356/#5363) stored only the post-signature `.p7s` container, with
  its extension and content type hardcoded in both adapters. The licence text lives in
  ContentHub's `LegalDocument`, and Platform may not reference ContentHub (ADR-0004).
- Decision:
  1. **PDFsharp 6.2.4** (MIT), owner-approved. It needs a custom `IFontResolver` on Linux (no system fonts
     to fall back to) and Cyrillic support (the product's own language), so `SigningDocumentFontResolver`
     bundles DejaVu Sans/Bold (Bitstream Vera license — permissive, embedding explicitly permitted; text at
     `Subscriptions/Fonts/LICENSE.txt`) as embedded resources rather than reading installed fonts.
  2. **`ISignedArtifactStore` is generalised, not duplicated.** Its `PutAsync` now takes a `contentType`
     parameter (`SigningDocumentContentTypes.Pdf` / `.Pkcs7Signature`), and the two adapters no longer
     append a hardcoded extension — the reference itself now carries one (`FileKeyVerifier` mints
     `"filekey/<thumbprint>/<guid>.p7s"`; a renderer's caller mints its own `.pdf` reference). The store's
     own shape (opaque key, Put/Get, no listing, no delete — legal evidence, never collected) is unchanged
     and still the right one for a rendered-but-unsigned document, per the store's own doc comment.
  3. **The ContentHub boundary is crossed through an explicit contract**, mirroring `IAcceptedTermsResolver`
     exactly: `ILicenceContractTextResolver` (Platform.Application, no ContentHub reference) is implemented
     by `LicenceContractTextResolver` in the Web composition root, which calls ContentHub's
     `GetPublishedLegalDocumentQueryHandler` and maps its DTO into Platform's own `LicenceContractText`
     record. `ISigningDocumentRenderer` and `PdfSharpSigningDocumentRenderer` never see a ContentHub type;
     `PlatformModule_DoesNotReferenceOtherModuleProjects` continues to pass unmodified because nothing new
     violates it.
  4. **`LegalDocumentKind.LicenceContract` is a new ContentHub value, not a reuse of `PublicOffer`.** #4507's
     own design sources name the licence agreement as "the FlowOS draft prepared from" the owner's example,
     distinct from "the live /offer" — three separately-reviewed artefacts, not one. It carries no public
     route (unlike the other four kinds): it is read only through the signing flow, never at an anonymous
     URL. `docs/ui/pages/platform/legal/spec.md` is corrected accordingly (it previously asserted exactly
     four groups); no `LegalDocumentAdminClient`/`LegalDocumentSeeder`/`SitemapEndpoints` change is needed
     or made — those already handle an arbitrary kind count (the admin client) or are correctly silent for a
     kind with no public route (the seeder/sitemap), so extending them is a content/ops task for whoever
     first authors the licence-contract text, not this issue.
  5. **"Renders deterministically for the same input" (the issue's own DoD) does not mean byte-identical,
     and that ceiling is PDFsharp's, not this renderer's — verified by decompiling PDFsharp 6.2.4, not
     assumed.** Three independent, unconditional `Guid.NewGuid()` call sites exist in its own save
     pipeline with no public override: `PdfFontDescriptor.CreateEmbeddedFontSubsetName`'s six-letter font
     tag (PDF Reference §5.5.3, regardless of embedding mode), `PdfMetadata.GenerateXmp`'s
     `xmpMM:DocumentID`/`InstanceID`, and `PdfTrailer.CreateNewDocumentIDs`'s trailer `/ID` array. Nothing
     in `PdfSharpSigningDocumentRenderer`/`PdfTextFlow` reads the wall clock or calls `System.Random`, so
     those three ids are the ONLY source of variation between two renders of the same input —
     `PdfSharpSigningDocumentRendererTests` proves this by redacting precisely those three shapes and
     asserting equality (plus exact length equality unredacted). The real usage pattern (DEC-125's
     successor: render ONCE, pin the SHA-256 the renderer returns, never re-render to compare) never
     depends on the stronger, unachievable guarantee — recorded here so a future reader who wants true
     byte-determinism does not re-discover this by trial and error.
- Impacted Docs: `docs/ui/pages/platform/legal/spec.md` (group count no longer hardcoded to four);
  `docs/domain/decision-log.md`.
- Next Action: none for this issue. #6036 (open a signing request on confirmed settlement / on purchase)
  and #6034/#6037 (verification against the pinned hash, retry) are the follow-ups that actually call
  `ISigningDocumentRenderer`/`ILicenceContractTextResolver` and decide where the SHA-256 this issue returns
  gets pinned on `DocumentSigningRequest`.

## DEC-144
- Title: #6036 — signer identity lives on `Subscription`, not on the request; the two outbox handlers that
  open a signing request read-and-defer rather than invent one; a `SubscriptionActivated`-keyed idempotency
  guard distinguishes redelivery from a genuine resubscription; the UI to collect it is a named, deferred
  successor (#6084), not a silent gap
- Status: Decided
- Priority: P3
- Owner: — (implemented per #6036; the underlying "where/how is signer identity collected" question was
  put to the repo owner directly — not assumed — given #4507's own acceptance criterion that this is a
  legal/UX decision, not a technical one. Answer: a one-time field on the subscription, editable, read by
  the outbox handlers rather than collected inline)
- Related: DEC-143/#6035 (renderer/store this issue calls), DEC-125 (marker-less `DocumentSigningRequest`),
  #4507 (signature follows payment, never gates it; "who signs is not always the person paying"), #5364 (the
  resubscription-concludes-a-new-contract precedent this issue's idempotency mirrors), #6084 (the deferred
  UI successor), #6037/PR #6083 (the `documentSha256` parameter this issue's `Request()` calls depend on)
- Context: #6035 shipped rendering/storage with no caller. This issue wires the two triggers named in its
  own task objective — `SubscriptionInvoiceSettlementConfirmed` (PeriodAct) and `SubscriptionActivated`
  (LicenceContract, per the owner's "follows payment" ruling on #4507, not a purchase-intent event) — and
  had to resolve a genuine, canon-acknowledged gap along the way: nothing in the product had anywhere to
  collect `SigningIdentity` (full name, role, tax id). `docs/ui/components/SubscriptionSettingsBody/spec.md`
  itself names this as unresolved, assigned to "whichever slice opens requests."
- Decision:
  1. **`Subscription.SignerIdentity` (nullable, settable more than once) is the CURRENT identity; each
     `DocumentSigningRequest.Request()` call snapshots it into that request's own immutable `Signer`.** Not
     stored on the request-opening command itself, because both outbox handlers fire from a domain event
     with no live user to ask — the identity must already exist before the event drains, or the handler
     cannot proceed. `SetSignerIdentityCommand`/`SetSignerIdentityHandler` (self-service, mirroring
     `RequestSubscriptionCancellationCommand`'s shape) exist to set it, but are unwired to any UI —
     documented via `OrphanedHandlerGuardTests.KnownOrphans["SetSignerIdentityHandler"]` citing #6084, the
     tracking issue filed and native-sub-issue-linked to #5356 in this same change.
  2. **Both outbox handlers READ Subscription.SignerIdentity and DEFER (log a warning, open nothing) when
     it is absent**, rather than inventing a placeholder or blocking the outbox drain. This is the literal
     shape of the DoD's "SigningIdentity is collected and validated before a request is opened." Known,
     accepted gap: nothing re-drives a deferred event once the identity is later set — #6084's DoD names
     this as something its own implementer must resolve (manual re-drive or a backfill sweep), rather than
     leaving it undiscoverable.
  3. **`ISignedArtifactStore`'s reference for a rendered document is `RenderedSigningDocumentReference.For(requestId)`
     — a pure function of the request's own id, not a new column.** `DocumentSigningRequest` carries no
     "where is the unsigned PDF" field; one is unnecessary when any future reader (a "preview before you
     sign" surface) can recompute the same string from the id it already has.
  4. **Idempotency is two different shapes for two different reasons**, both read-before-write against the
     target repository rather than trusting the event alone (mirrors `MembershipGrantOnSettlementHandler`'s
     precedent, cited in both handlers' own remarks): PeriodAct keys on `(InvoiceId)` — at most one request
     per confirmed invoice, ever. LicenceContract keys on "an OPEN (non-terminal) request already exists for
     this subscription" — a redelivered `SubscriptionActivated` must not open a second one, but a genuine
     resubscription AFTER the first contract reached Signed/Expired/Cancelled legitimately opens a new one,
     the same reasoning `Subscription.RecordTermsAcceptance` already applies to accepted-terms evidence
     (#5364).
  5. **`ISubscriptionSubjectDisplayNameResolver`** (Studio → `Tenant.Name`; Practitioner → null, since
     `FlowOSUser` carries no display name at all per DEC-126) supplies the "Замовник" name a rendered
     document prints, mirroring `IBillingReceiptEmailResolver`'s exact Studio/Practitioner split. Callers
     fall back to the signer's own name when it resolves null — always present and validated by the time a
     request can open, so the fallback is never itself null.
  6. **`SubscriptionSignerIdentitySet` implements `ICarriesPersonalData`** (#4618): a Practitioner subject
     attributes to that actor's own export (`PersonalDataSubject.Actor`); a Studio subject reports UNKNOWN
     rather than attributing a representative's name to the studio account's export — a representative may
     hold no FlowOS account at all, and there is no export to attribute it to.
- Impacted Docs: `docs/domain/decision-log.md`; `tests/Architecture/FlowOS.Tests.Architecture/OrphanedHandlerGuardTests.cs`
  (`SetSignerIdentityHandler` → #6084).
- Next Action: #6084 builds the collection UI (canon-first — no spec/mockup exists yet) and decides how to
  re-drive any subscription whose settlement/activation event already drained with no identity on file.
  #6034 is the next consumer of `DocumentSha256`/the rendered artefact (verifying an uploaded signature
  against the pinned hash).

## DEC-145
- Title: `AttendanceRecord` disposition — frozen, read-only legacy archive; not a live model, not deleted
- Status: Decided
- Priority: P4
- Owner: Platform Engineer (architecture verdict via `flowos-architecture-reviewer`, #6110)
- Context: DEC-040's Next Action left "resolve `AttendanceRecord` disposition (blueprint Open question
  §12.2)" open. #5767 removed the last production writer of `AttendanceRecord` (the dead POST
  `/attendance` path, which would have silently under-consumed memberships if reconnected — #3120 had
  already moved real visit-consumption to `SealedVisitConsumptionAdapter`/`ActOccurrence.Seal()`).
  #5787 then removed the last reader, keeping only the entity/table mapping alive because #6064's
  `AttendanceRecordEmptinessProbe` (merged the same day) reads it directly for the platform-admin
  Users-page emptiness indicator (`EmptinessProbeRegistryCoverageTests`). Two years after DEC-040, the
  question of whether to restore a writer or delete the entity was still open and #6110 was filed to
  close it.
- Options:
  - A: wire a new production caller to `AttendanceRecord.Create` (e.g. from `ActOccurrence.Seal()`
    alongside its existing `AttendanceMarked` republish).
  - B: delete `AttendanceRecord` (entity, table, `AttendanceRecordEmptinessProbe`) outright.
  - C: freeze it — no new writer, no deletion, disposition recorded explicitly.
- Decision (variant C — selected): **`AttendanceRecord` stays a frozen, read-only legacy archive.**
  - Not A: `ActOccurrence`/`ParticipantPart` are the constitutional successor to `AttendanceRecord`'s
    binary presence semantics (DEC-039/DEC-040, ADR-0012) — they model multi-role presence and
    self-attested evidence that `AttendanceRecord` has no field for. Wiring a second live writer would
    resurrect the two-writers-for-one-fact split DEC-039 explicitly rejected, and repeats a mistake
    already caught once: `ActOccurrence.cs`'s own remarks note that binding new behaviour onto the
    `AttendanceMarked` backward-compat republish "nearly happened during #3096" and was rejected because
    it "would have compiled, passed its tests, and silently never deducted a visit."
  - Not B (yet): `PersonalDataProjectionBackfillJob.BackfillAttendanceAsync`
    (`src/Web/FlowOS.Web/Privacy/PersonalDataProjectionBackfillJob.cs`) reads `attendance_records`
    directly for GDPR export of historical Present/NoShow rows written before #5767 — rows with no
    `ActOccurrence`/`ParticipantPart` equivalent, since the act model didn't exist when they were
    written. Deleting the entity now would silently drop that legacy data from GDPR export with no
    migration — a compliance regression, not a cleanup. Deletion needs a data-migration prerequisite
    (backfill those rows into a durable, entity-independent export form) as its own task, not folded
    into this one.
  - Registry coverage needs no change: `AttendanceOccurrenceEmptinessProbe` already covers the live
    constitutional model (`ParticipantPart`/`IssuedTrustSignal`/`ComposedTrustLedgerEdge`, per
    `EmptinessProbeRegistryCoverageTests.Excluded`); `AttendanceRecordEmptinessProbe` covers only the
    frozen pre-cutover rows. The two are not redundant — removing the latter with no replacement would
    leave backoffice blind to any actor whose only presence footprint predates the act model.
- Constitutional alignment: invariant 3 / DEC-039-040 (single constitutional presence model — no second
  live writer for the same fact); no system-as-judge concerns raised.
- Impacted Docs: this entry closes DEC-040's Next Action; no blueprint/ADR text change needed since
  ADR-0012's model is unchanged by this decision.
- Risks if Delayed: none — this was a documentation gap (an unrecorded disposition), not a code defect;
  the frozen behaviour was already correct in production.
- Next Action: if `AttendanceRecord` deletion is ever pursued, file it as its own Task with an explicit
  prerequisite — migrate every historical Present/NoShow row into a durable, entity-independent GDPR
  export form, then drop the entity/probe/DbSet together. No action required otherwise.

## DEC-146
- Title: A learning plan is owned by a studio OR a teacher — one `LearningPath` aggregate with a
  `PlanOwner`, `INullableTenantOwned`; a teacher plan enrols platform actors
- Status: Decided (owner, 2026-09-26, on #6297 Q1–Q3 + record form); S1 (domain + migration) implemented
  in #6304 — studio behaviour unchanged; S2 (teacher authoring at `/practitioner/learning-paths/…`, the
  owner-scoped lesson picker, merge/emptiness/GDPR registration) in #6305; S3 open (#6306)
- Priority: P2
- Owner: Danylo (rulings on #6273 Q2 and #6297); design by `flowos-domain-designer`
- Supersedes: nothing. Departs from ADR-0013/DEC-045's two-aggregate split for this context, in line
  with the later DEC-109, DEC-119 and ADR-0019.
- Related: #6297, #6273, #6270, #6274, #6265, #6263; DEC-011, DEC-032, DEC-046, DEC-109, DEC-115,
  DEC-119, DEC-123, DEC-137; ADR-0013, ADR-0019
- Context: «Студия никого не учит, учат учителя, поэтому учитель задает планы обучения», revised to
  «возможно стоит рассмотреть дуальный подход, где есть планы учителя и студии» (#6273 Q2). Today
  `LearningPath` and `Enrollment` are `ITenantOwned` only (`LearningPath.cs:9`, `Enrollment.cs:9`), a
  plan records no author, and the plans cell is keyed on the account's own tenant claim for both
  facets (`DefaultActiveFeedStore.cs`, the `FeedRole.LearningPaths` case) — so a teacher with no
  studio of their own can neither see nor author a plan.
- Options:
  - A: one aggregate with an immutable owner value object (selected).
  - B: a second aggregate `PlatformLearningPath : IPlatformOwned` beside the tenant one (ADR-0013 shape).
  - C: teacher-only — `LearningPath : IPlatformOwned`.
- Decision:
  1. **`LearningPath` carries an immutable `PlanOwner(Studio | Practitioner, Id)` and implements
     `INullableTenantOwned`.** `TenantId` is present iff the owner is a studio, and equals its id; it
     is derived inside `Create`, never passed separately. `PlanOwnerKind` is persisted as a string.
  2. **`Enrollment` carries `EnrollmentSubject(Client | PlatformActor, Id)`** and a snapshot of the
     plan's `PlanOwner`. The subject kind must match the owner kind (Studio → CRM client, Practitioner
     → platform actor; `enrollment.subject_kind_mismatch`). The Published check moves from
     `EnrolStudentCommand` into `Enrollment.Enrol` (`enrollment.path_not_published`), and a teacher
     cannot enrol in their own plan (`enrollment.cannot_enrol_in_own_plan`).
  3. **A teacher plan belongs to the person**: no studio authors, reads or enrols into it, and no
     `StudioCollaboration` ending affects it. **A studio plan belongs to the studio** and is unaffected
     by any teacher leaving. Ownership is never transferred; a copy would be a new plan under a new
     owner, filed separately if ever asked for. A teacher plan's steps reference only that teacher's
     own `PlatformContentPage`s and carry no `ClassTypeId`.
  4. **A teacher may enrol only an actor who holds an open `TeacherStudentEdge` with them**; the
     student may withdraw at any time (DEC-032 consent, DEC-123 counterweight). Walk-in clients with
     no platform account use studio plans. Student self-enrolment from a public page is a later
     Feature with its own discovery surface.
  5. **Gamification points stay on studio plans only.** Motivation for teacher plans is built on plan
     progress (required steps done, completion), which both kinds already carry; a person-scoped
     points ledger would need Gamification to gain a subject value object and is a separate decision.
  6. **Recorded as a DEC, no ADR** — the same kind of change as DEC-109/DEC-119: no new module,
     `DbContext`, marker type or project reference.
- Why not B: `Enrollment` and the student's «Навчання» read would have to ask both aggregates — the
  "asked only one" defect class ADR-0019 rejected — and the lifecycle invariants would be written
  twice. ADR-0013's second `DbContext` answered a tenant query filter this context does not have.
- Why not C: existing plans carry no author, so migrating them would mean guessing every owner.
  Option A still allows teacher-only later without another schema change.
- Consequences:
  - Migration backfills `owner_kind='Studio', owner_id=tenant_id` and `subject_kind='Client'`
    explicitly (not as a column default); `client_id` is renamed `subject_id`; CHECK constraints tie
    `tenant_id` to the owner; the slug becomes unique per owner.
  - Every repository predicate matches Kind **and** Id — a `ClientId` and a `PlatformActorId` share
    one Guid column (the ADR-0019 collision case), so this needs a real-database test.
  - LearningPaths loses its DEC-137 merge exemption once actor owners/subjects exist and needs a
    re-pointing handler; the new value objects need manual emptiness-probe registration and a GDPR
    export entry.
  - Host keeps «План навчання» showing studio plans; the Teacher facet reads the teacher's own plans
    by actorId (the #5013 «Сторінки» split). **#6270 is re-scoped** from "remove plans from Host" to
    that facet split, and the #6263 epic's Host resolved set must include plans.
  - #6274 builds on plan progress. #6265 (the label) is independent of ownership.
- Impacted Docs: `bounded-contexts.md` (Learning Paths), `ubiquitous-language.md` (Learning Path,
  Enrolment), `invariants.md` (learning paths), `events.md`, `docs/ui/pages/me/feed/spec.md`,
  `docs/ui/pages/workspace/spec.md`, `docs/ui/pages/admin/learning-paths/spec.md`, DEC-137's scope
  table — each updated by the slice that changes the behaviour it describes.
- Next Action: S1 domain + migration (studio behaviour unchanged); S2 teacher authoring + facet
  split (#6270); S3 teacher-plan enrolment + the student union; then #6274.

## DEC-147
- Title: Conduct belongs to the class's teacher at the moment it starts — a conductor recorded on
  `ActOccurrence`, refused to anyone else by the aggregate, with the studio's hosts as the fallback
  when the class has no teacher with a platform account
- Status: **Proposed — awaiting owner ratification before #6362's conduct PR merges.** The ruling is
- Supplemented: **Supplemented by DEC-255 (D21-K9):** after the occurrence is open the Teacher part is moved by a separate host-only command.
  the owner's (2026-09-26); the shape below is the implementer's and is what needs ratifying.
- Priority: P1
- Owner: Danylo (ruling 2026-09-26 on #6362: «Проводит занятие тот, кто указан преподавателем в
  момент начала занятия»; host fallback and host-at-seal answered the same day); design by
  `flowos-domain-designer`
- Supersedes: the Host-facet conduct gate (`EventDetail.razor` `_canEdit` on «Провести заняття»);
  #3088's "host as arbiter" for any class whose conductor is its teacher.
- Related: #6362, #6122, #6370, #3088, #3142, #2595, #2762, #3067; DEC-032, DEC-043, DEC-059, DEC-094,
  DEC-098, DEC-137
- Context: conduct — the roster, walk-ins, presence rulings, closing the class — was gated only by the
  UI, on the ACTIVE Host facet plus the tenant claim. `ActOccurrence` checked no actor:
  `RecordStudentPresent`/`RemoveWalkInPart`/`HostResolvePresence` received `recordedBy`/`removedBy`/
  `host` unchecked, `Seal` received none, and no Web client method checked the caller at all. Under
  hoteling (DEC-094) the person running a class is its teacher, who may hold no Host facet and no
  tenant claim (#2595), and who therefore could not conduct their own class. The manual open also
  anchored the Host part on whoever opened the roster.
- Options:
  - A: a conductor recorded on the occurrence, refused by the aggregate (selected).
  - B: an authorization policy each Application handler asks.
  - C: keep the Host facet and add the teacher beside it.
- Decision:
  1. **`ActOccurrence.Conductor` (`TrustSubjectRef?`)** is fixed when the occurrence opens, from the
     slot's instructor's `LinkedActorId`. An occurrence opens only once the class has begun (the clock
     sweep and the conduct key both fire from `StartUtc`), so that value IS the teacher at the start,
     and it does not follow a later change to the slot.
  2. **Every conduct write refuses anyone but the conductor** (`act.not_conductor`):
     `RecordStudentPresent`, `RecordTeacherPresent`, `RecordPartNotFulfilled` (now takes the actor),
     `HostResolvePresence`, `RemoveWalkInPart`, and `Seal(sealedBy, proof)`. The participant's own acts
     (`ConfirmOwnPresence`, `DeclineOwnPresence`, `SelfAttestAfterSeal`, `JoinBySelfAttest`,
     `CorroborateWalkInAfterSeal`, `IssueTrustSignal`) are not conduct and are untouched. The clock's
     close is `SealOnTimeout(proof)` and has no actor.
  3. **No conductor named** — the class's teacher has no platform account (DEC-032), or the row predates
     this decision — means the aggregate refuses nobody, and **any Host of the studio conducts**. A
     studio may have several Host accounts, and which of them is a host is an Identity fact the
     aggregate cannot see, so the Web client checks it (`ITenantHostResolver.IsHostOfTenantAsync`),
     server-side, before every conduct action. The UI additionally keeps #2762's active-facet rule for
     this fallback.
  4. **The host's part is the host's, never the opener's.** A host opening the roster lays it Present
     (as before); the teacher opening it lays the tenant's host Pending, as the clock does (#3142).
  5. **A teacher who conducts may not rule on the host's part**, either way
     (`act.host_part_not_rulable_by_teacher`). When the teacher closes the class, a host part still
     Pending is closed as not fulfilled **by timeout** (owner ruling 2026-09-26), so the host may
     supply their own word afterwards (`SelfAttestAfterSeal`), whose re-assembly raises the edges the
     seal could not. With no conductor named, a Pending host part still blocks the seal, as before.
  6. An account merge (DEC-137) re-points the conductor with the rest of the retired identity.
- Why not B: a predicate each handler must remember to ask is the #3067 failure; the next handler
  forgets it. Only the host fallback lives outside the aggregate, and only because the aggregate
  cannot answer it.
- Why not C: two people ruling on one roster is the ambiguity the ruling removes.
- Limit, stated: the teacher is read when the occurrence opens, not at the start instant. A slot's
  instructor can still be changed in the minutes between the start and the first open (the sweep's
  interval); a change made then becomes the conductor. Closing that needs either an
  instructor-locked-after-start rule in Scheduling or a re-point handler, and neither is built.
- Consequences: a nullable `attendance.act_occurrences.conductor` column (every existing row reads as
  "host conducts", which is what it was); `SealActOccurrenceCommand` and
  `RecordPartNotFulfilledCommand` carry the actor; `IAttendanceAdminClient` gains `MayConductAsync`
  and every conduct method checks it; the roster names the host (and «Ви» for the viewer) instead of a
  constant «Ви (організатор)». Lease terms deciding conduct and payee (DEC-098) are a follow-up.
- Impacted Docs: `docs/ui/components/EventDetail/spec.md` (conduct, via #6370), `invariants.md`
  (Attendance), `ubiquitous-language.md` (Conductor).
- Next Action: owner ratifies; #6362's conduct PR merges; the phone-add and payment PRs build on it.

## DEC-148
- Title: Two ways a walk-in stops sleeping — the person's own code at the moment they are added, or their
  own settled payment together with the conductor's Present mark at the close; payment alone never
- Status: **Ratified by the owner, 2026-09-27** («я ратифицирую предложения по DEC-148», on #6362). Rule 1 is implemented by #6362's phone-add PR (#6374);
  rule 2 in two parts — the domain rule and its settlement consumers first, then the payment step that mints a
  walk-in's order. The rulings are the owner's (2026-09-26); the shape is the implementer's.
- Priority: P1
- Owner: Danylo (rulings 2026-09-26 on #6362: «Да, отп вполне хорошо»; «Только при условии что учитель
  при закрытии занятия указал присутствие»); design by `flowos-domain-designer`
- Amends: the #3241/#3254/#3089 dormancy rule (`IsUncorroboratedHostMarkedWalkIn`).
- Related: #6362, #6365, #6366, #3089, #3241, #3254, #3256, #3932; DEC-057, DEC-071, DEC-147; ADR-0017;
  `trust-economy.md` §4 (non-convertibility); `trust-mechanism-spec.md` RES-010
- Context: a walk-in the host marks is dormant because the marker is both the only source and the
  beneficiary; only the walk-in's own word (`ConfirmOwnPresence`, `CorroborateWalkInAfterSeal`) wakes it.
  #6362 adds latecomers by a phone code and settles their order afterwards, possibly after the class.
- Decision:
  1. **A code confirmed at the moment of adding is the person's own act.** The code reaches the person's
     phone and only they can give it, so `ActOccurrence.AttachConfirmedWalkIn` lays the walk-in with the
     conductor as recorder and stamps it self-attested at the moment of confirmation: its evidence is
     Corroborated and it is never dormant — the standing a booking gives. The code is verified by the
     composing layer (a `PhoneOtpPurpose` of its own, so no other door's code can stand in for it), as
     `JoinBySelfAttest` trusts a verified booking. It cannot be hard-removed; a mistake is retracted as an
     absence.
  2. **Payment plus the Present mark at the close** *(payment PR)*. A walk-in added without a code wakes
     iff (a) an order minted for exactly that walk-in is **provider-settled** — online or POS, never the
     desk/cash marker, which is the teacher's word — and (b) the part is Present when the occurrence
     seals. Recorded as a nullable settlement stamp on the part, not as a `PresenceEvidence` value:
     payment is evidence of intent, not of presence. Driven by `IOutboxEventHandler`s on the settlement
     events; no module references another.
  3. Payment alone never wakes a walk-in, and neither does a Present mark alone. A wake is one-way: a later
     refund does not put the walk-in back to sleep.
  4. *(Amended by DEC-149: waking also releases the ledger credit the seal withheld.)* Waking raises no `TrustEdgeEligibilityRaised` and appends nothing to a ledger. It only makes the
     reflection edges offerable, and those still need a human signal — which keeps non-convertibility
     (§4): money never becomes Довіра.
  5. An anonymous visitor (DEC-057 surrogate, #6365) has no platform identity and is untouched by both.
- Limit, stated: neither a code nor a payment proves identity. A second SIM, or paying one's own QR,
  fabricates at the cost of the price (≈ the acquiring fee when the payee is the teacher). Accepted under
  RES-010 — inflated trust is worthless and ≥2 real people is the floor; the same two-account farm is
  already possible through bookings. Revisit when a lease makes the teacher the payee (DEC-098 follow-up).
- Consequences: rule 1 — a new `PhoneOtpPurpose.ConductorAddsParticipant` (string-persisted, so no
  ordinal risk), a per-teacher and per-number send limit in its own partition, and no sign-in on confirm.
  Rule 2 — nullable `own_payment_requested_at` / `own_payment_settled_at` columns on `occurrence_parts`; a
  deterministic walk-in order reference keyed by the PART, `walk-in-<part id>` (`WalkInPaymentOrderId`) — merge-
  safe (DEC-137 re-points subjects, never part ids) and no longer than a booking reference, the longest monobank
  has accepted from us (83 with a retry suffix, measured on staging 2026-09-27; monobank documents no limit);
  deliberately outside the unattempted-order sweep, since an unpaid walk-in order stays owed;
  `IOutboxEventHandler`s on `PaymentCompleted`, `MonobankPaymentCompleted` and `PosChargeCompleted` only. The
  conductor's request to pay is stamped on the part BEFORE any checkout exists, and from then on the part cannot be
  hard-removed (`act.walk_in_with_own_payment_not_removable`) — so a settlement can never arrive for a walk-in
  that is no longer on the class.
- Impacted Docs: `invariants.md` (Attendance), `docs/ui/components/EventDetail/spec.md` (#6370),
  `trust-mechanism-spec.md` (dormancy) with rule 2.
- Next Action: none for the decision; the payment step (#6362 PR 4b) is what first mints a walk-in order, so rule 2 is inert until it ships.

## DEC-149
- Title: A sleeping walk-in earns the host and the teacher no ledger credit until it wakes — the seal defers
  its `AttendanceConfirmed` entries, it does not drop them
- Status: **Accepted** (owner, 2026-09-27, on #6366: «Да, я не против "ні"»).
- Priority: P2
- Owner: Danylo
- Amends: DEC-148 rule 4; the #3241/#3254/#3089 dormancy rule.
- Related: #6366, #6362, #6377, #4385, #4378; DEC-148, DEC-057; `trust-mechanism-spec.md` RES-010.
- Context: a walk-in the host marks (no code, no booking, no own payment) is dormant for REFLECTIONS because
  the marker is both the only source and the beneficiary. Measured on #6366: the seal still raised that
  walk-in's `TrustEdgeEligibilityRaised` edges exactly as for a booked student, so the host's ledger (Space)
  and the teacher's (Knowledge) gained +1 `AttendanceConfirmed` from an act only the host attested.
- Decision:
  1. Not intended. `ActOccurrence.ComputeEligibleEdges` — shared by the seal, `PendingLedgerEdges` and
     `ReconcileLedgerEligibilities` — leaves out a student part that is an uncorroborated host-marked walk-in,
     by the same predicate that puts its reflections to sleep. The post-seal presence path does the same.
  2. **Deferred, not dropped.** The edges surface again the moment the walk-in wakes, by any of DEC-148's ways:
     - their own word before the seal, or a code at adding (rule 1) → the seal offers them as for a booking;
     - their own provider-settled payment before the seal (rule 2) → the same;
     - `CorroborateWalkInAfterSeal` → raises the walk-in's own pending edges, composed in the same request;
     - their own payment settling AFTER the seal → the settlement consumer is a background handler and may
       not compose a ledger entry (inv 3), so the edges wait in `PendingLedgerEdges` until the host's own
       sealed-roster reopen settles them (#4385).
  3. **DEC-148 rule 4 now reads:** waking makes the reflection edges offerable AND releases the ledger credit
     the seal withheld — the same `AttendanceConfirmed` a booked student's presence gives, never more. It
     raises nothing a booked, host-marked student would not have raised; money still buys no Довіра signal.
  4. A walk-in who never wakes leaves no ledger credit. Fail-safe: an under-credited real walk-in, never a
     fabricated one.
- Consequences: `CorroborateWalkInAfterSeal` takes the presence proof and its handler returns the raised
  eligibilities, which `TrustReflectionClient` composes.
- Impacted Docs: `invariants.md` (INV-ACT-008), `trust-mechanism-spec.md` (dormancy).
- Next Action: none.

## DEC-150
- Title: An order takes more than one desk settlement — each carries its own `:desk:<n>` reference, and none is
  taken while an online checkout is still live
- Status: **Accepted** (owner, 2026-09-27, on #6396 — chose a second desk settlement on the same order over a
  follow-on order, and refusing cash while a checkout is live over accepting the over-settlement).
- Priority: P3
- Owner: Danylo
- Amends: ADR-0017 (the provider-reference convention, beside #3655's retry reference).
- Related: #6396, #6362, #6387, #4671, #3655, #5566; DEC-071, DEC-072, DEC-148.
- Context: «one desk settlement per order» was never a rule — it fell out of `RecordOfflinePayment` keying its
  row by the order's subject ref, which is unique per tenant (`uq_payments_tenant_order_id`). The first online
  attempt under a subject takes that same ref, so after any attempt — failed, expired, or a partial that
  settled — the teacher could no longer take the rest in cash, and a partial cash payment could not be topped
  up in cash either.
- Decision:
  1. **Same order, another row.** A desk settlement whose subject ref is already held by a row is recorded
     under `{subjectRef}:desk:{n}`, `n` one past the desk rows already under that subject. The first desk
     settlement on a subject no row holds keeps the bare subject ref, unchanged. A follow-on order is rejected:
     every consumer resolves ONE order per subject, and two orders under one subject is #5566's class.
  2. **The double-tap guard holds by the same index.** `n` is derived from what is already recorded, so two
     concurrent taps derive the same reference and the loser trips `uq_payments_tenant_order_id` →
     `payment.order_already_recorded`, the answer #4671 gives. A later desk row on a settled order gets the
     same answer; one above what is still owed is `payment.amount_exceeds_outstanding`.
  3. **Not while a checkout is live.** A desk settlement is refused (`payment.checkout_still_open`) while an
     attempt under the subject is `Pending`: that attempt can still settle, and cash beside it would
     over-settle the order. The teacher resumes the QR or waits for the attempt to end.
  4. **A desk reference is not an online attempt.** `LiqPayAttemptReference.SubjectRefOf` strips `:desk:<n>`
     as it strips `:retry:<hex>`, so every consumer that maps a settlement back to its booking or walk-in finds
     it; `BelongsTo` does NOT count it, so resume, retry and monobank reconciliation keep reading the online
     attempt. A desk reference is never sent to a provider.
- Consequences: the walk-in and booking phase 3 offers «Готівкою» whenever no checkout is open, including after
  a partial cash payment or a failed or partial online one; «Решту можна оплатити за QR» and «with no online
  rail cash must cover all» are retired, since the rest can always be taken at the desk again. `DebtDetail`'s
  «partial remainder not supported» is now a UI gap, not a model one.
- Impacted Docs: ADR-0017, `docs/ui/components/EventDetail/spec.md` (phase 3).
- Next Action: a remainder key on `DebtDetail` (follow-up).

## DEC-151
- Title: monobank Tap-to-Phone is a free in-person rail with its own connection; its integrator id is platform
  configuration, and a T2P payment settles only on FlowOS's own authenticated status read
- Status: **Accepted** — rail classification: owner ruling 2026-09-26 (recorded on #6359); the rest: the
  direction proposed on #6359 after reading monobank's T2P docs, approved by the owner 2026-09-27 («Да давай»).
- Priority: P2
- Owner: Danylo
- Related: #6358, #6359, #6406, #6407, #6408, #6409, #6410, #6426, #6427; DEC-082, DEC-093, DEC-095; ADR-0019; #2870, #4337, #3388, #4601.
- Context: a studio wanting to take a card at the desk had exactly one path — PrivatBank's «Термінал», which
  needs a «Приват24 для бізнесу» account even when monobank is the studio's only bank. monobank's
  Tap-to-Phone («Термінал by mono») closes that gap. Its docs (read 2026-09-27): the charge is a universal
  link carrying an integrator id "generated by mono, given to the partner"; the result arrives as a callback
  whose signature scheme is undocumented ("contact support for the key"); and an authenticated
  `GET /api/merchant/t2p/terminal/payment/external/status` (merchant `X-Token`) returns the same body.
- Decision:
  1. **In-person rail.** `PaymentProvider.MonobankTerminal = 4`, `IsOnline == false`: what DEC-082/DEC-093 make
     free is a card present at the desk, not which bank issued the terminal app. Ungated by Pro.
  2. **Its own connection.** Credential = merchant token + MT terminal id (`MonobankTerminalCredential`, encoded
     in the one encrypted `ProviderCredential`). It never rides the online `Monobank` row, even with the same
     token: that row is Pro-gated, and sharing it would let disconnecting or rotating one rail silently break
     the other (INV-PAY-009/012).
  3. **Integrator id = platform configuration** (`MonobankTerminal:IntegratorId`). It identifies FlowOS, not a
     studio. While it is blank the provider is not offered at all — a connection that can never charge is a
     dead end — and it is not a required environment key until monobank has issued it.
  4. **Settle by status, not by callback** (INV-PAY-023, implemented in #6408): a callback only triggers FlowOS
     to ask monobank, with the tenant's own token, for that payment's status. A forged callback therefore
     cannot settle anything, independent of signature verification (#6410, blocked on the key).
  5. **A stale attempt is replaced, not waited out** — owner ruling 2026-09-27 on #6408 («Заменять»). A used
     link cannot be reused, so when the operator starts a new charge and monobank CONCLUSIVELY answers
     `pending` or 404 for an attempt older than two minutes, that attempt is expired in the same commit as
     the new one. Accepted cost: an operator still finishing the first tap after two minutes can complete
     both links; the late success still settles (INV-PAY-016), and the over-settled order raises the existing
     host alert (#3782, once per order) — no refund is recorded automatically; the host decides whether to
     refund or apply the credit. The rejected alternative — refusing on `pending` — would block T2P for that
     order for 24 h if monobank reports an abandoned link as `pending`. An inconclusive read never replaces.
  6. **A declined in-person (or online) membership charge starts a retry window, not a cancellation** —
     owner ruling 2026-09-27 on #6426 («Должен быть повтор»). `MembershipPurchaseOnPosChargeFailedHandler`
     (#3830) cancelled the purchase and voided its order the instant `PosChargeFailed` arrived, leaving no
     room for the desk to retry a wrong PIN without opening a brand-new purchase and a new order once #6424
     ships. It is replaced by `MembershipPurchaseOnAbandonmentLapsedHandler`, reacting to
     `PaymentAbandonmentLapsed` instead — the same 30-minute grace window `FailureGrace`
     (`PaymentExpiryWorker`) already gives a declined online card on a booking (#3832/owner ruling on
     #3845), reused unchanged rather than duplicated: the sweep that raises it is generic over every
     `Payment` row, keyed on nothing but `Status`/`FailedAt`, so Booking was never the only module it could
     serve — Membership simply had no subscriber. `MembershipPurchaseOnPaymentFailedHandler` (LiqPay) and
     `MembershipPurchaseOnMonobankPaymentFailedHandler` (monobank online) move onto the same lapse for the
     identical reason: an online membership retry hit the same immediate-cancel defect, and Booking already
     treats all three refusal rails as one grace, not three special cases. Only `PaymentExpired` and
     `OrderAbandonedWithoutAttempt` are untouched — both already name a window that ran out, not a refusal
     that just happened.
  7. **The retry-preserving guard is deliberately narrower than Booking's, not silently wider.**
     `MembershipPurchaseCancellationHandler` gains a virtual `GuardsAgainstLiveSiblingOrSettledOrder` check
     — a `Pending` sibling attempt on the order defers the cancellation (that attempt's own outcome brings
     the drain back), and an order already settled is left alone — the same shape
     `SeatReleaseOnPaymentAbandonmentHandler` already applies to every Booking route. It is overridden `true`
     only on `MembershipPurchaseOnAbandonmentLapsedHandler`, the new route, and left `false` (its default)
     on `MembershipPurchaseOnPaymentExpiredHandler`: widening it there would also change the #3821 behaviour
     of cancelling the purchase and marking a coincidentally-settled charge refund-owed, which is untouched,
     tested behaviour outside #6426's scope — a candidate for its own follow-up issue, not a side effect
     here. A retry that itself ends unpaid needs no new mechanism beyond the guard: it mints its own
     `Payment` row against the same order (the `:retry:<hex>` convention `MembershipPurchaseOrderId`/
     `LiqPayAttemptReference` already carry), that row lapses on its own account 30 minutes later, and the
     purchase is cancelled then.
  8. **Verify at connect; the terminal id is picked, never typed** — owner ruling 2026-09-27 on #6359's open
     questions 2 and 3 («Да» / «Лучше да», #6427). Connecting «Термінал monobank» calls monobank's own
     `terminal/list` with the merchant token entered — a token monobank rejects (`FORBIDDEN`) is refused
     inline, before anything is stored. On success the ONE terminal `terminal/list` returns for that token is
     what gets stored (the overwhelmingly common case: one merchant token, one «Термінал by mono» phone); a
     token with no registered terminal, or with more than one (the schema anticipates several, each carrying
     its own `name`), is also refused inline — picking among several is deferred, not solved, here. Rotate
     re-verifies the same way against the new token before it replaces the old one. **The `terminal/list` call
     itself is what proves the token — a successful provider API call is exactly the bar
     `PaymentProviderConnection.MarkVerified` already sets**, so a verified connect stamps `LastVerifiedAt`
     immediately rather than waiting for this rail's first real charge, generalizing #3388/#4601's own
     reasoning to connect time. The connected state gains one more status row — ID терміналу — since the id
     is not a secret (DEC-151 rule 2 already renders it as plain text) and previously lived only inside the
     encrypted credential, unreadable by the studio that entered it.
- Consequences: a studio using both monobank rails enters its merchant token twice. The PrivatBank POS commands
  gain their first production caller and a retry path (#6407). #6426 widens the retry grace to all three
  membership refusal rails (LiqPay, monobank online, and this decision's own in-person terminal), not only
  the in-person one #6359 raised the question for — flagged in the #6426 design pass as a scope decision,
  not assumed. #6427's rule 8 removes the manual «ID терміналу» field entirely — a studio that had already
  connected before #6427 keeps working unchanged (its stored credential already carries a valid MT… id), and
  only Connect/Rotate change shape.
- Impacted Docs: `ubiquitous-language.md` (Payment Rail, Terminal, Integrator Id), `docs/architecture/feature-flags.md`,
  `docs/ui/pages/admin/settings/spec.md` (#6427); `invariants.md` INV-PAY-023 lands with #6408; `events.md`
  (`PaymentAbandonmentLapsed`/`PosChargeFailed` Consumer Contexts, #6426).
- Next Action: owner — request from monobank support the callback signature key, FlowOS's integrator id, and
  which status an abandoned link reports.

## DEC-152
- Title: SMS becomes the primary confirmation channel on the sign-in door AND on Settings — Безпека;
  Telegram moves to the reserve-authenticator sheet / the fallback line respectively — the THIRD
  reversal of the sign-in door's channel-primacy question, and the FIRST decision record for Settings'
  own ordering
- Status: Decided
- Priority: P2
- Owner: Danylo (owner ruling, team chat, 2026-09-28: «заведи так же задачу на изменение страниц входа и
  в целом валидации мобильного телефона. Теперь смс - основной канал подтверждения номера. Телеграм
  можно вынести в меню к другим идентити провайдерам на страницах входа. И сделать вторичным способом
  подтверждения на страницах настроек. Все так же предлагаем создать пасскей і заходити по нього.»); the
  symmetric-gate ruling for the sign-in door (ruling 2 below) was asked and answered interactively during
  #6510's implementation, 2026-09-28.
- Supersedes: **DEC-122 in full**, on the sign-in door — its title ("Telegram is the PRIMARY confirmation
  branch… SMS is an alternative") and rulings 1-7 all describe an ordering this entry inverts.
  **DEC-121 ruling 3, narrowly** — the sign-in door's reserve-authenticator sheet membership (email+
  password, Google, Meta) gains Telegram sign-in as a fourth entry. **Nothing on Settings** — no prior
  decision-log entry ever governed `SecuritySettingsBody`'s phone-verification ordering (verified by
  search); this is that surface's FIRST decision record, not a reversal, and should not be read as
  continuing DEC-121/DEC-122's door-specific history. Does **NOT** supersede: DEC-116 (Telegram remains A
  confirming channel on both surfaces, just not the primary one), DEC-117 (both channels remain equal
  proof — completely unchanged, out of scope by the epic's own text), DEC-120 (SMS-to-own-number
  recovery, unrelated), DEC-130 (passkey ordering — the owner explicitly reaffirmed «Все так же
  предлагаем создать пасскей и заходить по нему»).
- Related: #6505 (epic), #6510 (sign-in door), #6511 (Settings/Безпека), DEC-116, DEC-117, DEC-120,
  DEC-121, DEC-122, DEC-130, `docs/ui/pages/account/sign-in/spec.md`,
  `docs/ui/pages/account/sign-in/mockup.html`, `docs/ui/components/SecuritySettingsBody/spec.md`
- Context: **On the sign-in door, this is the third time this exact question has been ruled on** —
  DEC-121 ruling 2 (2026-09-06) built step one on SMS alone; DEC-122 (2026-09-07) reversed that to
  Telegram-primary, citing the TurboSMS-credential outage (#5284) and the owner's cost preference
  (Telegram is free, SMS is money — DEC-122 ruling 5); this entry reverses it back to SMS-primary, by a
  fresh, unrelated owner ruling with no stated repudiation of DEC-122's own reasoning — the cost argument
  still holds, and is not what changed. **On Settings, there is no such history**: `SecuritySettingsBody`
  shipped its Telegram-primary phone-verification row (#4823, #5877) without ever being owner-ruled on
  which channel should lead — this entry is where that ordering first becomes a recorded decision rather
  than an implementation default nobody examined.

  DEC-122 ruling 7 (2026-09-08) named a gap in its own design and deliberately left it unfixed: "if the
  platform bot token were ever also absent, the door would render a primary branch that cannot complete
  and no visible alternative at all… it gets its own task." This entry's ruling 2 is that task, inverted:
  the newly-primary channel (SMS) is the one that can now be unconfigured, and the question is symmetric
  — resolved below rather than left open a second time.
- Decision:
  1. **Sign-in door primary branch is SMS, wherever `ISmsSender.IsConfigured`** (`ISmsChannelAvailability`
     in `SignInPage.razor`, the same predicate `SendPhoneVerificationCodeCommand` already refuses on). The
     confirm key posts `/account/sign-in/phone` — DEC-121's original code-based confirm — and Telegram
     sign-in moves into the «інші способи» reserve sheet, positioned alongside Google/Facebook/email+
     password/passkey: a way IN to an account, not the lead branch. The sheet row posts the SAME form via
     `formaction` (`/account/telegram-signin/start`), reusing the mechanism DEC-122 ruling 2 used for the
     SMS alt-link, now applied to Telegram from inside the sheet instead.
  2. **Symmetric gate on the sign-in door — resolves DEC-122 ruling 7's named-but-unfixed gap.** Where
     `ISmsSender.IsConfigured` is false, SMS cannot be the primary branch (pressing it could only answer
     `otp_unavailable`, the exact defect ruling 7 named for the SMS alt-link and now applies to the
     primary key). Telegram auto-surfaces as the door's sole primary branch instead — the confirm key
     posts `/account/telegram-signin/start` and is labelled accordingly — **mirroring DEC-122 ruling 7's
     own reasoning symmetrically**: an alternative (or, here, a primary) that can only refuse is not
     offered as live.
  3. **Settings — Безпека's phone-verification row primary action becomes SMS.** The row's primary line
     collapses the pre-DEC-152 "no number stored" / "number stored, unconfirmed" distinction (that
     distinction existed only to describe Telegram's own no-typing mechanic, which SMS does not share —
     see the component spec's own note) into one channel-neutral "not verified" line, with a `.sec-edit`
     button opening the existing #5408/DEC-126 "Change number" form (typing + SMS OTP). Telegram moves to
     a `flow-muted`-toned permanent pointer below it, mirroring the exact CSS/copy shape («Не вдається...?»
     + a `.sec-edit` button) the SMS pointer used before this reversal, with the two channels swapped —
     `StartPhoneVerificationAsync` (the Telegram deep-link mint-and-navigate) is unchanged in every respect
     except which slot names it.
  4. **DEC-117's channel equality is unchanged on both surfaces.** Both channels remain equal proof of the
     number; ruling 4 of DEC-122 stands untouched. What changes is presentation order only.
  5. **The cost preference (DEC-122 ruling 5) is an explicit, deliberate owner override for THESE two
     surfaces, not a repeal of the general preference.** DEC-122 ruling 5's standing preference — prefer
     Telegram where the situation allows, because it is free and SMS is money — is not rescinded; the
     owner's 2026-09-28 ruling names SMS as the default on the sign-in door and Settings despite it, the
     same way a specific ruling narrows a general one elsewhere in this log (e.g. DEC-133 narrowing
     INV-CRM-002). The sign-in door's already-bound-chat cost optimization (#5292/DEC-122 ruling 5
     applied) continues unaffected, now wired to the SMS-primary key instead of the Telegram-primary key
     it was built against.
  6. **Passkey (DEC-130, shapes A and C on the door; the Settings passkey row) is completely unchanged**
     on both surfaces — regression-checked in #6510/#6511's acceptance criteria, not re-ruled here.
  7. **Anti-enumeration constraints (#5249, sign-in door only — Settings is an authenticated surface with
     no such constraint) are unaffected by which channel is primary.** The response/redirect shape stays
     identical regardless of which channel delivers, whether a Telegram binding exists, or which key the
     person pressed.
- Consequences: `SignInPage.razor`'s `FormAction`/`ConfirmLabel` invert their default; the `.auth-alt`
  SMS-alt-link markup is removed (SMS no longer needs a quiet alternative beside itself — it is the
  primary), and a new sheet row is added for Telegram. `SecuritySettingsBody.razor`'s phone-verification
  block swaps which button opens the #5408/DEC-126 form (`OpenPhoneChangeFromHint`, unchanged by name)
  versus which calls `StartPhoneVerificationAsync`, and the `KeyGateBody` banner sentence is reworded to
  lead with SMS. New resource keys: `SignIn.ConfirmBySms`, `SignIn.ContinueWithTelegram`,
  `SecuritySettings.PhoneVerifyTroubleHintSms`; `SecuritySettings.PhoneNotAdded` is retired (its
  Telegram-specific "the number will come from Telegram" framing has no SMS equivalent and the state it
  described no longer has a distinct line).
- Impacted Docs: `docs/ui/pages/account/sign-in/spec.md` (Behaviour section, canon vocabulary paragraph —
  #6510), `docs/ui/components/SecuritySettingsBody/spec.md` (Phone verification note, Discrepancies —
  #6511, this surface's first decision record).
- Next Action: #6510 implements the sign-in door; #6511 implements the Settings/Безпека phone-verification
  row. Both were written from the same owner ruling in the same session; a future reader finding this
  entry duplicated (once per sibling branch, before either merged) should treat the duplication as
  expected coordination cost, not drift — keep one canonical copy on merge.

## DEC-153
- Title: A teacher may see a student's tel/mailto contact only while the channel is open, only what the student consented to disclose, and every read is audited on a platform-scoped record
- Status: Decided
- Supplemented: **Supplemented by DEC-291 (D32-I2):** the invitation screen says that the phone is closed until the person opens it.
- Refined: **Refined by DEC-283 (D28-M2, K10):** the disclosure is an override per edge on top of the global setting; an existing edge inherits the global value.
- Supplemented: **Supplemented by DEC-271 (D25-S2, K4):** on the student card «Подзвонити» is shown only when the phone is disclosed; `mailto:` is not shown.
- Supplemented: **Supplemented by DEC-262 (D24-K2):** a disclosed contact is one of two bases of the right to write inside the service (the other is the channel right of `TeacherStudentEdge`).
- Priority: P3
- Owner: Danylo (owner ruling, session chat, 2026-09-29: approved the recommendation «контакт только при открытом канале, только указанный учеником, аудит каждого показа» and, after the tenant-scope finding below, «ок, продолжаем» on the platform-audit + student-consent shape)
- Related: #6548, #6493, #6263, DEC-011, DEC-035, RES-009, `docs/ui/components/StudentDetail/spec.md`, `docs/ui/components/EventDetail/spec.md`, `docs/architecture/privacy-and-compliance.md`
- Context: `StudentDetail` (Стрічка → «Учні») is the drill-in of a `TeacherStudentEdge`, which is platform-scoped: a student is a platform actor with no tenant (DEC-011). Nothing carries a teacher-facing contact for that person today. `EventDetail` grants contacts only per class, and its spec makes the disclosure audit (`ContactDisclosure`, Compliance) required in the same change as any widening. But `ContactDisclosure` is `ITenantOwned` with studio-only subject kinds (`ScheduleSlot`, `Payment`), so it cannot record a read whose viewer and subject have no tenant. RES-009/DEC-035 treat the teacher-student edge as a privacy keystone.
- Decision:
  1. **Gate.** A contact is shown to a teacher only while `TeacherStudentEdge.IsChannelOpen` is true. A revoked channel (`RevokeChannel`, #5329) removes the contact from the sheet immediately; the edge and the row stay.
  2. **Source is the student's own consent, not the account.** Only a contact the student has explicitly chosen to disclose to their teachers is readable. An account phone or email that exists is NOT thereby disclosable. *(Refined by DEC-169, #7118: the account value may fill the field, but only by the student's explicit action.)* Absent consent, or absent a contact, the glyph is omitted, not disabled and not «немає».
  3. **Audit.** Every read that actually returns a contact writes a disclosure record in the same change, never at key-render time; a refusal writes nothing (the rule `ContactDisclosure` already follows). Because neither viewer nor subject has a tenant, the record is a NEW platform-scoped aggregate (`IPlatformOwned`, guarded by `PlatformScopeInvariantTests`), keyed on viewer actor and student actor, not on the contact value. `ContactDisclosure` is left tenant-owned and unchanged: widening it to `INullableTenantOwned` was rejected because it would blend an audit of studio-client access with an audit of platform-person access.
  4. **Reach.** `StudentDetail` renders `tel:` / `mailto:` reach glyphs from that read, per the edge-fact-row grammar in its spec.
- Consequences: three separable pieces, filed as their own tasks rather than folded into #6548: the student-side consent surface, the platform-scoped disclosure aggregate with its migration and guard registration, and the `StudentDetail` glyphs plus the query behind them. #6548 itself is spec-first only until those exist. The «No fetch» contract of `StudentDetail` is relaxed for contacts only, and only via that gated read.
- Impacted Docs: `docs/ui/components/StudentDetail/spec.md`, `docs/architecture/privacy-and-compliance.md` (Deferred Controls: platform-scoped disclosure).
- Next Action: follow-up tasks below; implement in the order consent, audit, glyphs.

## DEC-154
- Title: Gamification serves learning plans of both owner kinds — `Achievement`/`PointTransaction` gain a `GamificationSubject` and become `INullableTenantOwned`; the Pro gate leaves gamification and the standalone «Досягнення» cell is retired
- Status: Decided (owner, 2026-09-29, on #6534 Q1–Q5)
- Superseded: **Superseded in part by DEC-248 (D20-R1…R5):** item 6 — the owner configures reward rules «за що → що» (a reduced `RewardRule`), and `Reward` / `RewardGrant` get a `RewardOwner` and a nullable tenant. **Superseded in part by DEC-247 (D20-A1):** item 8 — the history of achievements lives in «Навчання», not beside the Enrollments cell.
- Priority: P3
- Owner: Danylo (rulings on #6534 open questions, session chat); design by `flowos-domain-designer` shape, recorded on #6534
- Supersedes: DEC-146 item 5 («Gamification points stay on studio plans only») — that item deferred exactly this decision («a separate decision»).
- Related: #6534, #6274, #6533, #3182, #3183, #4148, #4628; DEC-109, DEC-115, DEC-137, DEC-146; ADR-0015
- Context: DEC-146 gave learning plans two owners (`PlanOwner` Studio | Practitioner) and two enrolment subjects (`EnrollmentSubject` Client | PlatformActor). `Achievement`, `PointTransaction` and `RewardGrant` still require a non-null `TenantId` and a CRM `AchievementClientId`, so a teacher-owned plan motivating a platform-actor student (no tenant, no CRM record) cannot be represented. Separately, `LearningPaths → Gamification` is a `ProjectReference` edge (`IPointsPort`), a boundary violation filed as #6533.
- Options:
  - A: reshape the three aggregates in place with a subject value object and a nullable tenant (selected).
  - B: a second platform-scoped gamification aggregate set beside the tenant one — rejected for the reason DEC-146 rejected its Option B: every read would ask two aggregates.
- Decision:
  1. **`GamificationSubject(Client | PlatformActor, Id)`** replaces `AchievementClientId` on `Achievement` and `PointTransaction`. Same shape as `EnrollmentSubject`.
  2. **`Achievement` and `PointTransaction` implement `INullableTenantOwned`.** `TenantId` is present iff the subject is a `Client` (a studio plan) and null for a `PlatformActor` (a teacher plan); the kind/tenant pairing is enforced in the factory and by a CHECK constraint, not left to callers.
  3. **Idempotency re-keys** from `(TenantId, Source)` to `(TenantId, SubjectKind, SubjectId, Source)`; a null tenant cannot disambiguate two owners.
  4. **`AchievementType` stays append-only, ordinal, explicit numbers**; learning-plan triggers are appended at the end.
  5. **Consumption is event-driven.** Gamification.Infrastructure registers `IOutboxEventHandler`s (non-generic, `string EventType`) for `StudentEnrolled`, `StepCompleted`, `EnrollmentCompleted`, `EnrollmentWithdrawn`; withdrawal reverses per `docs/domain/gamification.md`. `IPointsPort` / `GamificationPointsAdapter` and the `LearningPaths → Gamification` reference are deleted (closes #6533). The Booking→Gamification Web-trigger wiring migrates to the outbox only where a slice touches it — not as its own piece of work.
  6. **Fixed award rules, no configuration aggregate** (owner: «пока без конфига»). The `Program`/`Rule` model in `docs/domain/gamification.md` stays unbuilt.
  7. **Pro is unbound from gamification** (owner: «Про отвязывается от геймификации»). The award-side gate (#3182) and the `AchievementsId` entry in `FeedGroupPolicy.ProGatedIds` both go. A studio's gamification no longer depends on its plan.
  8. **The standalone «Досягнення» cell is retired.** Achievement history renders beside the Enrollments cell, marked with an indication that it comes from a plan (owner: «рядом, но с индикацией»); the exact grammar is a canon spec-first change, not settled here.
  9. **No data migration.** Existing rows may be dropped (owner: «можно дроп»), so slice 1 is a fresh schema, with no backfill.
- Consequences:
  - **DEC-137's merge exemption for Gamification ends**: it was justified by the module holding no person reference, and a `PlatformActor` subject is one. A re-pointing handler (as `MoveLearningPathsOnMergeHandler` did in #6305), an emptiness-probe entry and a GDPR export entry are part of slice 1, not follow-ups.
  - Every repository predicate matches subject Kind **and** Id — a `ClientId` and a `PlatformActorId` share one Guid column (the ADR-0019 collision case) — with a real-database test.
  - `Reward` and `RewardGrant` stay `ITenantOwned` and studio-only (owner, 2026-09-29, «да»): with no configuration model there is no teacher-defined reward, and `RewardGrant` keeps `AchievementClientId`. This narrows #6534's «all three aggregates» to two.
  - `EventRollup` (#4148/#4628) serves reporting only (slice 5); it cannot compute a live per-subject unlock.
  - `PlatformScopeRatificationGuardTests` / `TenantOwnershipCoverageTests` need no exemption: `INullableTenantOwned` is the declaration.
- Impacted Docs: `docs/domain/gamification.md`, `docs/domain/bounded-contexts.md`, `docs/domain/invariants.md`, `docs/domain/events.md`, `docs/ui/blueprints/gamification-framework.md`, `docs/ui/pages/me/feed/spec.md` — each updated by the slice that changes the behaviour it describes.
- Next Action: file the six slices below #6274, each naming #6534 as its design source.

## DEC-155
- Title: Email sign-up returns as a way to CREATE an account, and the phone requirement moves from the
  door to a later gate — the gate itself is not built yet
- Status: **Ratified by the owner, 2026-09-29** (team chat, on #6597: «Регистрацию думаю стоит давать, но позже
  гейтить» and «6 — да» to the question below, whose recommended option was non-production only). The ruling
  is the owner's; the shape is the drafter's.
- Priority: P2
- Owner: Danylo (chat ruling 2026-09-29, on #6597: «Регистрацию думаю стоит давать, но позже гейтить,
  сейчас даже разрабатывать очень неудобно»); drafted by Tesseract
- Amends: DEC-121 ruling 3 (email+password "is no longer a way to create the key") and DEC-116 ruling 1
  (the account key is the phone number) for the period until the gate ships. Does not touch DEC-117/120/122
  (SMS and Telegram as channels that prove a number).
- Related: #6597, #5236 (a typed number must never be an account key with nothing behind it), DEC-116,
  DEC-121, DEC-122
- Context: DEC-121 made the phone the one door. Every account, in every environment, now needs a working
  SMS or Telegram confirmation to exist, which the owner finds unworkable while the product is still being
  built and tested. The request on #6597 was "email sign-up, with the phone required only at booking or
  any action that needs the account key".
- Decision (as understood; ratify or correct each line):
  1. **An account may be created from an email and a password, with no phone.** It exists with
     `PhoneNumber = null`, so #5236's invariant holds by construction: there is no typed-but-unproven
     number to mistake for a key.
  2. **The phone gate is deferred, not dropped.** A later change asks for a verified phone at booking (and
     at any other action that needs the account key). Until it ships, an email-only account is not stopped
     at those actions.
  3. The phone door of DEC-121 stays as it is, and stays the recommended path.
- Scope of item 1 — **RESOLVED: non-production only, behind a configuration switch.** The question asked was
  **all environments, or non-production only?**
  Read literally («сейчас даже разрабатывать неудобно»), the pain is development and testing. **Recommendation:**
  a configuration switch (`Auth:EmailRegistration`), on in Development and Staging, off in Production until
  the gate in item 2 exists — it gives the owner what blocks work today and does not open production to
  phone-less accounts that can book with no proof of a person behind them. If the owner wants it on in
  production too, the gate in item 2 becomes the precondition to think about first, not the follow-up.
- Consequences: a registration path on the "other ways" sheet, with the name/email/password fields DEC-121
  removed; the account-merge machinery already handles a phone later joining an email account
  (`MoveBookingSubjectsOnMerge`), which is what makes deferring the gate cheap. `docs/ui/pages/account/
  sign-in/spec.md` and its mockup change in the same PR that implements this.
- Risks if Delayed: development and testing stay gated on real SMS delivery.
- Risks if Accepted as read: an email-only account can act before any phone gate exists — a spam and
  duplicate-person surface. Accepted for non-production; for production it is the reason for the switch
  above.

## DEC-156
- Title: The sign-in door shows its ways in, in the open, and a passkey leads them — the «інші способи»
  sheet stops being the only place they live
- Status: **Ratified by the owner, 2026-10-02** (on #6882). The owner chose «Пересмотреть DEC-121», said of the
  passkey «Это запрос пользователей. Сделать FaceID основным», then confirmed the reading below: «Все верно,
  FaceId нужно сделать основным», the labelling («Ок»), and Telegram/Facebook at the same weight as Google
  («Наравне»). The shape is the drafter's; the ruling is the owner's.
- Priority: P2
- Owner: Danylo (instruction 2026-10-02, on #6882); drafted by QA
- Amends: DEC-121 (reserve authenticators live behind a sheet), DEC-152 ruling 1 (Telegram is a sheet
  row), DEC-130 ruling 1 (the passkey row is first *in the sheet*).
- Does not touch: DEC-116 (the phone number is the account key and the only thing that mints it),
  DEC-117/120 (a channel proves a number), DEC-130 ruling 3 (**B stays rejected** — the door never
  launches the ceremony by itself) and ruling 4 (the typed number stays reachable on every device).
- Related: #6882 (the complaints), #5325, #5619/#5992 (PasskeyPrompt), DEC-155
- Context: four user complaints on the door — the buttons are hard to find, an account made through email
  or another channel cannot get in by typing a number, nobody understands how to set up a passkey, and a
  passkey is named the preferred way in. DEC-121's door is one field with every other way behind a 2×2-grid
  key labelled «Інші способи»; that reads as settings, not as a way in.
- Decision (as understood):
  1. **The ways in are on the door, not behind a key.** Under the number field, after a one-line prompt,
     the door lists the reserve authenticators as flat rows (lines, not boxes — §0): passkey, email,
     Telegram, Google, Facebook. Every row is an explicit tap. The dock keeps its confirm key; the
     «Інші способи» key and the sheet's list state are removed. The sheet survives only as the detail for
     the email row (its two fields). It has no dock «Закрити» (§4d): swipe, scrim, Escape.
  2. **The passkey row leads, and is the primary one.** First in the list, in the take colour and at a
     heavier weight than the rows under it, labelled by what the person will do: «Face ID» where the
     device is Apple's, «Відбиток або PIN» elsewhere — both are the same WebAuthn ceremony. Still `hidden`
     until `passkey.js` finds WebAuthn (a row that opens nothing is worse than no row). **This is DEC-130
     shape A made louder, not shape B**: a tap launches it, nothing does on load or on focus.
  3. **A line under the number field says who it is for:** «Реєструвалися через email, Google чи Telegram?
     Скористайтеся способами нижче.» The number door cannot sign such a person in — DEC-116, the number is
     the key and these accounts do not carry it — and until now the only thing that told them so was the
     refusal after they had typed and waited for a code.
  4. **Setting a passkey up is still not on the door** (an anonymous door has no account to bind it to).
     Under the passkey row, one line says where it happens: «Ще немає? Налаштуєте після входу — у
     Безпеці.» It is hidden with the row. PasskeyPrompt (#5619) stays the offer on the first screen after
     sign-in.
- Consequences: `SignInPage.razor` renders the list inline and drops the sheet key and list; the sheet
  closes by swipe, scrim and Escape (§4d) with no dock key of its own — the «інші способи» key was the one
  dock key §4d allowed a sign-in sheet, and it is gone with the list; resx gains the prompt, the two passkey labels and
  the two hints (uk + en); `AuthMethodChooserGuardTests`, `SheetCloseContractGuardTests` and the door's
  component tests move with it. `docs/ui/pages/account/sign-in/spec.md` and `mockup.html` change first,
  in the same PR.
- Risks if Accepted as read: a longer door on a 390px screen with the dock pinned over it (the list must
  scroll clear of the dock — the AccountLayout scroll reserve already covers a taller card); five rows
  where there was one key is a louder door, which is the point and also the cost.
- Resolved: Telegram and Facebook sit on the door at the same weight as Google (no fold); «Face ID» on Apple
  and «Відбиток або PIN» elsewhere is the labelling.

## DEC-157
- Title: The sign-in door has ONE key, «Вхід», that opens the highest-priority gate — no prompt line, no passkey row
- Status: **Drafted 2026-10-02 (#6900)** from the owner's instructions on that date, including «нужно максимально
  упростить вход пользователям» in answer to the question whether the key should start the passkey ceremony on
  every WebAuthn device or only where this browser has used one — the owner chose every device.
- Priority: P2
- Owner: Danylo (instruction 2026-10-02)
- Amends: DEC-156 rulings 2 (the lead passkey row) and 3 (the «Реєструвалися через…» prompt), and the
  dock-label naming of DEC-122/DEC-152 (the key named its channel: «SMS» / «Telegram»).
- Narrows DEC-130 ruling 3: the door still never launches the ceremony on load or focus, but a TAP on the
  one «Вхід» key now launches it first on every WebAuthn device (DEC-130 rejected this as shape B, for
  stranding a person with no passkey in a modal; the owner accepts that cost).
- Does not touch: DEC-116/117/120 (the number is the key; a channel proves it), DEC-130 ruling 4 (the typed number stays reachable), DEC-152
  (SMS-primary, Telegram fallback), the rest of DEC-156 (alternative providers are rows on the door).
- Context: with DEC-156 the door grew a prompt, a lead passkey row, a hint and four provider rows, plus a dock
  key that named a channel. The owner's reading: the bottom of the door should be one «Вхід» that goes where
  the person can actually go, with the other identity providers underneath.
- Decision (as understood):
  1. The prompt line and the lead passkey row (with its hint and the Face ID / fingerprint labels) are removed.
  2. The dock keeps one key, labelled «Вхід» whatever the channel. Its branch: the passkey ceremony wherever
     WebAuthn exists and nothing has been typed in the number field this visit; otherwise the phone number
     (SMS, Telegram where SMS is not configured). A cancelled or refused ceremony sends nothing — it focuses the
     number field and the next press is the phone path. After the code is confirmed, `PasskeyPrompt` (#5619)
     offers to add a passkey, so the next sign-in is one tap. No server question is asked to decide this, so
     the door leaks nothing about accounts (#5249).
  3. Alternative identity providers (email, Telegram where not the key's own branch, Google, Facebook) stay as
     rows below.
- Consequences: `SignInPage.razor` / `.css`, `passkey.js`, resx (uk + en) lose the prompt/lead/hint/label keys
  and gain nothing new (`Common.SignIn` already exists); `SignInDoorChannelsTests`, `AuthProviderButtonsTests`
  and `AuthMethodChooserGuardTests` are rewritten; spec + mockup change in the same PR.
- Risks if Accepted as read: a person with no passkey sees an OS dialog on the first tap (one cancel, then the
  number field is focused); on some browsers the dialog offers «use another device» / QR, which is noise for them.

## DEC-158
- Title: Auth submit is an ordinary in-flow button under the last field — the fixed AuthDock pill stops being the sign-in page's confirm key
- Status: **Ratified 2026-10-02 (#6913)** — drafted from the owner's instructions on that date and confirmed by the owner in chat the same day: users could not find «Вхід»
  and on mobile it hid under the on-screen keyboard (iOS and desktop browsers); «давай все адаптировать»,
  the name «можно объединить», «Телеграм лучше не задействовать».
- Priority: P2
- Owner: Danylo (instruction 2026-10-02)
- Amends: the «dock has ONE key» placement of DEC-121/152/156/157 and component-canon §4 as applied to
  `/account/sign-in`. The MEANING of the key (DEC-157: one «Вхід», passkey first, else the phone path) is unchanged.
- Does not touch: DEC-116/117/120 (the number is the key), DEC-130, DEC-152, the rows of alternative providers (DEC-156).
- Context: the only submit was a `position: fixed` pill with an 11px label, separated from the field by the
  whole ways-in list, so it read as navigation chrome; its keyboard behaviour depended on a single meta flag
  (`interactive-widget=resizes-content`) that older iOS Safari ignores, so there it sat under the keyboard.
  Reference practice (web.dev sign-in form guidance) is the button directly under the last field, ≥48px,
  not obscured by the keyboard.
- Decision (as understood):
  1. On `/account/sign-in` the confirm control is a full-column-width, ≥48px, `--take` button IN the form
     flow directly under the last field: the number on the door, the code on the code step, the password in
     the email sheet. The ways in follow it. Enter still submits (`enterkeyhint="go"`; the code field says `done`).
  2. The page no longer renders an `AuthDock`; the sheet-time dock pinning, the dock's scroll reserve and the
     fixed consent caption are gone with it — the caption is in flow after the content.
  3. Direction for the rest of the funnel (not in this slice): the same button replaces the dock on forgot,
     reset, complete-phone-signup and secure-your-account; the name gate merges into the code step; the
     confirm-password field and the Telegram `secure-your-account` password screen leave the registration path.
  4. The code step submits on the sixth digit (growth from <6 to 6 only, locked after the first submit), so the
     attempt counter (5) is spent exactly as by a manual submit. Landed in #6913 slice 2c.
     Each lands as its own PR with its own spec change; this DEC records the direction.
     **Slice 2 (same issue) shipped ruling 3's key and confirm-password halves:** forgot, reset, complete-phone-signup,
     complete-facebook-signup and secure-your-account use the shared `AuthSubmit`; reset and secure-your-account ask
     for the new password once (the handlers skip the comparison when no confirmation is posted). **Not shipped, and
     why:** merging the name into the door's code step — the door cannot tell a new number from a known one (#5249), so
     a name field there would have to appear for everyone; and the Telegram path's `secure-your-account` screen itself
     stays (only its second password field went). Both are open questions for the owner.
- Consequences: `SignInPage.razor` / `.css`, `AccountLayout.razor.css` (reserve), spec + mockup change in the
  same PR; tests that located the dock key by `.adk-confirm` are updated to the new button.
- Risks if Accepted as read: the sign-in page no longer matches the nav-dock's visual language; the other
  auth pages keep the dock until their own slices land, so the funnel is briefly mixed.

## DEC-159
- Title: The Telegram registration no longer lands on «secure your account» — the screen and route are retired
- Status: **Ratified 2026-10-02 (#6913)** — the owner answered «да, убери» to the question whether to drop the
  Telegram path's `secure-your-account` screen, and confirmed it means that screen only, not Telegram as a way in.
- Priority: P3
- Owner: Danylo (instruction 2026-10-02)
- Amends: #5138 (the nudge that followed a Telegram registration); the Telegram branch of #6673's intent routing.
- Does not touch: Telegram as a sign-in / registration channel (DEC-117/122/152), the number as the account key and its
  recovery (DEC-116/120), the Security settings' password / Google / Meta rows.
- Decision: after a Telegram registration the completion endpoint redirects to the first screen of the door's intent
  (`teach` → `/activate`, `host` → `/onboarding/host`), else «Актуальне», exactly as the other channels do.
  `/account/secure-your-account` and `SecureYourAccountPage` are deleted; its sitemap row goes with it.
- Consequences: `TelegramSignInEndpoints.cs`, `SecureYourAccountPage.razor` (deleted), `docs/ui/sitemap.md`, the
  sign-in / telegram-signin-waiting specs, and the tests that named the screen are updated in the same PR.
- Risks if Accepted as read: a Telegram-registered account has no password / Google / Meta until the person adds one in
  Security settings; if the Telegram account is lost, the number (SMS) is the way back, as DEC-120 already provides.

## DEC-160
- Title: A nullable `PlatformActorId` naming WHOM TO NOTIFY about an `IPlatformGlobal` aggregate (a submitter
  reach-back reference) is non-ownership and rides the same guard exception mechanism as DEC-142, but is a
  distinct category from operator audit attribution — recorded under its own decision, not under DEC-142
- Status: Decided
- Priority: P2
- Owner: flowos-architecture-reviewer, architecture ruling on #6975 (this is a scope-categorization decision,
  the same authority and shape as DEC-142's ruling on #6067). Surfaced to Danylo for visibility; redirect by PR
  comment if the product owner wants a different categorization.
- Related: DEC-142 (operator audit-attribution exception — the mechanism this reuses), DEC-075 (`IPlatformGlobal`),
  DEC-115 (named-exception / ratification discipline — why this needs its own decision, not a silent allowlist
  append), DEC-137 §7 (an attributed field holds a `PlatformActorId`, never a raw phone/email/Telegram id),
  #6975 (`FeedbackSubmission.SubmittedBy`), #6977 (the notification delivery that reads and clears it)
- Context: #6975 AC2 adds `SubmittedBy: PlatformActorId?` to `FeedbackSubmission` (`IPlatformGlobal`) to record an
  authenticated submitter who explicitly opted in to be notified when their feedback is addressed. This collides
  with `PlatformGlobal_Aggregates_MustNotCarry_AnActorId` exactly as `ResolvedBy` did, and the obvious move is to
  append it to DEC-142's `DeclaredAuditAttributionExceptions`. But DEC-142 justified its category ("audit
  attribution, not ownership") on two premises `SubmittedBy` does not satisfy: (1) DEC-142 point 3 — the field is a
  *denormalized read convenience*, because the durable record lives independently in `OperatorAuditEntry`
  (ADR-0022); `SubmittedBy` has NO independent system of record, it IS the sole record of the submitter. (2) DEC-142
  — it answers "who last ACTED on this" (an operator closing a ticket); `SubmittedBy` is a *functional
  forward-reference* ("who to tell"), semantically a reply-to/contact pointer, not a `LastModifiedBy`. Citing
  `// DEC-142` on the allowlist row would silently widen a ratified category past the reasoning that ratified it —
  the "undocumented exception behind a name" failure DEC-115 exists to prevent.
- Decision: `SubmittedBy` stays on `FeedbackSubmission` as `IPlatformGlobal` and is enforced through the SAME guard
  mechanism as DEC-142 (a named, per-member, nullable entry in
  `PlatformGlobalScopeTests.DeclaredAuditAttributionExceptions`, cited to #6975/DEC-160), because the question the
  guard exists to answer — *does carrying this make the aggregate platform-OWNED?* — is still NO:
  1. The feedback belongs to the platform as triage data. The submitter gains NO entitlement from `SubmittedBy`:
     they cannot read the row back, edit it, or delete it. No authorization or ownership check may ever key off this
     field — if one appears, the scope ruling flips and `IPlatformGlobal` becomes wrong.
  2. It is a **submitter reach-back reference**, a third legitimate reason an `IPlatformGlobal` aggregate may carry a
     nullable `PlatformActorId` (alongside operator audit attribution). The allowlist's current name
     (`DeclaredAuditAttributionExceptions`) now covers both kinds; it is kept as-is because a rename is only worth it
     once a second reach-back instance exists (e.g. `ConversionLead` growing the same opt-in). Name the category
     generically at that point, not speculatively now.
  3. Held as a `PlatformActorId`, never a raw phone/email (DEC-137 §7). #6977 resolves the delivery channel from the
     id at send time; it must NOT denormalize a raw contact string back onto the row (the aggregate's anonymous
     `Email?` is a separate, pre-existing field and stays distinct from this id-based opt-in path).
  4. Lifecycle (built in #6977, constrained here): the field is set only on explicit opt-in at capture, and cleared
     only AFTER a confirmed notification — via a domain method on the aggregate (e.g. `MarkSubmitterNotified()`),
     never an application/handler field-poke (domain decides). Clearing before confirmed delivery, or on a
     retryable failure, permanently loses the sole record of who to tell, so the clear is delivery-confirmed, not
     fire-and-forget.
  5. The id lives in exactly ONE place — the aggregate column — and is NEVER copied into a domain event payload
     (#6977 review, Tesseract/flowos-engineering on #6997). The feedback status events (`FeedbackSubmissionCaptured`,
     `…Started`, `FeedbackIssueLinked`, `…ResolvedWithoutIssue`) carry only the submission id; the submitter-facing
     outbox handlers resolve the actor from the aggregate at handle time (`GetFeedbackSubmitterActorQuery`). The
     outbox is never purged (ADR-0015 — it IS the event log; the only deleter under `BuildingBlocks` is
     `PersonalDataEraser`, which does not touch it), so a copy in a payload would outlive `MarkSubmitterNotified()`'s
     clear forever and make minimisation true of one table and false of the other. A re-fetch per notification is the
     accepted cost; it also makes the aggregate state (not the event) the idempotency source — a late redelivery of a
     status event after the id is cleared resolves no actor and self-suppresses. Consequence, accepted: the NON-terminal
     status notes (received / in-progress / issue-created) are best-effort — if one fails transiently (the outbox
     retries the whole row) while the terminal `…ResolvedWithoutIssue` succeeds in the same batch and clears the id,
     the retried earlier note self-suppresses. The terminal "reviewed" note is never the lost one (it is what causes
     the clear), these notes are `Operational`/`Normal` with no deadline, and a dropped "in progress" for an item
     resolved moments later is moot — strictly preferable to persisting a clearable id in the never-purged log.
  6. Known, pre-existing, not addressed here: the public feedback POST has `DisableAntiforgery`, so a cross-site POST
     from a signed-in browser could attach that person's actor to attacker-written feedback (they would then receive
     in-app notes about it). Negligible impact and the same posture the form had before the opt-in; recorded for
     visibility, out of scope for #6977.
- Impacted Docs: `tests/Architecture/FlowOS.Tests.Architecture/Platform/PlatformGlobalScopeTests.cs` (new allowlist
  row), `src/Modules/Platform/FlowOS.Modules.Platform.Domain/Feedback/FeedbackSubmission.cs`,
  `src/Modules/Platform/FlowOS.Modules.Platform.Domain/Feedback/FeedbackSubmissionEvents.cs`,
  `src/Modules/Platform/FlowOS.Modules.Platform.Application/Feedback/GetFeedbackSubmitterActorQuery.cs`,
  `docs/ui/pages/me/feedback/spec.md`, `docs/domain/decision-log.md`.
- Next Action: #6977 implemented the opt-in set path, the delivery, and the delivery-confirmed
  `MarkSubmitterNotified()` clear, with the reach-back id resolved from the aggregate (point 5), never the event.

## DEC-161
- Title: App events reach the team chat through an observability-side alert rule over a structured log line
  (option d), not an app→daemon integration or an outbox read API — first signal: feedback captured → #ops-attention
- Status: **Route (d) RATIFIED BY THE OWNER 2026-10-05.** The owner (Danylo) confirmed route (d) in the Slack
  `#ops-attention` topic, verbatim: **"подтверждаю канал Д"** (≈ "I confirm channel Д", 2026-10-05 14:58 Europe/Kyiv =
  11:58 UTC), and re-confirmed the reading directly to QA in session. This clears **Open condition 1**. Two things it
  does NOT do: (i) the owner named the ROUTE ("канал Д" = option Д/d), not the specific Slack channel — **#ops-attention
  remains the team's proposed channel**, not owner-named; (ii) prod **conditions 2 and 3 below stay OPEN** — the route is
  decided, its prod delivery path is not yet verified.
  - History: the owner's original instruction (chat) was ONLY the requirement — "at minimum a notification must arrive
    when feedback comes in". Option **(d)**, the channel, and the Grafana/Loki route were proposed by the team (drafted
    by Tesseract in the #6990 comment, posted through the shared owner GitHub account — that author field is every
    agent's, not the owner's own words, `AGENTS.md` → *Picking up work*) and recorded by QA; the entry was corrected
    from a mis-stated "owner-ratified" to team-accepted before THIS genuine owner confirmation arrived in Slack (whose
    author identity, unlike the shared GitHub account, is the owner's own — so it ratifies where the comment could not).
- Priority: P2 (raised from P3 in the same #6990 comment).
- Owner: Danylo — gave the requirement 2026-10-05 on #6990 and confirmed route (d) in Slack the same day.
  Redirect by PR comment on #6990 if a different option is wanted.
- Related: #6964 (epic — short-cycle delivery), #6970 (the finding that the app has no Slack/daemon path today; its
  v1 ships the release topic only), #6977/DEC-160 (the submitter-facing opt-in notification — a DIFFERENT recipient,
  the submitter, on a different channel, in-app; this decision is the TEAM signal and must not be conflated with it),
  ADR-0015 (domain events / transactional outbox as the event backbone), ADR-0002 (Slack replaced Telegram),
  `docs/architecture/domain-event-outbox.md`, flowos-ops#2114 (the Grafana→Slack contact point)
- Context: today a feedback submission's entire path is — capture emits `FeedbackSubmissionCaptured`
  (`src/Modules/Platform/FlowOS.Modules.Platform.Domain/Feedback/FeedbackSubmission.cs`, `Capture()`), the universal
  `DomainEventOutboxInterceptor` drains it to the outbox, and `FeedbackSubmissionNotificationHandler`
  (`src/Web/FlowOS.Web/Platform/FeedbackSubmissionNotificationHandler.cs`, an `IOutboxEventHandler`) hands it to
  `PlatformAdminAlerter`, which enqueues Email + InApp `NotificationRequest`s to the platform-admin role roster
  (`IdentityPlatformAdminResolver` — DB role membership, PlatformOwner + PlatformAdmin). Verified against the code:
  there is NO Slack client, daemon webhook, or outbox read-API anywhere in `src/` (the app's only outbound
  HttpClients are Meta / Monobank / LiqPay / Google / TurboSMS / IndexNow / geo — none post app events to chat); and
  there is NO structured log line on capture (the handler only `LogWarning`s when no admin was reached;
  `SubmitFeedbackHandler` has no logger). The app ships logs to Loki only indirectly, via the OTLP collector, and
  only in prod (where `Observability:OtlpEndpoint` is set); Grafana→Slack is configured only in flowos-ops and today
  targets **#ops-incidents** only. Options considered: (a) daemon reads outbox events via a read API; (b) app POSTs
  to a daemon endpoint (new integration + secret); (c) leave app events in email; (d) app logs a structured line on
  capture and a Grafana/Loki alert rule posts it to chat.
- Decision: adopt **(d)** for the capture signal.
  1. The capture signal is a structured Information log line emitted when a feedback submission is DURABLY captured —
     on the committed `FeedbackSubmissionCaptured` event (the outbox-handler seam, post-commit), not in the pre-commit
     command path — carrying a stable, Loki-queryable event property and the submission id. A Grafana/Loki alert rule
     matches that line and routes it to an **#ops-attention** Slack contact point (attention-class, not an incident).
  2. This is the only option consistent with the ALREADY-RATIFIED architecture: `domain-event-outbox.md` line 84
     states "The application itself does not post to the team chat; routing the log line or the counter … is an alert
     rule on the observability side." Option (d) adds no new coupling and reuses the working Grafana→Slack mechanism
     (flowos-ops#2114, ADR-0002).
  3. Reject (a): no outbox read-API exists and none is warranted — the outbox is an INTERNAL in-process delivery
     mechanism (ADR-0015); exposing it to an external reader (the daemon) builds new coupling to react to one signal.
     Reject (b): a new app→daemon outbound integration adds a secret and an attack surface for a one-line signal.
     Reject (c): email-only keeps the signal off the team chat, which is the whole subject of #6990; it does not meet
     the owner's "a notification must arrive" requirement read in that context.
  4. Channel: **#ops-attention**. The existing Slack contact point targets #ops-incidents only, so the ops side adds
     an #ops-attention contact point (its own channel-id secret) OR routes through the daemon-webhook contact point so
     the daemon's topic map places it (preferred — keeps channel ids out of Grafana config).
  5. Scope: MINIMUM signal first ("feedback captured"), per the owner's "at minimum" framing; richer lines (triaged /
     resolved) are later increments proposed by the team. The submitter-facing notification is owned by #6977/DEC-160 —
     a different recipient and channel; this decision does not touch it.
  6. Environment: the Loki/Grafana path runs in PROD (OTLP collector → Loki). Staging points at the Aspire dashboard,
     so the chat signal is a prod capability. The verification items are ops-side (the line is queryable in Loki; the
     rule + #ops-attention contact point exist) and are folded into flowos-ops#2255 — see Open conditions.
- Open conditions:
  1. ~~**Owner confirms route (d)**~~ — **CLEARED 2026-10-05** by the owner's Slack confirmation "подтверждаю канал Д"
     (see Status). The owner confirmed the ROUTE (option d); the **#ops-attention** channel itself stays a team proposal
     he did not name, so if the channel is ever questioned it is the team's call to defend, not an owner ruling.
  2. **OPEN — Prod: the observability path exists and is queryable** (flowos-ops#2255): the capture log line is queryable
     in Loki, the Grafana/Loki alert rule is provisioned, and the **#ops-attention** contact point exists. Unverified
     from a read-only host.
  3. **OPEN — Prod: the platform-admin roster is non-empty** so the existing Email/InApp admin path reaches someone at
     all (the pre-existing gap in *Risks*, below). Unverified from a read-only host; raised for the owner, not fixed here.
- Impacted Docs: `docs/domain/decision-log.md` (this entry).
- Next Action: two implementation tasks filed — **FlowOS#6995** (structured capture log line, child of #6964) and
  **flowos-ops#2255** (Grafana/Loki rule → #ops-attention). #6995 lands first; #2255 is blocked on it (no stable
  property, nothing to match).
- Risks if Accepted as read: a log-driven signal is best-effort — where `Observability:OtlpEndpoint` is unset the
  export is silently absent (`domain-event-outbox.md`, `deploy-env-reference.md`), so the signal exists only where
  Loki alerting is provisioned (prod). A separate pre-existing gap surfaced during this decision and flagged to the
  owner: the existing Email/InApp admin path reaches someone only if the platform-admin role roster is non-empty on
  prod — unverifiable from a read-only host, so raised for the owner, not fixed here. If a guaranteed,
  environment-independent delivery is later required, revisit (b).

## DEC-162
- Title: «Люди» is a viewer-seat read model composed in `FlowOS.Web` — no new aggregate, module, table or domain event
- Status: **RATIFIED BY THE OWNER 2026-10-06** (decisions 1, 2, 4–9 of the #6949 design confirmed in session; decision 3,
  studio-follower exposure, deliberately NOT decided — carried by #7024).
- Owner: Danylo
- Related: #6949, #6950, #6941 (epic), #7024, DEC-011, DEC-032, DEC-097, DEC-105, DEC-153, ADR-0014,
  `docs/architecture/domain/people-read-model-blueprint.md`
- Context: the settings epic (#6941) wants one list of people for every role. The data sits in three contexts with
  different scopes — Relationships (`IPlatformOwned`), CRM and Memberships (`ITenantOwned`) — and DEC-097 already
  rejected merging them into one aggregate.
- Decision:
  1. The list is a query-time read model composed in `FlowOS.Web` (the only node referencing all three modules), keyed
     by the viewer's seat: a Teacher, Space (Host only) and Student lens, never merged into one row. No persisted
     projection in v1 (erasure and account-merge cannot scrub a stored copy).
  2. Every row action delegates to the handler of the owning aggregate; the list never mutates acts, edges or CRM rows.
     Three distinct blocks stay distinct: block follower, block client, close channel.
  3. `FollowBlock` and DEC-097 are unchanged; «Канал вчителя» is a student-side surface. Placement: a `people` category
     in the role sections; the Host feed cell «Клієнти» (#2540) stays a feed.
  4. A studio cannot block a follower, so the Space «Підписники» filter is read-only; whether the Host sees follower
     identities is open and carried by #7024 (count only until then).
- Open conditions: #7024 (studio-follower exposure).

## DEC-163
- Title: Online classes — a `ClassFormat` and a `MeetingLink` on `ScheduleSlot`; the link is revealed only to confirmed participants and the host, never travels in an event, and is Pro-gated at creation only
- Status: **RATIFIED BY THE OWNER 2026-10-06** — the owner answered "ок" in session to the design report with every recommended default; no point was changed. Slice 1 (domain + persistence) implements it; later slices are listed in *Next Action*.
- Superseded: **Superseded in part by DEC-233 (D17-O5):** item 9 — entering the class through FlowOS is a presence evidence of the kind «self-attested»; opening a link outside FlowOS still creates none. The −30 min window of item 3 stays (DEC-232 item 5).
- Superseded: **Superseded in part by DEC-222 (D16-M8):** item 5 (the Pro gate on creating an online class) and item 6 (what lapses) — online is by quota (4 a month without Pro); the link, its visibility, capacity, repair and attendance stand.
- Owner: Danylo
- Related: #6978, #6941 (epic), #6957 (settings defaults, UI), #5443 (on-demand / recorded / 1:1 — out of scope), #6960 (pricing copy), DEC-094, DEC-099, DEC-107, DEC-109, DEC-115, ADR-0014, ADR-0015
- Context: Scheduling had no notion of an online class — the only "Online" was a display-string fallback for a slot with no hall and no address. The class needs a venue that is a link, which only the host and the people who booked may see.
- Decision:
  1. **Model.** `ScheduleSlot` gains `Format` (`ClassFormat`: `InPerson = 0`, `Online = 1`) and `MeetingLink?`. Format is orthogonal to `ScheduleEventType`. It is **fixed at creation** (INV-SCH-011): a host cancels and recreates. An online class has no hall, no typed address and no GPS point (INV-SCH-010) — the link is the venue; `TenantId` may stay set (DEC-109). Hybrid classes are out of scope.
  2. **Link validity.** https only; no credentials in the URL; default port only; the host must be a DNS name — every IP literal, single-label host, `localhost` and `*.local|*.internal|*.lan|*.intranet|*.home.arpa` is refused; at most 2048 characters. No provider allowlist (self-hosted Jitsi and regional tools must work). **FlowOS never fetches, unfurls, previews or HEAD-checks the link** — the domain cannot resolve DNS, so a public hostname that resolves to a private address is not caught, and that is acceptable only while nothing server-side opens the link.
  3. **Who sees it, and when.** Only a confirmed participant (Booking's fact, composed in `FlowOS.Web` through a per-operation scope — ADR-0014) and the host/instructor. A participant sees it from 30 minutes before the start until 2 hours after the end (`ScheduleSlot.MeetingLinkUnlockLead` / `MeetingLinkGrace`); the host reads it through the edit read with no window. Cancelling a booking revokes access immediately, because the read checks current booking state.
  4. **It never travels.** Not in any event (`SlotMeetingLinkChanged` carries no link), not in `ScheduleSlotDto`, not in the public/iCal feed, not in Google Calendar, Telegram, a sitemap, a reminder (a reminder says "online" and deep-links into FlowOS), or a log line. Events carry `Format` only.
  5. **Pro gate.** The subject is the slot's OWNER, never the caller: `SlotOwner.Studio` → the studio's Pro, `SlotOwner.Practitioner` → the practitioner's Pro (DEC-094 rules 3/7). It lives in the Application handler, first guard, with the existing `platform.pro_required` key. Gated: creating an online slot, series or recurring template, and materialising a recurring online template. Not gated: showing the link, repairing it, booking / cancelling / paying on an existing online class.
  6. **Pro lapses → stop new, honour what exists.** Existing online classes stay online and bookable, with their link and its repair; creating new ones and materialising a recurring template is refused (a template cannot silently become in-person without a hall).
  7. **Capacity** is required and host-set, with no hall bound — the real limit is the host's own room. No platform ceiling in v1.
  8. **Link repair** (`SetMeetingLink`) is allowed until the class ENDS (not until it starts — INV-SCH-012), because a dead room mid-class must be fixable and no other aggregate points at the link.
  9. **Attendance** is unchanged: the host marks presence or the participant self-attests. Opening the link never creates presence evidence.
  10. **Defaults.** No default format/link in the settings in v1 (per-class link only); a default is a later slice and needs its own scope decision (a new `SlotOwner`-keyed aggregate would be marker-less and need a row in `AGENTS.md`, DEC-115) — scope proposed in DEC-165.
  11. **Error keys** use the `schedule.` prefix of `ScheduleSlot`, not `scheduling.`.
- Persistence: `format` (string, default `InPerson`) and `meeting_link` (nullable, 2048) on `scheduling.schedule_slots`, with two CHECK constraints mirroring INV-SCH-008/009/010. The outbox serialises `ClassFormat` by ORDINAL, so the numbers are explicit and append-only.
- Next Action: slices 3 (create/update handlers with the Pro gate, link repair) and 4 (join-link query, Web authorisation client, «Приєднатись») are shipped; the create form's «Формат» segment and link field (`/admin/schedule/new`) ship with #6978's form slice; slice 5 shipped for **series** (`CreateSlotSeries` carries `Format` + `MeetingLink`; the recurring *template* is deferred — no screen creates one and it has no format column); slice 6a shipped (feed/discovery rows no longer advertise the studio's city for an online class; the venue-less booking page says «Онлайн» instead of dropping the place row); slice 6b shipped for the participant **reminder** (it appends «· онлайн» to the time; no place, no link). Booking-confirmed and cancellation notices already say «онлайн» through `Notifications.Where.Online`. The Telegram **announcement** (new-class / new-series) now says online too. Slice 6 shipped for the public iCal feed (it says Online by the class's format; no link). The venue-less create page (`/practitioner/events/new`) now has the «Формат» segment and room link, so an independent practitioner can create an online class and the teacher's default row (#6957) is unblocked. Slice 7 shipped (the teacher's default row and pre-fill, DEC-165 (d)). Slice 8 needs no code: Pro lapse is already honoured (existing online classes stay bookable and repairable; only creation is refused), and the pricing copy is #6960's, which holds the change list. Slice 5b shipped (the recurring *template* `RecurringSchedule` carries `Format` + `MeetingLink`; `hall_id` is nullable with CHECKs `ck_recurring_schedules_online_link` / `_online_hall`; create and materialise are both Pro-gated on the template's owner, and a lapsed Pro materialises nothing; no screen creates a template yet, so only the handlers and the demo seed reach it). Nothing remains of #6978's slices. Each regenerates the Scheduling class diagram.
- Risks if Accepted as read: a hand-pasted link in `Description` reaches the public iCal feed (host responsibility, accepted); `ParticipantReminderSweeper` skips tenant-less slots, so an independent practitioner's online class gets no reminders — a pre-existing gap the online format inherits, not fixed here.

## DEC-164
- Title: PracticeQualities (saturation/glow derived from the trust ledger) is removed, not wired to the aura
- Status: **RATIFIED BY THE OWNER 2026-10-07** — chosen in session between "remove the domain" and "wire it as is"; the recommendation was remove.
- Owner: Danylo
- Related: #6947, #6946, #6941 (epic), DEC-050, DEC-077, RES-007, `trust-ledger-blueprint.md` §6 invariant 3
- Context: #6946 removed the only consumer of `GetPracticeQualitiesQuery` (the «Практика» settings category). #6947 asked whether to wire `Saturation`/`Glow` into the aura fill or drop the domain. DEC-077 had already moved the aura's mastery source to the persisted `DisciplineMastery` aggregate (live: `OccurrenceSealedMasteryHandler`, `ProfileHeroClient`), and had measured DEC-050's ledger-derived mechanism as data-dead in production: the one real producer of discipline-tagged acts omits `DisciplineName`, so the deriver returned nothing for any real user.
- Decision: delete `PracticeQualitiesDeriver`, `DisciplineQuality`, `GetPracticeQualitiesQuery`/handler/DTOs, `PracticeQualitiesViewModel`, `IPractitionerClient.GetPracticeQualitiesAsync`, the `/practice-qualities` endpoint, the `Profile.PracticeQualities*` resources and their tests. The aura keeps reading `DisciplineMastery` (DEC-077) and `ProfileHeroDto.AuraWeights`. Wiring it would have needed a background append to the ledger (invariant 3) or merged mastery into trust (RES-007) — both already rejected in DEC-077.
- Not changed: the saturation/glow channels as product intent (`docs/product/discipline-taxonomy.md`) and the open formula question there; DEC-050 stays as history.
- Next Action: none. A later slice that wants a trust-driven saturation channel must start from a discipline-tagged human producer and its own decision.

## DEC-165
- Title: Default class format and meeting link in settings — two nullable columns on the aggregates that already hold the cancellation window, not a new aggregate
- Status: **RATIFIED BY THE OWNER 2026-10-07** — "так, як написано" to items 1–7, plus one amendment (item 2: where the validation lives). Slice (a), the domain and persistence, is built under #6957.
- Owner: Danylo
- Related: #6957 (settings, UI), #6978, #6941 (epic), DEC-163, DEC-094, DEC-115, DEC-119, #6311
- Context: DEC-163 shipped per-class format and link and deferred a settings default. The settings tree already has «Заняття» for the teacher (`teacher-bookings`) and the space (`space-bookings`), each holding that owner's cancellation window — the teacher's on `PractitionerProfile`, the studio's on `Tenant`. A default is a preference of the same owner, read when the create form opens.
- Decision (proposed):
  1. **Storage.** `DefaultClassFormat` (`ClassFormat?`) and `DefaultMeetingLink` (nullable string) as columns on `PractitionerProfile` (person) and `Tenant` (studio) — the two aggregates that already carry the window. **No new aggregate**, so no marker-less row in `AGENTS.md` and no DEC-115 entry; each keeps the scope marker it has. Persisted format is a string, as on `ScheduleSlot`.
  2. **Validation is the slot's.** `MeetingLink` and `ClassFormat` move from `Scheduling.Domain` to `BuildingBlocks.Domain.Online` (owner 2026-10-07: Practitioner and Platform cannot reference Scheduling, and a Web-side check would let a direct aggregate call skip it); behaviour and error keys (`schedule.meeting_link_*`) are unchanged. The link goes through the same `MeetingLink` value-object rules as DEC-163 item 2 (https, no credentials, DNS host, 2048). A default link without a default format of Online is allowed (a saved room) but is only ever offered, never applied silently.
  3. **A default is a pre-fill, not a rule.** The create form (`/admin/schedule/new`, series included) opens with the format and link filled from the owner's default; the host can change both per class. Creating a class copies the values onto the slot — later edits of the default never touch existing slots (format is fixed at creation, INV-SCH-011; a link is repaired per class, INV-SCH-012).
  4. **Subject of the default is the slot's OWNER** (DEC-163 item 5): a venue-less teacher class reads the teacher's default; a studio class reads the studio's. A teacher teaching inside a studio does not inherit the studio's link.
  5. **Pro gate.** Same as creation (DEC-163 item 5): setting an Online default or a default link needs the owner's Pro, with `platform.pro_required`. Reading, clearing and `InPerson` stay open. On lapse (DEC-163 item 6) the stored default stays but the form stops pre-filling Online, and new online creation is refused as today.
  6. **Never travels.** The default link is a secret of the same class as the slot link: not in any event (a change raises one carrying neither value), DTO of a public surface, feed, sitemap, log or audit payload. It is read only by its owner's settings read and the create form.
  7. **Surface.** A block under «Заняття» in both role sections (`BookingSettingsBody`, `SpaceBookingSettingsBody`): a «Формат за замовчуванням» segment and a link `FlowLineField`, instant-apply like the window row; locked-with-explanation without Pro, never hidden. Canon: page-canon §5a; spec-first — the two component specs and a mockup change before any code.
  8. **Out of scope.** Per-discipline or per-hall defaults, hybrid classes, provider integrations (Zoom/Meet generation), on-demand/recorded/1:1 (#5443).
- Next Action: (a) domain + persistence + migration shipped under #6957 (`SetDefaultClassFormat` / `SetDefaultMeetingLink` on `PractitionerProfile` and `Tenant`, no event); (b) shipped under #6957 (`SetPractitionerClassDefaultsHandler` / `SetTenantClassDefaultsHandler` with the Pro gate on a change INTO an Online format or a link, and the Web `IClassDefaultsClient`; `ClassDefaults` is on the `MeetingLinkLeakGuardTests` allowlist as a deliberate owner-only reader); (c) shipped for the STUDIO under #6957 (two rows in «Простір → Заняття» and the pre-fill of `/admin/schedule/new`; Pro is asked at the write, with an upgrade link, not pre-checked). (d) shipped under #6978 for the TEACHER (the two rows in «Викладач → Заняття» and the pre-fill of `/practitioner/events/new`, once the venue-less online create existed). Remaining: a default per discipline or space (item 8).
- Risks if Accepted as read: a stored default link outlives a lapsed Pro and a changed room — only the pre-fill is stale, never a slot; `Tenant` gains a column whose only reader is the schedule form, so the Platform module owns a preference the Scheduling module consumes — it crosses through a Web-composed client (ADR-0014), not a module reference.

## DEC-166
- Title: A studio's Host sees the identities of its followers in «Люди» — name and avatar only, paged, read-only
- Status: **RATIFIED BY THE OWNER 2026-10-07** — chosen in session between «yes, minimal», «count only» and «yes, active only»; the recommendation was «yes, minimal».
- Owner: Danylo
- Related: #7024, #6949, #6950, #6941 (epic), DEC-105, DEC-162, DEC-032, DEC-097, RES-009, ADR-0016
- Context: DEC-162 left question 3 of the «Люди» blueprint open: whether the Space «Підписники» filter shows who follows the studio, or only how many. The count (`CountStudioFollowersAsync`) shipped; the reverse of `GetFollowedStudiosAsync` did not exist. DEC-105 already defined the studio's audience as the `FollowEdge` set with `FollowedRef.ForStudio(tenantId)`, the same aggregate and consent path as a teacher's followers, whose identities the teacher already sees.
- Decision:
  1. **Yes.** The Host of a studio sees the platform actors who follow it, in «Люди» → Простір → «Підписники». It is the same exposure a teacher already has over their own followers; DEC-105 made the two audiences symmetric, and this is the read side of that symmetry.
  2. **Fields: display name and avatar of the public profile, nothing else.** No contact data (phone, email, Telegram), no booking or attendance history, no other studios the person follows. A follower's contact is disclosed only through the existing consent controls, never by following.
  3. **Anti-capture (DEC-032, RES-009).** Seeing a follower does not create or link a CRM `Client`: binding a platform identity to a tenant-local record stays the person's own act (self-booking or claim). The Space «Клієнти» filter does not merge in followers, and no export of the list is offered.
  4. **Read-only.** A studio has no will and cannot block (DEC-162 item 4); the filter carries no row action. The follower severs their own edge, and the row disappears.
  5. **Query.** A new `GetFollowersOfStudioAsync(TenantId, page, pageSize)` on `IEdgeRepository` with a handler, returning the page of `PlatformActorId` in follow-date order plus the total; the Web layer resolves names and avatars through a per-operation scope (ADR-0014). Tenant is taken from the active studio claim and never from the request. Pagination is mandatory — there is no unbounded form.
  6. **Visibility to the follower.** Following a studio states, at the follow action, that the studio sees the followers' names. A person who follows before this ships is covered by the same rule, because the audience was always defined as visible to the studio (DEC-105) — the copy is the part that is new.
- Not decided here: a «guest at» badge, notification fan-out to the audience (DEC-105's open questions), and any filter by activity (rejected as an option: it would need its own definition of «active»).
- Impacted Docs: `docs/architecture/domain/people-read-model-blueprint.md` (table row, ruling 3, question 3, status line); the settings spec when #6950 builds the filter.
- Risks if Accepted as read: a follower who did not expect to be named sees a studio acting on that — mitigated by item 6, not eliminated; the identity list is a new read path on a platform edge keyed by a tenant, so a tenant-scoping defect would leak another studio's audience — the handler needs a tenant-isolation test.
- Next Action: implement `GetFollowersOfStudioAsync` + handler + tests, then the Space «Підписники» rows under #6950; add the follow-time copy.

## DEC-167
- Title: Person-level Messenger binding lives on a FlowOS-operated platform Page — a platform-owned binding, with the Page itself as configuration plus a secret, beside (not replacing) the studio-Page binding
- Status: **RATIFIED BY THE OWNER 2026-10-07** — «ратифицирую. лучше секретом»: the decision below, with item 2 taken as **configuration + a secret**, not an aggregate. Earlier in the same session the owner had decided the product shape (person-level, no studio, Facebook and Instagram independent, #7117) and answered: the platform Page exists, the studio flow is hidden not deleted, «помилка» covers both a terminal send failure and an unhealthy Page, status persisted as a string.
- Owner: Danylo
- Related: #7121, #7117, #3680, #3858, DEC-101, DEC-011, DEC-065, DEC-064, DEC-075, ADR-0005, ADR-0014, `docs/architecture/messenger-identity-binding.md`
- Context: the studio-Page binding (#3858) needs a specific studio Page and the person must message it first. A PSID/IGSID is valid only for sends from the Page that received the first message, so a binding with no studio can only exist against a platform-operated Page. This is the shape DEC-101 recorded for the Telegram bot.
- Decision:
  1. `PlatformMessengerBinding` is `IPlatformOwned` (`PlatformActorId`, no `TenantId`); the link code and the binding are one aggregate. Status is persisted as a **string**: `Pending`, `Active`, `Revoked`, `Failed`.
  2. **The platform Page / IG account is configuration plus a secret** (`PlatformMessengerOptions`: page id, IG account id and username, page access token), with health read by a health check — the shape the platform Telegram bot already has (`PlatformTelegramBotOptions`, `PlatformTelegramWebhookHealthCheck`). **Not an aggregate**: a credential-holding `IPlatformGlobal` aggregate has no precedent (every existing one is a non-secret), and it was weighed and declined. So there is no platform-global type, no `IPlatformGlobal` exception, no Page events, and no use of the tenant-keyed `ICredentialEncryptionService` (no sentinel `TenantId`, no new purpose); the secret arrives through the same configuration/sops path as the Telegram bot's.
  3. `MessengerIdentityBinding`, `MessengerLinkCode`, `MessengerPageConnection` are not migrated or re-keyed; studio bindings stay valid. Where a person has both, the platform binding is the delivery target and the studio flow is hidden from settings.
  4. One active binding per `(ActorId, Surface)`; Facebook and Instagram are independent. A revoked person is re-activated only by a fresh code.
  5. No `AGENTS.md` register row: the one new aggregate carries a scope marker (`IPlatformOwned`).
- Not decided here: which Meta message tag (if any) covers out-of-window booking notifications from the platform Page — an App Review question; an auto-reply to a code-less inbound message.
- Impacted Docs: `docs/architecture/messenger-identity-binding.md`; `docs/ui/components/NotificationsSettingsBody/spec.md` after #7117 merges.
- Risks if Accepted as read: studio notifications leave under FlowOS's identity rather than the studio's; the whole path is gated on Meta App Review, not granted; one platform secret is a single point of failure for every person-level binding, and rotating it needs a redeploy/config reload rather than an operator action.
- Next Action: domain slice, webhook processor, delivery, and — after #7117 — the UI.

## DEC-168
- Title: The recurring-schedule template (`RecurringSchedule`) is retired — a recurring class is a series of slots, and no screen is built for the template
- Status: **RATIFIED BY THE OWNER 2026-10-07** — «Прибрати шаблон», chosen in session over "build the screen" and "decision only" for #7113.
- Owner: Danylo
- Related: #7113, #6978, #7111, #6941 (epic), DEC-034, DEC-163, DEC-094
- Context: DEC-034 introduced `RecurringSchedule` as a thin template that materialises `ScheduleSlot` rows. DEC-163 slice 5b gave it `Format` and `MeetingLink`, but measured on 2026-10-07 nothing but the demo seed ever created or materialised one: no screen, no worker, no endpoint. Meanwhile `CreateSlotSeries` (the «Серія занять» block on `/admin/schedule/new`) already creates the same recurring classes as slots sharing a `RecurrenceGroupId`, with `Format`, `MeetingLink` and the Pro gate (DEC-163 slice 5). A second path to the same result, with no entry point, is dead weight that every online-class change had to be mirrored onto.
- Decision:
  1. **Remove** the `RecurringSchedule` aggregate, `RecurringScheduleId`, `RecurringSlotsMaterialised`, `CreateRecurringSchedule` and `MaterialiseRecurringSlots`, the repository and its DI registrations. DEC-034's "materialised, not virtual" stance stands: recurrence is concrete slots linked by `RecurrenceGroupId`, created by `CreateSlotSeries`.
  2. **Drop `scheduling.recurring_schedules`** (migration `DropRecurringSchedules`). No tenant-facing path ever wrote to it, so no tenant data is expected there; the table is not read or probed on production from this change, and applying the migration there is a normal owner-gated promotion.
  3. **`DeleteStudioInstructor`** now refuses only on a referencing `ScheduleSlot` (`scheduling.instructor_delete_referenced`); there is no template left to reference an instructor.
  4. **Demo seed** creates its monthly classes through `CreateSlotSeries` (weekly, until the 35-day horizon) instead of template + materialise; every occurrence is still opened for booking.
  5. Supersedes DEC-163's slice-5b template clause; the online series path is unchanged.
- Impacted Docs: `docs/domain/commands-and-queries.md`, `docs/domain/events.md`, `docs/domain/bounded-contexts.md`, the scheduling and practitioner-client blueprints, `docs/ui/pages/admin/schedule/new/spec.md`.
- Risks if Accepted as read: a future need for a template-driven rolling horizon (auto-extending a series) has no aggregate to hang on and starts from its own decision; a database where someone created a template by hand loses it on migration.
- Next Action: none.

## DEC-169
- Title: DEC-153 point 2 refined — the account phone or e-mail may fill the disclosure field, but only by the student's explicit action, and disclosing stays a separate choice
- Status: **RATIFIED BY THE OWNER 2026-10-07** — «телефон и email из «Безпека» принадлежат ученику и могут быть источником», disclosure stays an explicit choice (#7118).
- Owner: Danylo
- Related: #7118, #6941 (epic), #6560, DEC-153, DEC-162, `docs/ui/components/TeacherContactConsent/spec.md`
- Context: DEC-153 point 2 said the source is the student's own consent, «not the account», and `TeacherContactConsent` therefore made a student re-type a number that «Безпека» already holds. The number belongs to the student; typing it again protects nobody and is the step students drop.
- Decision:
  1. The account phone and e-mail (from «Безпека») are an allowed **source** for the disclosure field. A «Взяти з профілю» action beside an **empty** field copies the value into it once.
  2. **Disclosing stays an explicit choice.** Having a number on the account discloses nothing: the student still picks the «Телефон» / «Е-mail» segment and the value is saved only by the field's own commit. The copy is one-time — the two are not linked, and a later edit in «Безпека» does not change what teachers see.
  3. One source per segment: «Телефон» ← the account phone, «Е-mail» ← the account e-mail. Social links are not a source. When the account has no value for the active segment the action is absent, not disabled.
  4. The gate (open channel), the audit and the rest of DEC-153 are unchanged. Only the clause «not from the account» becomes «from the account only by explicit action».
- Impacted Docs: `docs/ui/components/TeacherContactConsent/spec.md`, `docs/ui/components/PeopleSettingsBody/spec.md`.
- Next Action: none.

## DEC-170
- Title: DEC-153 point 2 refined again — a student may disclose phone and e-mail together, each independently; the single `TeacherContactDisclosureKind` choice becomes derived
- Status: **RATIFIED BY THE OWNER 2026-10-08** — «оба независимо» on #7152 open question 1 (session chat).
- Owner: Danylo
- Related: #7152, #6941 (epic), #6560, #7118, DEC-153, DEC-169, `docs/ui/components/TeacherContactConsent/spec.md`, `docs/ui/components/PeopleSettingsBody/spec.md`
- Context: DEC-153 piece 1 modelled the consent as ONE choice (`None` / `Phone` / `Email`), mutually exclusive by construction, and a `FlowSegmented` picked it. The owner's review of the student's teachers page removes the segmented control and shows both inputs at once, so a student can have both a phone and an e-mail filled. A single exclusive kind cannot represent that.
- Decision:
  1. **Each channel is independent.** `StudentProfile.DisclosedTeacherPhone` and `DisclosedTeacherEmail` are the stored truth; setting or clearing one never touches the other. A blank value clears that channel only.
  2. **`TeacherContactDisclosureKind` is derived, not stored.** `None` (neither), `Phone`, `Email`, and a new `Both = 3` (appended: the enum is ordinal and append-only). The `teacher_contact_disclosure_kind` column is dropped; no row loses information, because the kind was always implied by which of the two values was set.
  3. **The command keeps its shape, with a narrower meaning of its first argument:** `SetTeacherContactDisclosure(channel, raw)` — `Phone`/`Email` set that channel (blank clears it), `None` clears both. `Both` is not a valid argument.
  4. **Privacy is unchanged.** The gate (open channel), the student-only consent, the audit and DEC-169's explicit «Взяти з профілю» are as before. `StudentTeacherContactDisclosureSet` still carries the resulting kind and never a value.
  5. Removing a disclosed value is the same write as saving it empty (no confirm dialog): it narrows what teachers see.
- Impacted Docs: `docs/ui/components/TeacherContactConsent/spec.md`, `docs/ui/components/PeopleSettingsBody/spec.md`.
- Next Action: none.

## DEC-171
- Title: DEC-163 refined — an Individual (one-seat) session may be online; the format segment is no longer hidden for it
- Status: **RATIFIED BY THE OWNER 2026-10-08** — «разрешить» in session, on the finding that the create forms hid «Формат» for «Індивідуальне».
- Owner: Danylo
- Related: #6978, #6766, DEC-163, DEC-094, DEC-163 item 1 and 5, `docs/ui/pages/practitioner/events/new/spec.md`, `docs/ui/pages/admin/schedule/new/spec.md`
- Context: DEC-163 left "on-demand / recorded / 1:1" to #5443. That reads as private on-demand sessions, not as a ban on a live one-seat session at a link. The domain and the handlers never forbade `Online` with `EventType.Individual`; only the two create forms hid the segment, so a practitioner could not offer the most common online shape — a live one-to-one.
- Decision:
  1. **`Format` is orthogonal to `EventType`, as DEC-163 item 1 already says.** An Individual slot may be `Online`; INV-SCH-006 (one seat) and INV-SCH-007 (by invitation) hold unchanged, and INV-SCH-008..012 apply as for a class.
  2. **Both create forms offer «Формат» for «Індивідуальне»** (`/practitioner/events/new`, `/admin/schedule/new`). Still create-only (INV-SCH-011). An online Individual sends the link and no address or hall; the seat count stays locked at one.
  3. **Nothing else changes.** The Pro gate is the slot owner's, as in DEC-163 item 5; the link is seen only by the confirmed participant (the named student, once booked) and the host, in the DEC-163 window; it never travels in an event, a feed or a reminder.
  4. **Still out of scope:** recorded / on-demand sessions (#5443).
- Impacted Docs: the two page specs above.
- Next Action: none.

## DEC-172
- Title: The create-event switch names the ORGANISER, not the place; section captions and the one-error-at-a-time validation go
- Status: **RATIFIED BY THE OWNER 2026-10-08** — in session, on the finding that «У приміщенні | За власною адресою» next to the online Pro lock read as «Pro depends on the address».
- Superseded: **Superseded in part by DEC-204 (D13-W5):** item 1 — the «Організатор» control is rendered as an underlined segment; the `OptionPicker` amendment of DEC-195 is withdrawn.
- Owner: Danylo
- Related: #7208, #7209 (the deferred cases), #6941 (epic), #6615, #7170, #3650, DEC-163 item 5, DEC-094, DEC-171, `docs/ui/components/EventCreateModeSwitch/spec.md`, `docs/ui/component-canon.md` §4a-event
- Context: The switch chooses between the studio form and the person's own form. What differs is not the address (a consequence) but **who organises**, which also decides whose Pro the online format asks for (DEC-163 item 5). The copy audit of 2026-10-08 had chosen «describe where, not whose»; the owner reversed it the same day, after seeing the lock next to the place wording.
- Decision:
  1. **The control is «Організатор».** Two segments: the studio's name and the creating person's own name. Long names truncate with an ellipsis and stay recognisable; fallbacks «Простір» / «Я». The word «студія» is not used in the control's wording.
  2. **It renders only where there is a choice** (tenant claim AND Teacher role), exactly as before. Where there is none it renders nothing; the Pro hint names whose plan is needed.
  3. **«Викладач» sits with it** on the studio form (organiser and teacher are two answers there); the practitioner form has no «Викладач».
  4. **Series and masterclass are hidden, not locked,** for the personal organiser (`SoloLocked` and its hint are removed): the personal form offers Заняття and Індивідуальне only. Series/masterclass for a personal organiser are planned later.
  5. **The five section captions are removed** on the create and edit forms of both pages; the control order of #7170 is unchanged. The two existing accordions stay.
  6. **Save reports every missing required field at once.** The dock key stays active (#3650).
  7. **Deferred, as the epic #7209:** a personal organiser naming a rented space, a teacher inside another studio (organiser = the host), and a person with several studios (a picker of N+1 organisers).
- Impacted Docs: `docs/ui/components/EventCreateModeSwitch/spec.md` (new), both create-page specs, the practitioner edit spec, `docs/ui/component-canon.md` §4a-event, `docs/ui/copy-audit-2026-10.md`, `docs/ui/page-canon.md`, `docs/ui/components/FlowSegmented/spec.md`, `docs/ui/pages/me/feed/spec.md`.
- Next Action: implementation in #7208.

## DEC-173
- Title: Gamification (achievements, points, leaderboard, rewards) leaves Pro and is free for every studio
- Status: **RATIFIED BY THE OWNER 2026-10-09** — «достижения выносим из-под Pro» in session, while updating the pricing copy (#6960).
- Owner: Danylo
- Related: #6960, #3182, #6274, #6945, DEC-094, the one-subscription decision (online payments, Shop, Gamification) it narrows
- Context: #3182 made Gamification a Pro capability beside Shop and online payments. It had no tier-defining value and had already been taken out of the feed ring until the gamification model of #6274 lands, so the Pro promise on the pricing pages named something a Pro studio could not see.
- Decision:
  1. **Pro now unlocks online payments (#4337), Shop (#3181) and online classes (#6978).** Gamification is not among them.
  2. **The three gates are removed:** `ProEntitlementEndpointFilter` on the achievement and gamification-points endpoint groups, the entitlement check in `AchievementsFeedSource`, and the one in `GamificationTriggerService` (points and the first-booking achievement accrue for every studio).
  3. **Unchanged:** the «Досягнення» ring cell stays hidden for every studio until #6274 (#6945); `ProCutoverGrandfatherBackfill` still lists Gamification tables as adoption evidence for the earlier Pro cutover (history, not a gate).
  4. **Copy:** `/pricing`, `/admin/settings/billing/plans` and `Subscription.Free.Meta` stop naming Achievements; Shop stays out of the two pricing pages (#4894) and out of `Free.Meta` so the three surfaces agree.
- Impacted Docs: `docs/ui/pages/pricing/spec.md`, `docs/ui/pages/admin/settings/billing/plans/spec.md`.
- Next Action: none.

## DEC-174
- Title: A sign-in lasts 30 days, sliding, on every door — no «remember me» control
- Status: **RATIFIED BY THE OWNER 2026-10-11** — answered in session on #7267 after the installed-PWA report («застосунок вимагає авторизацію після кожного згортання»).
- Owner: Danylo
- Related: #7267, DEC-121 (one-field door), DEC-130 (passkey), `docs/ui/blueprints/mobile-pwa-experience.md`
- Context: 13 of 14 sign-in call sites passed `isPersistent: false` and `PasskeySignInAsync` has no such parameter, so the application cookie had no `Expires` (measured: `Set-Cookie: .AspNetCore.Identity.Application=…; path=/; samesite=lax; httponly`). A browser session cookie does not outlive an installed PWA's webview, which the OS reclaims on minimize. Only the Telegram door was persistent.
- Decision:
  1. **Every door signs in persistently.** The application cookie's `ExpireTimeSpan` is 30 days with `SlidingExpiration`; the policy is set once in `ConfigureApplicationCookie` (`SessionLifetime.Duration`, `OnSigningIn`), not at each call site, so a door added later and the passkey door inherit it.
  2. **No «remember me» control.** The door is one field (DEC-121); a checkbox would add a step to every sign-in to serve the minority on a shared device.
  3. **Shared device: signing out.** The same exposure as any «remember me», accepted on the same terms as the remembered-number prefill (sign-in spec, #5322).
  4. **Unchanged:** the security-stamp validator still re-checks the account every 30 s (#5976), so «sign out everywhere» and an operator lock end a 30-day session on the next request.
- Impacted Docs: `docs/ui/pages/account/sign-in/spec.md`, `docs/ui/blueprints/mobile-pwa-experience.md`.
- Next Action: measure on an installed PWA (Android + iOS) after the next staging deploy — not measured on a device yet.

## DEC-175
- Title: Typography (HO-D1) — Cormorant Garamond for entity names and sheet titles, Golos Text for the rest of the interface, rows included
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D1 (`docs/ui/redesign/profile-v3.1-handoff.md`). **Extended by DEC-194 (D12-H): Cormorant also carries page titles, through a second token.**
- Owner: Danylo
- Related: #7286 (epic), DEC-194, DEC-199, `docs/product/design-concept.md:149-158,283`, `docs/ui/design-tokens.md:135-137`, `docs/ui/redesign/profile-v3.1-handoff.md`
- Context: The concept document rejected «Cormorant/decorative serifs» in favour of Mincho; the current tokens are `--sans` Zen Kaku Gothic New, `--serif` Zen Old Mincho (Spectral on Cyrillic), `--num` Zen Kaku Gothic Antique. Neither Cormorant Garamond nor Golos Text is in the repository (`docs/ui/redesign/surfaces-inventory.md` §0).
- Decision:
  1. **Cormorant Garamond** draws entity names and entity titles in a hero and the titles of sheets (extended to page titles by DEC-194).
  2. **Golos Text** draws everything else, including the rows of lists. There is no antiqua in a row.
  3. **Consequences, as handoff R14:** the concept document and the tokens are corrected, `@font-face` and OFL licences are added, the letters are updated, the font-attribution guard learns the two families.
- Impacted Docs: `docs/product/design-concept.md`, `docs/ui/design-tokens.md`, `docs/ui/redesign/canon-changes.md`.
- Next Action: handoff step 3c (self-hosted fonts beside the old ones, switch the three tokens, letters, reference). Not built.

## DEC-176
- Title: Everything others see is edited on the profile itself, in an edit mode with a Cancel · Save dock and a batch commit (HO-D2)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D2.
- Owner: Danylo
- Related: #7286, #5602, #2823, DEC-187, DEC-193, handoff R2, R8, R18
- Context: «Profile = shown, settings = edited» (#5602) put every public field in `/settings`, a second place the person must find. The one-entry-point rule (#2823) already wants one place per field.
- Decision:
  1. **Every public field is edited on the profile**, in an edit mode: a contextual dock «Скасувати · Зберегти», a batch commit.
  2. **A field is edited in exactly one place.** The place changes (settings → profile); the principle «one place per field» stays.
  3. **One dock context per chain.** Section sheets opened in edit mode do not enter the dock again; their edits accumulate into the batch (handoff R18).
  4. **Rule 4 of §5b (instant apply) applies to `/settings` only**; the profile in edit mode follows §4a (handoff R8). DEC-187 (D12-A3) narrows this to the profile alone.
- Impacted Docs: `docs/ui/page-canon.md` §5a/§5b, `docs/ui/component-canon.md`, `docs/ui/redesign/canon-changes.md` (R2, R8, R18).
- Next Action: handoff steps 7–8 (edit mode, move the fields one at a time). Not built.

## DEC-177
- Title: The profile hero is a full-screen photo under a transparent header; it is the last implementation step (HO-D3)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D3.
- Owner: Danylo
- Related: #7286, handoff R3, R4, `docs/ui/page-canon.md` §5a, `docs/ui/component-canon.md` §7
- Context: Today the hero is an aura plus a 140px avatar; the public DTO carries no main photo (`PractitionerPublicProfilePage.razor:175-177`).
- Decision:
  1. **The hero is the main gallery photo across the full width**; the aura is the fallback without a photo; a `--paper` gradient scrim keeps text AA.
  2. **The header is transparent over the photo and solid when a sheet is open or edit mode is on**; a page declares this through `:has()`, as `app.css:2146-2417` already does.
  3. **It lands last** (handoff step 12), after the component, the sheets and edit mode.
- Impacted Docs: `docs/ui/page-canon.md`, `docs/ui/component-canon.md`, `docs/ui/redesign/canon-changes.md` (R3, R4).
- Next Action: handoff step 12. Needs a portrait crop (`CropShape` has none) and the default gallery photo in the public DTO.

## DEC-178
- Title: Settings hold behaviour only — policies, catalogues, rent, access, integrations, payment, security, notifications, appearance (HO-D4)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D4. Detailed by DEC-193 (D12-G).
- Refined: **Refined by DEC-256 (D23-T2, K1):** the categories of «Простір» — профіль і сторінка · дисципліни · заняття й політики · абонементи · ведучі · зали й оренда · магазин · оплата · інтеграції · сповіщення учням · доступи · тариф і рахунки.
- Owner: Danylo
- Related: #7286, #6941, DEC-176, DEC-193, handoff R9
- Context: The settings tree mixes behaviour with fields that others see (`docs/ui/redesign/registry/C-settings-d4.md` §3).
- Decision:
  1. **Settings = behaviour.** Class policies, subscriptions and catalogues (rule C), rent, access, integrations, payments, security, notifications, appearance.
  2. **The categories «Профіль», «Профіль простору», «Приміщення» (descriptive part) and «Дисципліни» move to the profile** (DEC-176).
  3. **No ring**: a list of groups, then the body, at every width (handoff R9).
- Impacted Docs: `docs/ui/page-canon.md` §5a/§5b/§6, `docs/ui/redesign/canon-changes.md`.
- Next Action: handoff step 9.

## DEC-179
- Title: One profile component for student, teacher and studio; a host in «Профіль» sees the studio (HO-D5)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D5. Route form fixed by DEC-186 (D12-I2).
- Owner: Danylo
- Related: #7286, DEC-186, `FacetRoutes.Profile`
- Decision:
  1. **One `Profile` component, three entities, two perspectives** (own, public); data assembled in the Web layer by one client per entity (ADR-0014).
  2. **A host opens the studio's profile** from «Профіль».
  3. **One «Редагувати» button** turns on edit mode (DEC-176).
- Impacted Docs: `docs/ui/redesign/profile-v3.1-handoff.md`, `docs/ui/pages/**/profile`.
- Next Action: handoff step 4. Not built.

## DEC-180
- Title: Own profile shows the role's private sections; the public profile shows the showcase (HO-D6)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D6.
- Owner: Danylo
- Related: #7286, DEC-176, DEC-179
- Decision:
  1. **Own profile, right column:** student — Заняття, Абонемент, Підписки; teacher — Розклад, Підписники; studio — Розклад, Оренди, Підписники.
  2. **Public profile:** the showcase (teacher — Розклад, Про мене, Галерея, Зв'язок; studio — Розклад, Зали, Викладачі, Про простір).
  3. **A profile has no filter** (DEC-185, D11b).
- Impacted Docs: `docs/ui/redesign/profile-v3.1-handoff.md`.
- Next Action: handoff steps 4–5.

## DEC-181
- Title: The public profile ends in a foot action — «Записатися» plus a subscription bell (HO-D7)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D7. Unified by DEC-191 (D12-E).
- Owner: Danylo
- Related: #7286, DEC-191, handoff R7
- Decision:
  1. **A guest sees no dock.** At the bottom: a standalone panel of up to two keys (action, subscription) with a hairline between; the panel is absent entirely when there is no action.
  2. **The bell is the third public instance of §4a.**
- Impacted Docs: `docs/ui/component-canon.md` §3/§4a, `docs/ui/redesign/canon-changes.md` (R7).
- Next Action: handoff step 6.

## DEC-182
- Title: No air-raid alerts in the app; «укриття» and «живлення» are space properties; a class can be paused by hand (HO-D8)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D8.
- Owner: Danylo
- Related: #7286, DEC-192, handoff R17
- Decision:
  1. **There are no air-raid alerts** in the application.
  2. **The space carries two properties:** shelter (in the building / nearby + minutes on foot) and power (generator, backup internet), edited on the studio profile and exposed on `StudioPublicHome` and JSON-LD.
  3. **A manual pause of a class** (`ScheduleSlotStatus.Paused`, append-only) shows «Пауза · продовжимо о …» in the row, with no reason.
- Impacted Docs: `docs/domain/invariants.md`, studio and schedule specs.
- Next Action: handoff step 3b. Not built (`ScheduleSlotStatus` is Draft / BookingOpen / Cancelled today).

## DEC-183
- Title: Class format has three values — offline, online, online + offline (HO-D9)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D9. Rules in DEC-196 (D12-F1), vocabulary in DEC-192.
- Owner: Danylo
- Related: #7286, DEC-163, DEC-171, DEC-196, handoff R15
- Decision:
  1. **`ClassFormat.Hybrid = 2`** (append-only); the link is required for Online and Hybrid.
  2. **It passes through creation, public pages, the feed, Telegram and iCal.**
- Impacted Docs: `docs/domain/invariants.md` (INV-SCH-008…011), create-form specs.
- Next Action: handoff step 3a. Not built.

## DEC-184
- Title: Filter is one button → categories → choice; search stays in the header and is also a category; a student's disciplines are the saved filter state (HO-D10)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — profile v3.1 handoff, decision D10. Generalised by DEC-185.
- Superseded: **Superseded in part by DEC-200 (D13-F3):** item 2 — search is a filter category and leaves the header.
- Owner: Danylo
- Related: #7286, #6172, #6959, DEC-185, handoff R12, R13
- Decision:
  1. **One filter control opens a category, then a choice card** (an `OptionPicker`-like choice).
  2. **Search keeps its header field and is also a category leading to the same `?q=`.** #6172 stays.
  3. **A student's disciplines are the saved filter state**; the student gate (#6959) is removed.
- Impacted Docs: `docs/ui/pages/settings/spec.md`, `docs/ui/redesign/canon-changes.md` (R12, R13).
- Next Action: handoff step 10.

## DEC-185
- Title: The filter is uniform on every list surface except the profile, and it absorbs every other narrowing mechanism (HO-D11, D11a, D11b)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — decision D11 in session, recorded in the surfaces-inventory request; composition fixed by DEC-188 (D12-B).
- Superseded: **Superseded in part by DEC-200 (D13-F3, D13-A5):** the header search field and the lower-right anchor on wide screens. Item 3 («a profile has no filter») stands (DEC-206).
- Owner: Danylo
- Related: #7286, DEC-184, DEC-188, DEC-189, `docs/ui/component-canon.md:514-523`, `docs/ui/redesign/briefs/NEW-P6-filter.md`
- Context: Today the feed plate carries sub-view, period and «Прочитати все»; the catalogue and `/s/{slug}/classes` have their own bars; the calendar has a «Фільтр подій» panel; «Люди» has two segments.
- Decision:
  1. **D11. One floating round button** (56px, right, above the dock; lit and carries a count badge when narrowing; «×» when open). A tap opens a fan of categories upward (48px round, icon, caption plate at the left, badge of the selection); the content under it is dimmed; a tap on a category opens a choice card above the dock. Under the list title a line says what is narrowed, with «Скинути».
  2. **D11a. It absorbs:** the period and the 44px period key; the `view=` sub-views; the catalogue filter bar; the `.cls-filter-panel`; list segments (`FlowSegmented` of modes and states); `?q=` of a feed as the «Пошук» category.
  3. **D11b. A profile has no filter**, own or public, section sheets included. The handoff line «Розклад преподавателя в профиле: Пошук · Простір · Формат · Час» is withdrawn.
  4. **The plate stops being the carrier of the filter.** Its height invariant (#3332, #7218), `FeedTopOccluderCssGuardTests`, «The plate shows ONE axis at a time» and the per-cell period storage (`feed-prefs.js`) are handled by DEC-188 and the canon-changes list (R19–R21).
  5. **Not copied from the `FilterRail` artboard:** the antiqua in rows, the line tone toward the centre of a group, the «назад» in the card header (DEC-187 A2).
- Impacted Docs: `docs/ui/component-canon.md` §6a, `docs/ui/page-canon.md`, `docs/ui/redesign/profile-v3.1-handoff.md`, `docs/ui/redesign/canon-changes.md` (R19–R21).
- Next Action: handoff step 10 (catalogue → Discover → calendar → student gate).

## DEC-186
- Title: One entity is one URL; the role comes from context, not from a prefix (D12 package I)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `docs/ui/redesign/decisions-draft-D12.md`, I1–I11 accepted in the recommended variant, ⚑ points included (I1, I8).
- Superseded: **Restated in part by DEC-203:** I2 — «a host opens the studio page from Меню → Мої простори». **DEC-204:** I4 — one wizard.
- Owner: Danylo
- Related: #7286, DEC-179, DEC-198 (I11), `docs/ui/redesign/route-map.md`, `docs/ui/sitemap.md`, `FacetRoutes`
- Context: Role is encoded in the URL (`/practitioner/*`, `/admin/*`, `/me/*`) while the active facet already lives in the session (`ActiveFacetState`), so one entity gets a route per role (draft §I). About 40 of 140 `@page` directives are redirects.
- Decision:
  1. **I1. Principle.** One entity — one URL. Role prefixes `/practitioner/`, `/admin/` stop appearing in new routes. Public routes and `/platform/*` do not change.
  2. **I2. Profile:** one `/profile`; facet decides (student → self, teacher → self, host → the studio, DEC-179); edit mode is `/profile?edit=<section>` (this closes the URL contract of Q37). It absorbs `/practitioner/profile`, `/me/profile`, `/practitioner/profile/edit`, `/practitioner/media-library`.
  3. **I3. Calendar:** one `/calendar`; it absorbs `/practitioner/schedule`, `/practitioner/calendar`, `/admin/attendance`; the spaces' schedule becomes the filter category «Джерело → Простори».
  4. **I4. Class:** `/events/new`, `/events/{id}`, `/events/{id}/edit`, `/events/import`; one form assembling `CreateSlotPage` and `CreateVenuelessEventPage`; the «Організатор» switch picks the command and the policy. It absorbs `/admin/schedule/new`, `/admin/schedule/{id}/edit`, `/admin/schedule/import`, `/practitioner/events/new`, `/practitioner/events/{id}/edit`, `/me/event/{id}`.
  5. **I5. Halls and instructors of a studio** are sections of the studio profile in edit mode (DEC-178); `/practitioner/venues`, `/practitioner/venues/new`, `/practitioner/instructors`, `/practitioner/instructors/new` are removed, not moved.
  6. **I6. Content and learning paths:** `/content/new`, `/content/{id}`, `/learning-paths/new`, `/learning-paths/{id}`; the owner (practitioner or studio) is chosen in the form; the two implementations of one form become one.
  7. **I7. Feedback:** one `/feedback` that knows whether the user is signed in; it absorbs `/me/feedback`.
  8. **I8. Small practitioner pages → sheets and cells:** `/practitioner/students/invite` → a sheet from «Контакти»; `/practitioner/collaborations` → «Контакти · Співпраці»; `/practitioner/host-leases/new` → a sheet from the «Простори» cell; `/practitioner/rent-charges` → the «Оплати» cell; `/practitioner/find-space` → the «Простори» cell, view «Знайти».
  9. **I9. Redirects** (about 40 stub pages, legacy settings, folded `/admin/*`) move from Blazor pages into **one redirect table** (middleware or endpoint). Links from letters, notifications, Telegram and bookmarks keep working. Removal follows telemetry, not earlier than six months.
  10. **I10. Admin forms** (`/admin/crm/new`, `/admin/bookings/new`, `/admin/memberships/*`, `/admin/shop/*`, `/admin/payments/checkout`) are not touched in phase one; in phase two they may become sheets from their cells.
  11. **Unchanged:** public routes (`/`, `/p/{slug}`, `/s/{slug}…`, `/practitioners`, content, legal, `/pricing`, `/contacts`, `/bring-flowos`, `/data-deletion`, `/embed/…`), the auth funnel `/account/*`, `/onboarding/host`, `/activate`, `/platform/*`, `/settings` (its categories shrink by DEC-178).
  12. **Destinations:** Стрічка · Календар · Профіль · Налаштування · Сповіщення, plus the class, content and plan forms.
- Risks (to carry into the briefs): policies on merged routes (`Practitioner`, `StudioStaff`, `PractitionerOrHost`) are checked by organiser inside the page and need a test per facet × organiser; every emitter of an old URL moves to the new route (the old one keeps working through I9); `PageSpecRouteGuardTests`, `SitemapDocCoverageGuardTests`, `DeadComponentGuardTests` fail at every step, so sitemap and specs change in the same PR as the route.
- Impacted Docs: `docs/ui/sitemap.md`, `docs/ui/page-canon.md`, page specs, `docs/ui/redesign/route-map.md`.
- Next Action: route steps from `route-map.md` §7, each its own PR. Not built.

## DEC-187
- Title: R5 extends to every bottom surface; the choice card is a `FlowSheet` without «назад»; P3 is the profile's alone; two kinds of confirmation (D12 package A)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` A1–A5.
- Superseded: **Superseded in part by DEC-204 (D13-W3, D13-W4):** A3 — the dock vocabulary of create and edit. D13-L3 (DEC-202) only confirms DEC-192 F2.
- Owner: Danylo
- Related: #7286, DEC-185, handoff R5, `docs/ui/component-canon.md` §4d
- Decision:
  1. **A1 (Q8).** R5 covers all bottom surfaces: `FlowSheet`, the detail sheets on `FlowMasterDetail Sheet`, `LauncherSheet`, the email sheet of the sign-in door. Each has a grip, a title in the body, closes by swipe and scrim, and keeps its actions on the dock.
  2. **A2 (Q9).** The choice card of the filter is a `FlowSheet` with no «назад» in the header; a swipe down returns to the fan, the «×» of the filter button closes everything.
  3. **A3 (Q14).** P3 («Скасувати · Зберегти», batch) applies to the profile only. Forms on `FlowCreatePanel` keep their dock, with an aligned vocabulary: create «Скасувати · Створити», edit «Скасувати · Зберегти».
  4. **A4 (Q27).** Embed is an explicit exception: an iframe without a shell keeps its own sheet and foot.
  5. **A5 (Q31).** Two kinds of confirmation: the Danger key of the dock in the detail sheets; a `FlowSheet` confirmation everywhere else. An inline `alertdialog` in the body becomes a `FlowSheet`.
- Impacted Docs: `docs/ui/component-canon.md` §4d/§4a, `docs/ui/redesign/profile-v3.1-handoff.md` (dock-states table), `docs/ui/redesign/canon-changes.md` (R5, R22, R23).
- Next Action: handoff step 5.

## DEC-188
- Title: Filter composition — views are not narrowing, categories are derived from the cell, storage by kind, «Скинути» clears everything (D12 package B)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` B1–B12, ⚑ B9 accepted in the recommended variant.
- Superseded: **Superseded in part by DEC-200 (B7: no header search field), DEC-207 (B12 for the calendar; B1 on a phone) and DEC-216 (D15-S7: B9 — the working list of a space's clients is «Учні»; staff and access stay in «Доступи»).**
- Owner: Danylo
- Related: #7286, DEC-185, DEC-184
- Decision:
  1. **B1 (Q10).** Month / Week / List are a **view**, not a narrowing; they stay a switch and are not absorbed.
  2. **B2 (Q11).** Calendar: the category «Роль» (Викладаю · Мій простір · Відвідую) merges today's «Джерело» with the handoff «Роль»; «Статус»: Майбутні · Завершені · Закриті; «Скасовані» only if the domain shows them.
  3. **B3 (Q15).** Period — on the device, per cell (as now). Disciplines and city — on the account. Public lists — in the URL, so a link can be shared.
  4. **B4 (Q16).** Categories derive from the cell's properties: «Пошук» always; «Вид» if there are sub-views; «Період» if there is a time axis; «Дисципліна» only if the item carries it.
  5. **B5 (Q17).** «Прочитати все» is an action, not a filter: an assist row at the head of the list. The ring badge means «unread»; the filter-button counter means «number of active narrowings».
  6. **B6 (Q18).** `view=` becomes the category «Вид» with a single choice. The «narrowing names itself» line is mandatory on every surface.
  7. **B7 (Q19).** «Скинути» clears all categories including `?q=` and closes the header search field.
  8. **B8 (Q20).** WhatsNew `?for=` moves to D11.
  9. **B9 (Q21).** The filter is in «Люди / Контакти» because it is a working list. (Alternative rejected: moving «Люди» into a feed cell.)
  10. **B10 (Q23).** The catalogue ring `?feed=` is cells, not a filter, and stays a ring.
  11. **B11 (Q24).** The category «Викладач» (already in code) is added to the handoff. Different `?q=` semantics in the catalogue and the feed are allowed.
  12. **B12 (Q44).** The default view or segment is the first non-empty one; if all are empty, the first opens.
- Impacted Docs: `docs/ui/redesign/profile-v3.1-handoff.md`, `docs/ui/component-canon.md` §6a, `docs/ui/pages/calendar/spec.md`.
- Next Action: handoff step 10.

## DEC-189
- Title: Bottom zone — one z-layer table, filter-button anchor, one floating element at a time, wide-screen and landscape rules (D12 package C)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` C1–C4.
- Superseded: **Corrected by DEC-202 (D13-L1):** item 1 — the dock is ABOVE the sheets (z29/30 over z27/28 in code). **Superseded in part by DEC-200/DEC-207:** C4 (≥880 anchor → A5 from 768).
- Owner: Danylo
- Related: #7286, DEC-185, `CookieConsent.razor.css:13`, `FlowDock.razor`
- Decision:
  1. **C1.** The canon gets a z-layer table, bottom to top: content → filter button → dock → sheets → cookie, install and passkey banners → gate.
  2. **C2 (Q22).** Anchor of the filter button: in `MainLayout` — `--dock-h` plus an offset; in `LandingLayout` — safe-area plus the foot-action height, if any. With a banner the button rises through `--consent-floor`.
  3. **C3.** While the fan is open, `PasskeyPrompt` and `InstallPrompt` are hidden. At most one floating element in the bottom zone above the dock.
  4. **C4 (Q36).** On ≥880 the button is bound to the lower-right corner of the content window. In landscape the fan opens leftward horizontally; a separate artboard checks it.
- Impacted Docs: `docs/ui/component-canon.md`, `docs/ui/page-canon.md:26`, `docs/ui/redesign/canon-changes.md` (R29, R30).
- Next Action: with the filter primitive.

## DEC-190
- Title: The moment row is used wherever time is the key; a row with a person has no avatar there; other rows show the date of the last event (D12 package D)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` D1–D3, ⚑ D1 accepted in the recommended variant. D1 itself cancels #6495: DEC-197.
- Owner: Danylo
- Related: #7286, DEC-197, handoff R10, R11
- Decision:
  1. **D1 (Q12).** The moment row (time · title · state) is used in «Календар» (day and week), the «Розклад» cell and `/s/{slug}/classes`. The person in such a row is text in the context, without an avatar. See DEC-197.
  2. **D2 (Q13).** Notifications stay as they are.
  3. **D3 (Q41).** In cells without a time axis («Клієнти» and the like) the right side shows the date of the last event («12 жовт.»), not a bare time.
- Impacted Docs: `docs/ui/component-canon.md` §6/§6a, `docs/ui/components/CalendarDayRow/spec.md`, `docs/ui/components/FlowCalendar/spec.md`.
- Next Action: handoff step 11.

## DEC-191
- Title: One foot-action primitive for public surfaces; the guest bell leads to sign-in; OG comes from the main photo (D12 package E)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` E1–E4.
- Owner: Danylo
- Related: #7286, DEC-181, handoff R7
- Decision:
  1. **E1 (Q25).** One foot-action primitive (≤ 2 keys) replaces `.pub-cta`, `.cf-dock`, `.fb-dock`. `AuthDock` stays a separate primitive of the funnel, outside P4, visually aligned.
  2. **E2 (Q25).** The guest bell leads to sign-in with the intent «підписатися». On `/s` with no classes the key is absent entirely. Map and phone move to «Про простір».
  3. **E3 (Q26).** `/p` keeps «Показати ще» and has no filter (D11b).
  4. **E4 (Q28).** OG is generated from the main photo (crop 1.91:1). `og-default.png` is redrawn for HO-D1 as a separate task.
- Impacted Docs: `docs/ui/component-canon.md` §3, `docs/ui/pages/p/[slug]/spec.md`, `docs/ui/pages/s/[Slug]/spec.md`.
- Next Action: handoff step 6.

## DEC-192
- Title: Hybrid is Pro, capacity follows the hall, pause is a dock key, and one vocabulary for «Формат», «Тип», «Створити заняття» (D12 package F)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` F1–F3. F1 cancels part of DEC-163: DEC-196.
- Owner: Danylo
- Related: #7286, DEC-196, DEC-183, DEC-182, DEC-163, DEC-171, DEC-172
- Decision:
  1. **F1 (Q33).** Hybrid is behind Pro because it contains online; capacity counts the hall's seats, online is not limited; the default format is «Офлайн». See DEC-196.
  2. **F2 (Q34).** Pause is a dock key «Пауза» in the detail sheet of a slot; the resume time goes through `FlowTimeField`, the confirmation is a `FlowSheet`, no reason is asked.
  3. **F3 (Q35, Q43). Vocabulary.** «Формат» = Офлайн / Онлайн / Онлайн + офлайн. «Тип» = Заняття / Серія / Майстер-клас / Індивідуальне. The creation action is «Створити заняття» everywhere, the form title «Нове заняття». The cancellation window is «Скасування — не пізніше ніж за, год» everywhere. «Подія» as a term goes.
- Impacted Docs: `docs/domain/invariants.md`, `docs/ui/pages/practitioner/events/**`, `docs/ui/pages/admin/schedule/**`, `docs/ui/copy-audit-2026-10.md`.
- Next Action: handoff steps 3a/3b. Not built.

## DEC-193
- Title: D4 cut — timezone from the address, integrations, people categories, batch by aggregate, gates land on the profile (D12 package G)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` G1–G6.
- Superseded: **Superseded in part by DEC-216 (D15-S7):** G3 — the list of a space's clients is «Учні» (a section of the space); the categories «Контакти» / «Доступи» remain for teachers and access in Налаштування.
- Owner: Danylo
- Related: #7286, DEC-178, DEC-176, DEC-186
- Decision:
  1. **G1 (Q37).** The studio timezone moves to «Заняття й політики» and is derived from the address. Google/Facebook sign-in and the public feed move to «Інтеграції».
  2. **G2 (Q37).** Into profile edit move: the student's link («Ім'я й місто»), «Практикую з» («Про мене»), the studio name and the Google Business URL («Про простір»).
  3. **G3 (Q38).** People categories: Student → «Підписки», Teacher → «Контакти», Space → «Доступи» (today «Люди»).
  4. **G4 (Q39).** The batch writes one aggregate at a time, sequentially. A partial failure is shown at the section.
  5. **G5 (Q32).** The name and discipline gates land on `/profile?edit=<section>` (DEC-186 I2).
  6. **G6.** Teacher's and space's «Заняття» are **one** category with variants by facet. The toggle «Встановити за замовчуванням» gets its object in the caption («Формат за замовчуванням»).
- Impacted Docs: `docs/ui/pages/settings/spec.md`, `docs/ui/redesign/registry/C-settings-d4.md`.
- Next Action: handoff steps 8–9.

## DEC-194
- Title: A second typography token `--display` (Cormorant Garamond) for names, sheet titles and page titles; `--serif` leaves use; `--sans` becomes Golos Text (D12 package H)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` H1–H3, ⚑ H2 accepted in the recommended variant (page titles included). H1 cancels part of the concept document: DEC-199.
- Owner: Danylo
- Related: #7286, DEC-175, DEC-199
- Decision:
  1. **H1 (Q29).** A second token `--display` (Cormorant Garamond) is introduced. `--serif` is withdrawn from use. `--sans` switches to Golos Text. See DEC-199.
  2. **H2.** `--display` serves names and titles of entities in a hero, sheet titles **and page titles** («Розклад», «Нове заняття», 404). Day-divider and rows stay Golos.
  3. **H3.** Letters: the stack changes without font loading (Georgia in effect). Staff and Platform get only the token change.
- Impacted Docs: `docs/product/design-concept.md`, `docs/ui/design-tokens.md`, `docs/ui/components/EmailLetter/spec.md`.
- Next Action: handoff step 3c. Not built.

## DEC-195
- Title: The header avatar sits on a disc; no filled controls (D12 «Оболочка и формы», Q40 and Q45)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` Q40 ⚑ and Q45.
- Superseded: **Superseded in part by DEC-203 (N3):** item 1 (Q40, the header avatar disc). **DEC-204 (W5):** item 2 for «Організатор» (`OptionPicker`). **DEC-202:** item 2 «no `Filled` controls» stands and is extended (tinted glass, no solid fill).
- Owner: Danylo
- Related: #7286, DEC-186 (I11), DEC-198, DEC-172 (item 1 amended)
- Decision:
  1. **Q40.** The avatar trigger in the header gets a `--paper-2` disc of 32px — an exception to §7 «no backing disc» for the header only. Without a photo — an initial on the disc, not «?». Tied to I11: a tap opens the profile.
  2. **Q45. No `Filled` controls.** A binary choice is an underlined segment, like «Тип події» in B-01. «Організатор» is an `OptionPicker` — this **amends DEC-172 item 1** (two segments). The main key of the sign-in door is text in `--take` without a fill, per canon §3.
- Impacted Docs: `docs/ui/component-canon.md` §3/§7, `docs/ui/components/EventCreateModeSwitch/spec.md`, `docs/ui/components/FlowSegmented/spec.md`.
- Next Action: none yet.

## DEC-196
- Title: DEC-163 amended — Hybrid (online + offline) is in scope; INV-SCH-008…010 are restated for it (D12-F1)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` F1.
- Owner: Danylo
- Related: #7286, #6978, DEC-163 item 1 and item 5, DEC-171, DEC-183, DEC-192, INV-SCH-008…012, `docs/domain/decision-log.md` DEC-163
- Context: DEC-163 says «Hybrid classes are out of scope» and states that an online class has no hall, no typed address and no GPS point (INV-SCH-010). The owner now wants a third format.
- Decision:
  1. **DEC-163 «Hybrid classes are out of scope» is withdrawn.** `ClassFormat.Hybrid = 2` is added at the end (append-only; the outbox serialises it by ordinal).
  2. **Pro gate.** Hybrid is gated by Pro, because it contains online; the subject stays the slot's owner (DEC-163 item 5).
  3. **Link and venue.** The link becomes required for Online **or** Hybrid (handoff R15), and F1's hall-based capacity rule implies a Hybrid class also keeps a hall or address — the exact restatement of INV-SCH-008/009/010 is made in the domain slice; this record does not change code.
  4. **Capacity** counts the hall's seats; the online part is not limited. **The default format is «Офлайн».**
  5. **Unchanged:** format is fixed at creation (INV-SCH-011); the link is never carried in an event, feed or reminder (DEC-163 item 4).
- Impacted Docs: `docs/domain/invariants.md`, DEC-163 (this record supersedes its Hybrid sentence), `docs/ui/pages/practitioner/events/new/spec.md`, `docs/ui/pages/admin/schedule/new/spec.md`.
- Next Action: handoff step 3a (domain: `ClassFormat.Hybrid`, CHECK constraints, ~32 files). Not built.

## DEC-197
- Title: #6495 reversed — the calendar day row is a moment row, not a person-focus row (D12-D1)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` D1 ⚑.
- Owner: Danylo
- Related: #7286, #6495, DEC-190, handoff R10, `docs/ui/component-canon.md:506`, `docs/ui/components/CalendarDayRow/spec.md`, `docs/ui/components/FlowCalendar/spec.md:48`
- Context: #6495 («Calendar day-panel: reduce FlowCard row to photo + teacher name primary, hall/discipline secondary, HH:mm time») made `CalendarDayRow` a lighter person-focus sibling of the feed row (avatar 36 + name). The handoff R10 keeps the person-focus row in feeds; the calendar is a place where time is the key.
- Decision:
  1. **The day panel of the calendar uses the moment row** (time · title · state). The person is text in the context, no avatar.
  2. **#6495 is cancelled** in the part «photo + teacher name primary».
  3. **Lines:** R11 holds — an even `--line-1`, no tone by position; groups use the existing day-divider.
- Impacted Docs: `docs/ui/component-canon.md:506`, `docs/ui/components/CalendarDayRow/spec.md`, `docs/ui/components/FlowCalendar/spec.md`, `docs/ui/redesign/canon-changes.md`.
- Next Action: handoff step 11.

## DEC-198
- Title: #7053 reversed in part — a tap on the header avatar opens the profile; the account menu moves into the profile header (D12-I11)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` I11.
- Superseded: **Superseded by DEC-203 (D13-N3, N5):** items 1–2 (the entry to the profile is the «Профіль» dock key; the account menu is the profile screen, N7); item 3 and #7053 (the role switch is retired).
- Owner: Danylo
- Related: #7286, #7053, #6368, DEC-186, DEC-195, `docs/ui/components/FlowAccountMenu/spec.md:9,14`, `docs/ui/components/FlowRoleBadge/spec.md`
- Context: #7053 (epic #6941, owner 2026-10-07) narrowed `FlowAccountMenu` to the account and put the role switch in the top bar with «Профіль» in the «Меню» sheet. The profile is hidden in the launcher (PI §8 item 9).
- Decision:
  1. **A tap on the avatar in the header opens the own profile.**
  2. **The account menu («Налаштування», «Pro», «Вийти») moves into the profile header.** The tile «Профіль» in the launcher stays as a duplicate.
  3. **#7053 is cancelled in the part «the account menu as a separate dropdown».** The role switch in the top bar stays.
- Impacted Docs: `docs/ui/components/FlowAccountMenu/spec.md`, `docs/ui/components/FlowRoleBadge/spec.md`, `docs/ui/page-canon.md` §1.
- Next Action: handoff step 4.

## DEC-199
- Title: `design-concept.md:283` reversed — a decorative serif (Cormorant Garamond) is accepted as the display face (D12-H1)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-draft-D12.md` H1; see also DEC-175 and DEC-194.
- Owner: Danylo
- Related: #7286, DEC-175, DEC-194, `docs/product/design-concept.md:149-158,283`
- Context: The concept document lists «Cormorant/decorative serifs — replaced by Mincho (structural, calligraphic)» among the rejects and defines `--serif` as Zen Old Mincho for names, headings and brand.
- Decision:
  1. **The reject is withdrawn.** Cormorant Garamond becomes the display face through the new token `--display` (DEC-194).
  2. **`--serif` leaves use**; the concept document's «Usage» lines for the Mincho serif are replaced by the `--display` rules.
- Impacted Docs: `docs/product/design-concept.md:149-158,283`, `docs/ui/design-tokens.md:135-137`.
- Next Action: canon-changes step (documents), then handoff step 3c.

## DEC-200
- Title: The filter is a floating button → fan → card; search is a filter category and leaves the app header; «Відкриті» is the default view (D13 group F, A5)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `docs/ui/redesign/decisions-D13-canvas-wave1.md` D13-F1…F6, D13-A5, accepted as written; transfer rulings of the same day.
- Owner: Danylo
- Related: #7286, #7304, DEC-184, DEC-185, DEC-188, DEC-189, DEC-195, `docs/ui/component-canon.md` §6a, `docs/ui/redesign/briefs/NEW-P6-filter.md`, #6959
- Context: DEC-184/185 kept the search field in the header and made «Пошук» a second door to the same `?q=`. The v4 canvas (wave 1) shows the filter as the only entry point for narrowing, including search.
- Decision:
  1. **D13-F1.** The filter is a 56px FAB (right 16, bottom 96) → a fan of categories (right 20, bottom 166, `column-reverse`) → a category card as a sheet.
  2. **D13-F2.** A tap on the scrim with a card open returns to the fan; the «×» on the FAB closes everything.
  3. **D13-F3. Search is the category «Пошук»**, not a header element; the card carries the link «Шукати в усіх стрічках». The header search field is removed from the application header (the public `/p` header search is a different control, DEC-206).
  4. **D13-F4.** The view «Відкриті» is the default; it is not a narrowing and gives no badge.
  5. **D13-F5.** An active narrowing shows a summary line under the tabs with «Скинути»; the FAB badge is the number of active categories.
  6. **D13-F6. A change of the feed predicate, not only of the view:** «Відкриті» = not a draft AND (not done OR has an alert that needs an action, e.g. «Відмітьте присутніх»). The feed query changes with it; this is carried by the status-system issue (DEC-201).
  7. **D13-A5.** From 768px the same categories are a row above the list and the category card is a popover anchored to its button; the mechanics and card contents are those of the fan.
- Supersedes (in part): DEC-184 item 2 («search keeps its header field»); DEC-185 where it keeps `FlowHeaderSearch` in the bar; DEC-188 B7 («closes the header search field» — there is none); DEC-189 C4 («on ≥880 the button is bound to the lower-right corner» — replaced by A5 from 768px). DEC-185 item 3 («a profile has no filter») stands.
- Impacted Docs: `docs/ui/component-canon.md` §6a, `docs/ui/page-canon.md` §1, `docs/ui/components/FlowHeaderSearch/spec.md` (retired), `docs/ui/pages/calendar/spec.md`, `docs/ui/redesign/briefs/NEW-P6-filter.md`, `docs/ui/redesign/briefs/F-15-shell-header-search.md`.
- Next Action: implementation issue «Unified filter» (carries D12 handoff step 10 and the predicate change).

## DEC-201
- Title: The feed row is one line with one state, up to two marks and an alert line (D13 group R)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-R1…R7; transfer rulings of the same day.
- Owner: Danylo
- Related: #7286, #7304, DEC-197, `docs/ui/component-canon.md` §6, §6d (#5794)
- Decision:
  1. **D13-R1.** A row is one line: `time · title · teacher short («Марія Б.») · online/hybrid mark · state`.
  2. **D13-R2.** A second line exists only for **an alert that needs an action** (pay, mark the attendees, refund), in the `fire` colour. The alert is read from the open `ActionItem` of that subject (D14-H8, DEC-203); «пауза» and «Перенесено» are slot state, derived from Scheduling, and are not actions.
  3. **D13-R3.** One state on the right. Priority: now/paused → «yours» (booked, in the queue, attended) → capacity (5/8, Повно) → past. Capacity wording follows §6d.
  4. **D13-R4.** Up to **two marks** beside the state (20px circle, outlined): `₴` green — paid; `₴` terracotta — payment pending; `А` — membership; `+2` — queue. The same marks appear in rows with a person.
  5. **D13-R5.** A past row is muted (opacity 0.6, unless it has an alert); a cancelled one is struck through; a moved one shows the struck-through time plus the alert «Перенесено на …».
  6. **D13-R6.** A host's past class shows the state «N присутні».
  7. **D13-R7.** Screen and sheet titles are Cormorant 24px (`--display`, DEC-194); the title of a filter card is 22px.
- Domain dependencies (not built; recorded, not decided here): «Перенесено на …» needs the **original start** of a published slot (`OriginalStart` or equivalent, set when the time of a published slot changes) — today only `ScheduleUpdated` exists; the online/hybrid mark and the «пауза» state depend on DEC-196 (Hybrid) and DEC-192 (Paused).
- Impacted Docs: `docs/ui/component-canon.md` §6, `docs/ui/components/FlowFeedItem/spec.md`, `docs/ui/components/CalendarDayRow/spec.md`.
- Next Action: implementation issue «Feed row status system»; Scheduling Task for the original start.

## DEC-202
- Title: Layers are glass; the primary action is tinted glass; no solid fill anywhere; the dock sits above the sheets; the theme background is a vertical gradient (D13 groups L and T)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-L1…L7, D13-T1…T2; transfer ruling: «tinted glass replaces the filled primary everywhere, including the public §3a».
- Supplemented: **Supplemented by DEC-289 (D31-T1, T4):** the light `take` is `#58733a` and the hover `--take-hi` is `#4f6a33`; the primary action stays tinted glass.
- Owner: Danylo
- Related: #7286, #7304, #6670, DEC-189, DEC-195, DEC-187, `docs/ui/component-canon.md` §0, §3, §3a, §4d, `docs/ui/design-tokens.md`
- Context: Q45 («no `Filled` controls») left two fills in the canon: the named exception §3a (the filled public primary, #6670) and the translucency rule of §0 that did not say what a layer over content is made of.
- Decision:
  1. **D13-L1. The dock is above the sheet** (sheets z27/28, dock z29/30 — as in code). **DEC-189 item 1, which said «dock → sheets» bottom to top, was wrong against the code and is corrected here.**
  2. **D13-L2. Class sheet:** the event cover (or a gradient) with the studio logo plate; a statistics strip drawn as graphics (capacity dots, price, format mark); rows «преподаватель» and «студія»; one line of cancellation terms.
  3. **D13-L3. «Пауза» is a dock key of the host's slot sheet** (DEC-192 F2), not part of editing the class. Editing the class is the wizard (DEC-204). This confirms DEC-192 F2 and A3's «Pause stays a dock key»; it does not change A3.
  4. **D13-L4. Layer rule:** everything lying over content — dock, sheets, FAB, fan — is **glass**: a translucent surface tone + `backdrop-filter: blur(18px) saturate(1.15)` + a 1px border + a soft shadow. There are no solid coloured plates. Component-canon §0 law 2 («no `box-shadow` for depth») keeps governing zones in the page's flow; the soft shadow belongs to layers over content only.
  5. **D13-L5.** A sheet is a gradient of the bottom tone of the background (`#f4eee4 → #ece3d2` light, `#2c2b24 → #211f1a` dark), a top border, no «white plate». The scrim is lighter (≈50%) with a 2px blur.
  6. **D13-L6. The main action is tinted glass:** green ≈40% + 14px blur + a 1px light border. **A solid fill is not used anywhere** — this replaces the filled public primary of component-canon §3a (#6670) and the «no fills except §3a» wording of §0/§3. Neutral glass and a fill were rejected.
  7. **D13-L7.** Active states: a dock key — a light underlay (`ink` 7%); a FAB with an active narrowing — glass + a 1.5px green outline (not a dark circle).
  8. **D13-T1.** The background is a vertical gradient. Light: `#d2c2a4 → #e4d9c4 (36%) → #f0e8da`. Dark: olive `#2f3727 → #22231d → #1a1915`.
  9. **D13-T2.** The application header is translucent with a 12px blur.
- Supersedes (in part): component-canon §3a and #6670 (the filled public primary → tinted glass); DEC-189 item 1 (the order). DEC-195 item 2 «no `Filled` controls» **stands and is extended** — it is not replaced.
- Impacted Docs: `docs/ui/component-canon.md` §0, §3, §3a, §4d, §9; `docs/ui/design-tokens.md` (glass and gradient tokens); `docs/ui/page-canon.md` §1.
- Next Action: implementation issue «Design tokens: glass layer, sheet gradient, theme gradients, tinted-glass primary».

## DEC-203
- Title: Navigation — dock Актуальне · Календар · Меню · Профіль, start on Актуальне; the role is a filter, not a mode; a space is a place; the menu is a screen (D13 group N)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-N1…N9 (revised the same day: four-key dock, start on «Актуальне»); `decisions-D14-canvas-wave2.md` D14-H7…H11 (source, order and visibility of «Потребує дії», no counter on «Актуальне»); `decisions-D15-canvas-wave3.md` D15-S1 (the tab order); transfer rulings of the same day.
- Owner: Danylo
- Related: #7286, #7304, #6944, #6368, #7053, #6926, DEC-186, DEC-188, DEC-195, DEC-198, `docs/ui/components/FlowDock/spec.md`, `docs/ui/page-canon.md` §1, §5
- Decision:
  1. **D13-N1.** The phone dock is **Актуальне · Календар · Меню · Профіль** — four keys. «Профіль» is added as a fourth key next to «Актуальне» (an addition to #6944, which had moved «Профіль» out of the dock; «Актуальне» stays a key). The 3-key variant without «Актуальне» (D13-N4) is rejected.
  2. **D13-N2.** The start screen is **Актуальне**: at the top **«Потребує дії»** — one row is one action, with a tinted pill on the right — and under it the feed of classes of all roles. page-canon §5 («Актуальне is the home landing», #6368) stands unchanged; this decision only adds the «Потребує дії» block. The block is fed by the open actions in Notifications (item 11).
  3. **D13-N3.** The avatar leaves the application header; the «Профіль» key (a disc with the initial) does its job. **This supersedes DEC-198 (I11) items 1–2 and DEC-195 item 1 (Q40, the header avatar disc).** The substance of DEC-198 item 2 (the account menu lives in the profile) stands via N7.
  4. **D13-N5. The role is a filter, not a mode.** There is no global role switch (the pill leaves the header; the role is not moved into «Профіль»). The personal surfaces — Календар and Актуальне — show everything together; «Роль» (Викладаю · Мій простір · Відвідую) is a filter category. **`FlowRoleBadge` is retired; DEC-198 item 3 and #7053 («the role switch stays in the top bar») are superseded.**
  5. **The entity is in the URL, not the role** (owner ruling). `/profile` is the person; `/p/<teacher>` is the teacher's public page; the studio's public page (#6926) has its own address. «Мій публічний профіль →» in «Профіль» leads to the teacher's page; «Публічна сторінка простору» is a row of the space group in the menu. **DEC-186 I2 is restated:** «a host opens the studio page from Меню → Мої простори» (instead of «facet decides: host → the studio»).
  6. **D13-N8.** A space is a place: Меню → «Мої простори» → the space (**Оплати · Розклад · Абонементи**, fixed order, «Розклад» the default — D15-S1, DEC-215). Above the tabs are the space's logo and name; a tap goes back to the menu. An owner of several spaces sees several rows.
  7. **D13-N9.** «Меню»: Моє (Навчання · Обране) · Мої простори (+ «Створити простір») · Викладання (Публічна сторінка · Виплати) · Інше (Налаштування). «Актуальне» is not in the menu — it is a dock key. The student tabs «Обране · Актуальне · Навчання» as a mode are removed.
  8. **Activation rows live in the menu until the thing is created** (owner ruling): «Додати своє приміщення» (D16-E3, DEC-223; it was «Відкрити студію») in «Мої простори» while the user has no space at all (the permanent row «+ Створити простір» stays); «Стати викладачем» in «Викладання» while the user is not a teacher. A row disappears once the space or the teacher role exists. They are **not** moved into «Профіль».
  9. **D13-N6.** Theme (Як у системі / Світла / Темна) and language (Українська / English) are in «Профіль»; the row «Вигляд» is removed from «Налаштування».
  10. **D13-N7.** «Профіль» holds: avatar, name, «Мій публічний профіль →», appearance, notifications, security, «Вийти».
  11. **D14-H7. The source of «Потребує дії» is the open actions in Notifications.** An action is a notification with an open action — an `ActionItem`: type, recipient, a reference to the subject (slot, booking, payment, message), deadline, `VisibleFrom` (the moment it becomes visible), status `open / done / expired`, `ITenantOwned`. A handler of a domain event creates it; a resolution event or the deadline closes it. **Two screens from one source:** «Потребує дії» = the recipient's open actions; «Вхідні» = all the recipient's notifications, where a closed action is shown as an informational row (D14-I2).
  12. **D14-H8.** The alert line of a row (D13-R2: «відмітьте присутніх», «оплатіть», «поверніть оплату») is read from the same open `ActionItem` by its subject reference — it is not computed separately. «Пауза» and «Перенесено» are the state of a slot, not an action, and stay derived from Scheduling (DEC-201).
  13. **D14-H9.** Order in «Потребує дії»: by deadline; for an equal deadline by the class time, as the feed below it.
  14. **D14-H10.** The «Актуальне» dock key has no counter — the screen opens first. A counter exists only on «Вхідні».
  15. **Boundaries.** Modules reach `ActionItem` only through domain events and BuildingBlocks contracts; the creating and resolving handlers are composed in the Web layer, as `WaitlistPromotedNotificationHandler` is today. The read is scoped by the recipient's refs (every scheme that identifies the actor), not by the reader's tenant claim — the rule of the personal inbox since #2673.
  16. **D14-H11. The visibility rule.** The «Відмітити» `ActionItem` is created when the class opens (`ActOccurrenceOpened`) with `VisibleFrom = ExpectedEndAt`; the read returns only open items with `VisibleFrom ≤ now`, with no special case in the query, so the same rule serves payment reminders. A mark made during the class from the slot sheet resolves the item (`OccurrenceSealed`) before it becomes visible. The open question «when does the mark action appear» of #7311 is closed by this item.
- Supersedes (in part): #6368 («Меню» as a launcher sheet; its home landing and key «Актуальне» stand); #7053 (role switch); DEC-198 items 1–3; DEC-195 item 1; DEC-186 I2 (host → studio). Extends #6944 (adds «Профіль» as a key). DEC-186 item 12 (destinations) is unchanged: «Стрічка» is «Актуальне», a dock key.
- Open (not decided here): how the session's active facet (`ActiveFacetState`) feeds authorisation once there is no switch — policies already check by organiser on the page (DEC-186 risks); the replacement of the facet in the session is an implementation question for the navigation issue.
- Event pairs for `ActionItem` (measured in code 2026-10-12; D14 §7 item 5 corrected where it named `AttendanceMarked`):
  - «Відмітити»: `ActOccurrenceOpened` (opened by the clock — `ClassLifecycleService`, 5-minute poll — and carrying `ExpectedEndAt`) → resolved by `OccurrenceSealed`; expires at the occurrence timeout (`ExpectedEndAt` + 24h grace + 1h, `OccurrenceTimeoutPolicy`). **`AttendanceMarked` is not used:** it is the backward-compat republish of the frozen legacy record (DEC-145). Needs no new event.
  - «Повернути»: `PaymentRefundOwed` → resolved by `PaymentRefunded` / `PaymentRefundedManually`; no deadline (nullable). Needs no new event. The event carries the payment and order, not the slot — the Web handler adds the slot reference for D14-H8.
  - «Взяти місце»: `WaitlistPromoted` (carries `PromotionExpiresAtUtc`) → expires by `WaitlistPromotionExpired`; **resolution is missing** — a promoted entry can leave the state only by expiring back to the queue, and no accept or decline command or event exists. Domain Task.
  - «Оплатити»: **no event carries a pay-by deadline** — it is not stored; two workers derive it (`PaymentExpiryWorker` from the attempt, `PaymentReminderSweeper` from the class start). Resolved by `PaymentCompleted` / `PaymentAccepted`, lapsed by `PaymentExpired`. Domain Task.
  - «Відповісти»: **no source** — Messenger holds bindings only and there is no conversation model; the type is outside the first slice and D14-S2 stays deferred (D14 §7 item 6).
- Impacted Docs: `docs/ui/components/FlowDock/spec.md`, `FlowAccountMenu`, `FlowRoleBadge` (retired), `RoleFacetMenu`, `LauncherSheet` (becomes the Меню screen), `docs/ui/pages/workspace/spec.md`, `docs/ui/page-canon.md` §1/§3/§5/§5a, `docs/ui/sitemap.md`, `docs/architecture/notification-architecture.md` (ActionItem).
- Next Action: implementation issues «Phone navigation + ActionItem» (#7311), «Menu screen + space as a place» (#7312), «Role as a filter» (#7314); domain Tasks for the missing events (waitlist offer resolution, pay-by deadline).

## DEC-204
- Title: Creating and editing a class is one five-step wizard with a draft on every step; the form-control vocabulary has three types and no pills (D13 group W)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-W1…W5; transfer rulings of the same day.
- Supplemented: **Supplemented by DEC-285 (D29-K6):** the wizard has only the server draft; the component draft store does not duplicate it.
- Supplemented: **Supplemented by DEC-274 (D26-K7):** step 1 carries the collapsed block «Додатково» with the optional field «Що взяти з собою».
- Superseded: **Superseded in part by DEC-249 (D21-O1, O2):** item 6 — the organiser is a row «Організатор» with the sheet «Хто організовує», not an underlined segment. **Supplemented by DEC-250 (D21-P):** item 8 — «перше безкоштовне» and the payment terms live on the slot.
- Owner: Danylo
- Related: #7286, #7304, DEC-172, DEC-186 (I4), DEC-187 (A3), DEC-192, DEC-195, DEC-196, `docs/ui/component-canon.md` §4a-event, `docs/ui/redesign/briefs/I4-event-form.md`
- Decision:
  1. **D13-W1.** The form «Нове заняття» is replaced by a **wizard of five steps**: 1 «Що за заняття» (organiser, type, discipline, title, cover) → 2 «Коли» (date, start, duration, repeat) → 3 «Де» (format, hall, link) → 4 «Хто й скільки» (teacher, seats, price, «перше безкоштовне», queue, memberships) → 5 «Перевірка» (cover preview + five rows with «Змінити»).
  2. **D13-W2.** Step header: «Нове заняття · крок N з 5», a progress of five segments (a tap jumps to a step), the step title in Cormorant 24.
  3. **D13-W3. Dock:** step 1 «Скасувати · Чернетка · Далі»; steps 2–4 «Назад · Чернетка · Далі»; step 5 «Назад · Чернетка · Створити». **«Чернетка» is on every step.**
  4. **D13-W4. Editing is the same wizard.** It opens on the overview (step 5, the title is the class title): dock «Скасувати · Зберегти». «Змінити» opens a step: dock «Назад · Зберегти». No progress bar and no «Чернетка» in edit mode. Hint: a change of time, place or price notifies the booked.
  5. **D13-W5. Control vocabulary — three types, no pills:** a single choice of 2–4 short options is an underlined segment (organiser, format, duration, repeat, date strip); a value from a long list is a pick row «label · value · ›» (type, discipline, start, teacher, hall); on/off is a switch. Pill chips remain only for multiple choice in filter cards.
  6. **Organiser:** the control stays «Організатор» and returns to the underlined segment (W5); the `OptionPicker` of DEC-195 item 2 is withdrawn for it.
  7. **Domain direction for the draft (owner ruling; Scheduling Task, not built):** `ScheduleSlot.CreateDraft` with a minimal set (owner + title); the full invariants of `Create` are enforced when booking is opened (`OpenBooking`, today's Draft → BookingOpen transition). No separate store of wizard drafts. Hybrid and Paused remain DEC-196 / DEC-192 (steps 3a/3b).
  8. **Domain dependencies of step 4 and the sheet (not built, recorded):** «перше безкоштовне» and the cancellation terms were not found in Scheduling; whether Booking, Payments or Memberships own them is to be settled in the wizard issue — the UI does not implement them before the domain does.
- Supersedes (in part): DEC-187 A3 (the dock vocabulary «create: Скасувати · Створити / edit: Скасувати · Зберегти» → W3/W4); DEC-195 item 2 for the organiser («`OptionPicker`»); DEC-172 item 1 is amended — the two-segment control is rendered as an underlined segment per W5 and no longer as an `OptionPicker`; DEC-186 I4 («one form») becomes «one wizard».
- Impacted Docs: `docs/ui/component-canon.md` §2, §4a, §4a-event; `docs/ui/components/EventCreateModeSwitch/spec.md`, `docs/ui/pages/practitioner/events/**`, `docs/ui/pages/admin/schedule/**`, `docs/domain/commands-and-queries.md` (when the Task lands).
- Next Action: implementation issue «Event wizard»; Scheduling Task «Slot draft».

## DEC-205
- Title: The settings screen has no subtitle (D13-S1)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-S1.
- Owner: Danylo
- Related: #7286, #7304, DEC-203 (N6), `docs/ui/page-canon.md` §5b
- Decision:
  1. **D13-S1.** «Налаштування» has no subtitle; it goes straight to groups of rows (label · hint · chevron). The row «Вигляд» is not there (DEC-203 N6).
- Impacted Docs: `docs/ui/page-canon.md` §5b, `docs/ui/pages/settings/spec.md`.
- Next Action: with the «Profile screen» issue.

## DEC-206
- Title: The public teacher page `/p` — full-bleed hero, transparent header, guest sign-in only on action (D13 group P, A8)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-P1…P6, D13-A8; transfer ruling on the header search.
- Refined: **Refined by DEC-238 (D19-S5, S2):** the header of `/p` carries only «Поділитися» (no search) and a space's sections are tiles. **Superseded in part by DEC-242 (D19-F1):** item 5 and item 6 — the bell «Стежити» and the action in the sign-in sheet are «В обране».
- Owner: Danylo
- Related: #7286, #7304, #6926, DEC-185, DEC-191, DEC-202, `docs/ui/redesign/briefs/D-01-public-showcase.md`
- Decision:
  1. **D13-P1.** A full-screen hero photo (the main photo), page dots at the top.
  2. **D13-P2.** The header is transparent over the photo: only the wordmark + search + share. **Removed:** EN|UA, the theme switch, «Увійти», the chip «Викладачі». **The search is global — over teachers and spaces** (aria-label «Пошук викладачів і просторів»); it is not a schedule filter, so **DEC-185 item 3 («a profile has no filter») stands.**
  3. **D13-P3.** On the right, round 48px section buttons (glass) with plates: Розклад 9 · Про мене i · Галерея 4 · Зв'язок @.
  4. **D13-P4.** Bottom-left: avatar 52, eyebrow «ВИКЛАДАЧ · МІСТО · N РОКІВ», the name in Cormorant 40, meta (disciplines · N classes), followers.
  5. **D13-P5.** At the bottom — the pill «Записатися / найближче — <день>, <час>» (tinted glass, DEC-202 L6) + a round bell «Стежити».
  6. **D13-P6.** A guest on `/p`: language and theme come from the device. Sign-in appears only on an action («Записатися», «Стежити») as a sheet «Записатися до <імʼя>»: Google · Телефон або e-mail · Ключ доступу; UA/EN at the bottom.
  7. **D13-A8.** From 1024px: the photo on the left (46%), on the right the name, section tabs instead of round buttons, the schedule at once, «Записатися» (tinted glass) + the bell at the bottom.
- Supersedes (in part): DEC-191 where it describes the foot action as a filled key (now tinted glass); `docs/ui/page-canon.md` §8a «public header» wording for `/p`.
- Impacted Docs: `docs/ui/page-canon.md` §8a, `docs/ui/redesign/briefs/D-01-public-showcase.md`, the public-profile spec.
- Next Action: implementation issue «Public `/p` v3.1 hero».

## DEC-207
- Title: One breakpoint scale 600 / 768 / 1024; list + detail from 768; the calendar has three views from 768 and two on a phone (D13 group A)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D13-canvas-wave1.md` D13-A1…A4, A6, A7, A9; transfer rulings of the same day.
- Supplemented: **Supplemented by DEC-280 (D27-W1):** the wide-screen layout of the people and inbox surfaces (a rail, a list, a right panel).
- Owner: Danylo
- Related: #7286, #7304, DEC-188, DEC-189, DEC-203, `docs/ui/component-canon.md` §4d, §5, §6b, `docs/ui/page-canon.md` §2, §4, §5b
- Decision:
  1. **D13-A1. One scale (owner ruling):** < 600 phone; 600–767 the phone model (column up to 640, the sheet 600px centred); ≥ 768 list + detail (tablet portrait, tablet landscape, desktop); ≥ 1024 wide. **The centred dialog breakpoint 640 → 600; the settings breakpoint 880 → 768** (from 768 settings are list + detail). The popovers and `InstallPrompt` are already at 768.
  2. **D13-A2.** List + detail: the sheet becomes a panel on the right; the list stays visible and the selected row is highlighted. Contextual dock keys (Пауза, Змінити, Записатися…) are a glass action bar at the bottom of the panel.
  3. **D13-A3.** From 768 the navigation is a vertical glass rail on the left: at the top the wordmark and «Вхідні»; at the bottom, bottom-up: **Меню** (the lowest, like «Пуск») · **Календар** · **Актуальне** · **Профіль**.
  4. **D13-A4.** From 768 the menu is a panel next to the rail, opening from the bottom: «Шукати в усьому», Моє, Мої простори (with quick links **Оплати · Розклад · Абонементи · Учні · Магазин**, D15-S1/S6, DEC-215/216), Викладання, Інше. On a phone the menu is a screen.
  5. **D13-A6.** Calendar from 768: a switch **Список · Тиждень · Місяць**, default **Тиждень** (this changes DEC-188 B12 for ≥768). Week — an hour grid 07–22; the left edge of an event is the role (green — викладаю, grey — мій простір, outline — відвідую); a «now» line; the state in the top-right of the block. Month — up to 3 events per cell + «+N ще».
  6. **D13-A9.** Calendar on a phone: **Тиждень · Місяць**; there is no separate «Список» — the week is the list, and **B12 («the first non-empty») on a phone is replaced by «Тиждень, scrolled to today»**. Month — a compact grid (46px rows), up to three role dots under the date (same colours, outline — відвідую), today a filled circle, past days muted. Under the grid — the list of classes from the selected day.
  7. **D13-A7.** The wizard from 1024: three columns — a clickable list of steps · the step's fields · a live card preview; the actions are a glass bar at the bottom.
- Supersedes (in part): DEC-189 C4 (880 → A5/768); DEC-188 B12 (calendar); DEC-188 B1 on a phone (three views → two); component-canon §4d «from 640px» → 600; page-canon §5b rule 5 «≥880» → 768.
- Open: swipe rules for rows (D13 §10, deferred beyond wave 1; conflict with the ring's horizontal swipe to be checked).
- Impacted Docs: `docs/ui/page-canon.md` §2/§4/§5b, `docs/ui/component-canon.md` §4d/§5/§6b, `docs/ui/pages/calendar/spec.md`, `docs/ui/pages/settings/spec.md`.
- Next Action: implementation issues «Adaptive layouts», «Calendar views».

## DEC-208
- Title: The action row — one row, one action, a tinted pill on the right, details in the sheet (D14 group G)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D14-canvas-wave2.md` D14-G1…G4.
- Owner: Danylo
- Related: #7286, #7324, DEC-201, DEC-202, DEC-203, DEC-209, DEC-210, DEC-214, `docs/ui/component-canon.md` §6
- Decision:
  1. **D14-G1. One row is one action.** A round type mark (36 px, outlined; terracotta — urgent, green — an offer, neutral — information) · the time or who · what. There is no second line.
  2. **D14-G2.** The accent is only the action: a tinted pill on the right (green ≈16% + a 1px border, the `tint` / `tintBd` tokens of DEC-217). With no action the right side holds the time. The action is one short word or sum: «Відмітити», «Взяти місце», «450 ₴», «Відповісти».
  3. **D14-G3.** Details are in the sheet on a tap (from 768 in the panel on the right, D13-A2), never in the row.
  4. **D14-G4.** Text in a people row is only for exceptions («вперше», «250 ₴ не оплачено»); the normal state is a mark (₴ / А / terracotta ₴) and a switch.
- Relation to DEC-201: R1 is the feed row (time · title · teacher · state); G1 is the row of an action list («Потребує дії», «Вхідні», the space's «Потребує дії»). The two share the pill and the 36 px mark vocabulary; they are not merged.
- Impacted Docs: `docs/ui/component-canon.md` §6, `docs/ui/pages/me/notifications/spec.md`, `docs/ui/page-canon.md` §5.
- Next Action: the row is built once in «Актуальне: Потребує дії» (#7311) and reused by «Вхідні» and the space actions.

## DEC-209
- Title: «Актуальне» — «Потребує дії» above the feed of all roles; the role is a caption; an empty block collapses (D14 H1–H6, H11)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D14-canvas-wave2.md` D14-H1…H6, H11. D14-H7…H10 are in DEC-203 items 11–15; H11 is item 16 there.
- Supplemented: **Supplemented by DEC-265 (D22-R1, R2):** an `ActionItem` carries a class of urgency and a response deadline.
- Refined: **Refined by DEC-230 (D17-L1):** item 5 — the feed of a student carries no payment marks; an exception is written as text on the right.
- Owner: Danylo
- Related: #7286, #7324, #7311, DEC-203, DEC-201, DEC-208, `docs/ui/page-canon.md` §5
- Decision:
  1. **D14-H1.** Structure: the title «Актуальне» → the block «Потребує дії · N» (rows by DEC-208) → the feed of classes of all roles by day (the D13-R1 row).
  2. **D14-H2.** Action types: mark who came (a past class with no marks), take a seat from the queue (freed, held until a deadline), pay (before a deadline), answer a message. Order by deadline (D14-H9, DEC-203).
  3. **D14-H3.** The role in the feed is a caption after the title: «ви ведете» / the space's name / the teacher's short name. There are no role marks.
  4. **D14-H4.** Empty state: the block collapses into one row «✓ Нічого не чекає на вас»; the feed stays. A completed action shows in the feed («записано» + a payment mark); there is no success screen. The first-visit variant is DEC-219.
  5. **D14-H5.** A user with one role (a student) sees the same screen without «ви ведете»; the feed rows carry payment marks.
  6. **D14-H6.** From 768 the action is highlighted in the list and opens in the panel on the right; the list stays visible (D13-A2).
  7. **D14-H11 (the rule of visibility).** The «Відмітити» `ActionItem` is created when the class opens (`ActOccurrenceOpened`) with `VisibleFrom = ExpectedEndAt`; the query returns only open items with `VisibleFrom ≤ now` and has no special case. The rule is general (payment reminders use it too). A mark made during the class from the slot sheet closes the item before it becomes visible. Recorded in DEC-203 item 16.
- Open question closed: in #7311 «when does the mark action appear» — by D14-H11.
- Impacted Docs: `docs/ui/page-canon.md` §5, `docs/ui/components/FlowDock/spec.md`, `docs/ui/pages/workspace/spec.md`, brief A-10.
- Next Action: #7311 (navigation and the UI), blocked by the ActionItem Feature.

## DEC-210
- Title: «Вхідні» — the history of events by day, an action only while it is current (D14 group I)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D14-canvas-wave2.md` D14-I1…I4.
- Refined: **Refined by DEC-262 (D24-I1):** «Вхідні» have two tabs — «Повідомлення» (conversations) and «Події» (this history of events).
- Owner: Danylo
- Related: #7286, #7324, DEC-203, DEC-208, DEC-209, `docs/ui/pages/me/notifications/spec.md`, `docs/architecture/notification-architecture.md`
- Decision:
  1. **D14-I1.** History of events by day, rows by DEC-208: «Ірина М. оплатила · 11:52», «Mat Pilates · місце для вас → Взяти місце».
  2. **D14-I2.** An action shows only while it is current; after it is done or expired the row becomes informational (the time on the right). The source is the same `ActionItem` as «Потребує дії» (DEC-203 item 11).
  3. **D14-I3.** Unread is a dot on the type mark; there is no bold. «Позначити все прочитаним» is in the title.
  4. **D14-I4.** «Вхідні» opens from the header icon (phone) / the rail (from 768); no dock key is active. Agrees with D13-N3.
- Impacted Docs: `docs/ui/pages/me/notifications/spec.md`, `docs/ui/page-canon.md` §1/§5, brief F-15.
- Next Action: the Feature «Вхідні: історія подій з дією в рядку».

## DEC-211
- Title: «Хто прийшов» — marking attendance with a switch, taking payment on the spot, a walk-in with a booking (D14 group T)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D14-canvas-wave2.md` D14-T1…T5; owner rulings of 2026-10-12 on the domain (item 6).
- Owner: Danylo
- Related: #7286, #7324, DEC-145, DEC-203, DEC-208, DEC-209, `docs/ui/pages/admin/attendance/spec.md`, `docs/ui/components/DetailSheet/spec.md`
- Decision:
  1. **D14-T1.** Opens from «0 / N відмітити →» in the slot sheet and from the «Відмітити» action. Title «Хто прийшов», the counter «4 з 6» on the right.
  2. **D14-T2.** Row: avatar · name (+ «вперше» for a first visit) · payment mark · the «присутня» switch (D13-W5).
  3. **D14-T3.** Present without payment → under the row the alert «250 ₴ не оплачено» and the action «Прийняти» (take payment on the spot).
  4. **D14-T4.** «+ Прийшла без запису» at the bottom of the list.
  5. **D14-T5.** Dock: «Назад · Усі прийшли · Готово»; from 768 the actions bar of the panel.
  6. **Domain (owner rulings 2026-10-12).** «Прийшла без запису» **creates a confirmed booking**, a presence mark and, when needed, an on-the-spot payment in one action; the invariant «a payment is always bound to a booking» stays. Measured in code: `RecordOfflinePaymentCommand` exists and is bound to a booking; `ActOccurrence.AttachConfirmedWalkIn` creates a part without a booking; there is no bulk mark and no «first visit» read. Domain Tasks: `MarkAllPresent` (P1), walk-in with booking and payment on the spot (P1), «first visit» (P3).
  7. The «present» mark closes the «Відмітити» `ActionItem` through `OccurrenceSealed` (`AttendanceMarked` is the legacy republish, DEC-145).
- Impacted Docs: `docs/ui/pages/admin/attendance/spec.md`, `docs/ui/components/DetailSheet/spec.md`, `docs/ui/component-canon.md` §4d.
- Next Action: the Feature «Хто прийшов»; domain Tasks above.

## DEC-212
- Title: The student's payment — a short sheet with a list of ways (D14 group P)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D14-canvas-wave2.md` D14-P1…P3.
- Refined: **Refined by DEC-241 (D19-M3):** the applicability of a plan to a class type is a set of areas (`PlanScope`), not one flag.
- Refined: **Refined by DEC-230 (D17-K1…K5):** item 1 — the eyebrow with the deadline becomes the colour of a value row; the sheet follows the short-sheet rule.
- Owner: Danylo
- Related: #7286, #7324, DEC-202, DEC-208, DEC-213, ADR-0017, `docs/ui/components/PaymentDetail/spec.md`
- Decision:
  1. **D14-P1.** The sheet: an eyebrow with the deadline («Оплатіть до пт», terracotta) · the title · one line «day · time · teacher».
  2. **D14-P2.** The way is a radio list (Карткою · На місці · Абонемент) with the sum on the right. An unavailable way is muted with a one-phrase reason («не діє на майстер-класи»).
  3. **D14-P3.** Dock: «Назад · Оплатити 450 ₴» (the sum is in the key). Cancellation terms are in the class sheet (D13-L2), not in the payment.
- Domain (measured 2026-10-12): the pay-by deadline is not stored (#7323); a membership's applicability to a class type does not exist in Memberships (the visit is consumed at seal, not at booking) — Task P3; until it exists the way is never muted for that reason.
- Impacted Docs: `docs/ui/components/PaymentDetail/spec.md`, `docs/ui/component-canon.md` §4d, brief A-41.
- Next Action: the Task «Оплата учнем: шторка способу оплати».

## DEC-213
- Title: Short confirmation sheets — one choice or one input is a sheet, not a screen (D14 group S)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D14-canvas-wave2.md` D14-S1…S3.
- Supplemented: **Supplemented by DEC-282 (D28-T2):** at a lost last seat the main key is «Стати в чергу · ви N-а».
- Refined: **Refined by DEC-230 (D17-K5):** item 1 — «Місце тримаємо до 18:00» becomes a value row with a coloured value; no eyebrow.
- Owner: Danylo
- Related: #7286, #7324, #7322, DEC-202, DEC-208, `docs/ui/component-canon.md` §4d
- Decision:
  1. **D14-S1. Take a seat from the queue.** Eyebrow «Місце тримаємо до 18:00» · the title · a time line · a choice row «Оплата: А Абонемент · залишиться 2 ›». Dock: «Назад · Відмовитись · Взяти місце».
  2. **D14-S2. Reply to a message.** Sender and time · the quote (Cormorant 22) · what it refers to · the field «Ваша відповідь». Dock: «Назад · Надіслати». **Deferred:** there is no conversation model in Messenger or Notifications (bindings only; DEC-123/124).
  3. **D14-S3. Rule:** an action that needs one choice or one input is a short sheet, not a separate screen.
- Domain: the seat has a deadline (`WaitlistPromoted.PromotionExpiresAtUtc`) but no accept or decline (#7322, P1).
- Impacted Docs: `docs/ui/component-canon.md` §4d, brief A-41.
- Next Action: the Task «Шторки «Взяти місце» та «Відповідь»», blocked by #7322; «Відповісти» deferred.

## DEC-214
- Title: Row swipes — a left swipe only, at most two keys, the same actions are always in the sheet (D15 group W)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D15-canvas-wave3.md` D15-W1…W7; closes the deferred point of D13 §10.
- Owner: Danylo
- Related: #7286, #7324, #7315, DEC-201, DEC-202, DEC-208, DEC-217, `docs/ui/component-canon.md` §6
- Decision:
  1. **D15-W1.** A swipe is only an accelerator: left only, at most two keys; the same actions are always available in the sheet or the panel.
  2. **D15-W2.** Keys are tinted tiles (radius 14, 4 px gap): green `tint` — a positive action, always first; terracotta ≈16% — a destructive one, always confirmed by a sheet; `keyOn` — a service one. The open row gets the `bgBot` background.
  3. **D15-W3.** One open row at a time; a tap outside closes it.
  4. **D15-W4. Host:** not marked → «Відмітити»; paused → «Продовжити»; draft → «Опублікувати»; full → «Черга»; open → «Записати учня · Скасувати».
  5. **D15-W5. Student:** booked, not paid → «Оплатити · Скасувати запис»; booked and paid → «Скасувати запис»; queued → «Вийти з черги».
  6. **D15-W6.** «Вхідні»: «Прочитано · Сховати». A row that already has an action button (D14-G2) is not replaced by a swipe.
  7. **D15-W7.** Conflict with the ring's horizontal swipe: the row reacts only after a threshold on the row itself — an implementation acceptance criterion.
- Domain (measured 2026-10-12): «Опублікувати» needs `ScheduleSlot.CreateDraft` (#7306); «Продовжити» needs `Paused` (#7309); «Вийти з черги» works from Queued only; «Сховати» (notification hide) does not exist — Task P3.
- Impacted Docs: `docs/ui/component-canon.md` §6, `docs/ui/pages/me/notifications/spec.md`, brief A-10.
- Next Action: extends #7315 (the row status system); the keys that need a missing domain action are shown when the data and the action exist.

## DEC-215
- Title: The space has three tabs in a fixed order «Оплати · Розклад · Абонементи»; the summary is a graphic; the space's «Потребує дії» (D15 S1–S5)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D15-canvas-wave3.md` D15-S1…S5; owner ruling of the same day: the order of D15-S1 prevails, D13-N8 and DEC-207 A4 are brought to it.
- Refined: **Refined by DEC-268 (D25-O1):** the chip row of a space starts with «Огляд» (Огляд · Оплати · Розклад · Абонементи · Учні · Магазин).
- Refined: **Refined by DEC-235 (D18-H4):** the tab «Оплати» carries the switch «Від учнів · Оренда»; the three tabs and the summary of a tab stay.
- Owner: Danylo
- Related: #7286, #7324, #7312, DEC-203, DEC-207, DEC-208, DEC-216
- Decision:
  1. **D15-S1.** The tabs are a fixed order **«Оплати · Розклад · Абонементи»**; the active tab is larger and darker and its position does not change. **«Розклад» is the default.** **This changes D13-N8 (DEC-203 item 6) and D13-A4 (DEC-207 item 4), which listed «Розклад · Оплати · Абонементи»**; those records are edited in place.
  2. **D15-S2.** At the top of each tab a summary as a graphic without an explanatory text. Оплати: the week's sum (Cormorant 34) and bars by day, today a saturated `take`. Абонементи: three numbers «Активні · Закінчуються · На паузі»; «закінчуються» in terracotta.
  3. **D15-S3.** The space's «Потребує дії» follows D14-G1. Оплати: «Нагадати» (not paid), «Повернути» (a refund is owed). Абонементи: «Продовжити» (expiring). The source is `ActionItem` (DEC-203 item 11).
  4. **D15-S4.** A payment row: time · who · for what · a method mark (К — card, М — on the spot, ↩ — to be refunded) · the sum on the right. A refunded or to-be-refunded sum is struck through. A day header carries the day's sum on the right.
  5. **D15-S5.** A membership row: avatar · name · dots by the number of visits (grey used, green left) · the term next to it, terracotta when soon. Plans: name · price · the А mark with the number of holders; «+ Новий план» in the section header.
- Domain (measured 2026-10-12):
  - «Повернути»: `PaymentStatus.RefundOwed`, `RefundOwedAt`, `RefundPaymentCommand`, events `PaymentRefundOwed` → `PaymentRefunded` / `PaymentRefundedManually`. D15 §4 item 2 names `RefundIssued`; that is a typo for these two real events (owner ruling).
  - «Нагадати»: only the automatic `PaymentReminderSweeper` exists; a manual host command with an `ActionItem` of the host is a Task (P1).
  - «Закінчується»: `GetExpiringInWindowAsync` by date and `RemainingVisits` exist; the rule «≤ 1 visit or ≤ 7 days» and «Продовжити» do not — Task (P3).
  - «На паузі» is `MembershipStatus.Suspended`.
- Impacted Docs: `docs/ui/page-canon.md` §5, `docs/ui/pages/admin/payments/spec.md`, `docs/ui/pages/admin/memberships/spec.md`, `docs/ui/pages/workspace/spec.md`.
- Next Action: the Features «Вкладки простору: Оплати» and «Вкладки простору: Абонементи»; #7312 gets the order.

## DEC-216
- Title: «Учні» and «Магазин» are sections of the space outside the tabs; «Досягнення» is personal (D15 S6–S9)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D15-canvas-wave3.md` D15-S6…S9; owner rulings of the same day: «Учні» replaces the working list «Люди / Контакти» of a space.
- Supplemented: **Supplemented by DEC-287 (D30-S1…S4):** the cell «Магазин» shows the payment state of a new order and «Видати» with the payment in one step.
- Supplemented: **Supplemented by DEC-277 (D27-S3, K5):** the segments are by attendance, mutually exclusive, one constant of 30 days.
- Supplemented: **Supplemented by DEC-271 (D25-S):** the section «Учні» opens the student card.
- Owner: Danylo
- Related: #7286, #7324, #7312, #7313, DEC-188, DEC-193, DEC-203, DEC-215
- Decision:
  1. **D15-S6.** «Учні» and «Магазин» are sections of the space outside the tabs. The entry is the quick links in Меню → Мої простори: **«Оплати · Розклад · Абонементи · Учні · Магазин N»**. There are three tabs and only the daily ones. Refines D13-N9.
  2. **D15-S7. «Учні»:** three numbers «Ходять · Нові · Зникли»; «Давно не були» (days in terracotta) + «Написати»; «Усі · за останнім візитом» — avatar · name (+ «нова») · marks А / ₴ · the last visit on the right. Filter: Стан, Абонемент.
  3. **D15-S8. «Магазин»:** «Нові замовлення» (number · who · what) + «Видати»; «Товари» — a 48 px thumbnail · name (+ «залишилось N» in terracotta at low stock) · price. «+ Додати» in the section header.
  4. **D15-S9. «Досягнення»** is personal: Меню → Моє → Досягнення (after Навчання, Обране). The streak of weeks is a number (Cormorant) + 12 bars. Badges 64 px in a 3×N grid: earned — a tinted circle with a `take` outline, not earned — dashed and muted 45%. Refines D13-N9 / D14.
  5. **Owner ruling: «Учні» replaces the working list «Люди / Контакти» for a space.** These are clients — who attends, new, who disappeared. Staff and access (teachers, administrators) stay in Налаштування → Доступи. **DEC-188 B9 and DEC-193 G3 are superseded in the client-list part.**
- Domain (measured 2026-10-12): no «last visit» read and no «not seen for N days» query (derivable from `ParticipantPart` + `OccurrenceSealed`) — Task P3, the threshold is fixed in the domain (the mock shows 30+); `Product.StockCount` exists, a «low» threshold and an order «issued» state do not (`OrderStatus` Pending / Confirmed / Cancelled) — Task P3; `AchievementType` exists (`TenBookings`, `TenAttendances`, `FivePayments`), a weekly streak does not — Task P3. A UI shows an element only when its data exists. «Написати» has no messaging path (DEC-123/124): the action is deferred like D14-S2.
- Superseded: **DEC-188 B9 and DEC-193 G3 in part** (the list of a space's clients).
- Impacted Docs: `docs/ui/pages/admin/crm/spec.md`, `docs/ui/pages/admin/shop/spec.md`, `docs/ui/pages/admin/gamification/spec.md`, `docs/ui/page-canon.md` §5, brief C-18.
- Next Action: the Features «Учні», «Магазин», «Досягнення».

## DEC-217
- Title: Tinted glass tokens `tint` / `tintBd`; two tints, not one (D15 group T)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D15-canvas-wave3.md` D15-T1…T2; owner ruling: two tints (`take-glass` and `tint`/`tintBd`).
- Refined: **Refined by DEC-289 (D31-T1, K2):** the tints of the light theme derive from `rgba(88,115,58,…)`, the hue of the new `take` `#58733a`.
- Refined: **Refined by DEC-238 (D19-B1):** item 1 — the tinted pill inside sheets is stronger (0.24 / border 0.6 light; 0.24 / 0.62 dark); a dock-less sheet has a `take` main button.
- Refined: **Refined by DEC-247 (D20-A1):** item 4 (D15-S9) — the streak and the badges are shown in Меню → Моє → «Навчання», there is no separate screen «Досягнення».
- Owner: Danylo
- Related: #7286, #7324, #7310, DEC-202, DEC-208, DEC-214, `docs/ui/component-canon.md` §9
- Decision:
  1. **D15-T1.** The tinted glass of D13-L6 and D14-G2 gets its own tokens `tint` / `tintBd`. Light: `rgba(110,140,74,0.16)` / `rgba(94,122,63,0.35)`. Dark: `rgba(159,187,124,0.16)` / `rgba(159,187,124,0.42)`. Without them the action button is lost on the olive background.
  2. **Two tints, two jobs.** `--take-glass` (≈40% + blur, D13-L6) is the primary action over a photo or a screen; `tint` / `tintBd` (16% + border) are the pills of rows and the swipe keys. The §9 table lists both.
  3. **D15-T2.** All wave-2 screens were checked in the dark theme on the same D13-T1/L4 tokens; there are no other differences.
  4. The dark base `rgb(159,187,124)` is to be checked against the dark `--take` in #7310; the values here are decided, the token names are proposed.
- Impacted Docs: `docs/ui/component-canon.md` §9 (the value table); `design-tokens.md` is a pointer only until `radzen-theme.css` carries the values (`DesignTokenDocFidelityGuardTests`).
- Next Action: extends #7310 (tokens).

## DEC-220
- Title: Premises and hoteling model — the host owns the physical place; the operating mode; online is a class format; an away class has no space; the priority is hoteling and online (D16 M1–M5)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-M1…M5 (v2.1).
- Owner: Danylo
- Related: #7286, #7325, DEC-094, DEC-107, DEC-109, DEC-163, DEC-222, DEC-229, `docs/domain/place-characteristics-schema.md`
- Decision:
  1. **D16-M1.** The host is the owner of a physical place — a studio, a hall, a classroom, a coworking, an office — that provides the place and its conditions for classes. The kind of place is descriptive and does not affect the operating mode.
  2. **D16-M2. Operating mode:** «Оренда погодинно» (hoteling, the default) · «Свій розклад» · «Обидва» (own schedule plus free hours for rent). In «Обидва» the own schedule has priority (D16-R6).
  3. **D16-M3. Online is a class format, not a type of space.** The teacher chooses it at step «Де» → Формат (Офлайн / Онлайн / Онлайн + офлайн). Hybrid is `ClassFormat.Hybrid = 2` (#7308).
  4. **D16-M4. An away class is an event without a space.** The place of a class is a hall of a space **or** «Інше місце»: an address or a landmark plus a point on the map. Online is the third format.
  5. **D16-M5.** The product priority is **hoteling and online**; they come first in the choices. **The default format is derived from the context:** a class in a hall → Офлайн; a teacher with no place → Онлайн.
- Measured in code 2026-10-12: a venue-less slot (`HallId` null, `GeoLocation`, `Location`) exists but is practitioner-owned only; a tenant-owned slot requires a hall; an Online slot forbids a hall, an address and a GPS point (INV-SCH-010); `Tenant` has name, slug, address, locality, coordinates, no kind and no mode.
- Consistent with DEC-094 (the teacher is the customer, the studio rents space, the event's owner takes the payment); adds no new owner of money.
- Impacted Docs: `docs/ui/page-canon.md` §5, `docs/domain/place-characteristics-schema.md`, briefs A-02/D-31.
- Next Action: domain Tasks of DEC-228/229; epic #7209 is extended, not duplicated.

## DEC-221
- Title: Monetisation is a subscription with quotas, no percentage — the quota of halls for rent; supplements DEC-094 (D16 M6, M7)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-M6, M7 (v2.1) and the owner's answers of the same day.
- Supplemented: **Supplemented by DEC-284 (D28-Q1):** the quota of halls for rent is shown at the creation of a hall.
- Refined: **Refined by DEC-231 (D17-Q1):** item 3 — `QuotaKind.OnlineClassesPerMonth` is `OnlineClassesPerWeek`.
- Owner: Danylo
- Related: #7286, #7325, DEC-093, DEC-094, DEC-096, DEC-098, DEC-222, DEC-228, `src/BuildingBlocks/.../Entitlements/IProEntitlementQuery.cs`
- Decision:
  1. **D16-M6.** Monetisation is a subscription with quotas and no percentage. The platform is a tool: it takes no share of rent or of sales and does not move the money of rent. **This supplements DEC-094 rules 5 and 6 and DEC-096; it does not revoke them.** Rent is **hourly and fixed**; «Частка від продажів» and a mixed model are **not built at all** (they would require observing the teacher's revenue, which DEC-094 rule 5 rules out).
  2. **D16-M7. The quota of halls for rent.** The tariff is one — Pro (**DEC-093 is unchanged**). Without a subscription: **1 hall** may be rented out; with Pro: no limit. The row in the wizard and in «Правила оренди»: «Залів для оренди · 1 з 1 · Pro — без ліміту»; a Pro user has no row. **The numbers are configuration**, not constants in code. A ladder of tariffs, if it ever appears, is a separate DEC and does not touch the domain.
  3. **The contract.** `IPlanQuotaQuery.LimitAsync(subject, QuotaKind) → int?` in BuildingBlocks (`null` = no limit); `QuotaKind { RentableHalls, OnlineClassesPerMonth }`. Platform implements it and returns **only the limit** (a Pro subscription → `null`; none → the configured base limit; the subscription is read the way `IProEntitlementQuery.IsProAsync` reads it, plan-agnostic). **The consumer counts**: Leasing counts the halls with `RentalTerms.IsRentable` of the tenant; Scheduling counts the online slots of the owner (DEC-222). Platform cannot read their tables (modules reference only BuildingBlocks), and no counter store is added — a count is a `COUNT`.
  4. **Subject.** Halls — the host's tenant (DEC-094 rule 7 reads the owner of the event; here the owner of the hall). Online — the owner of the slot (DEC-163 item 5).
  5. **Errors.** `platform.quota_exceeded.rentable_halls` and `platform.quota_exceeded.online_classes`. The other Pro gates (online payments, the widget, the shop, the feed) do not change and keep `platform.pro_required`.
  6. **Lapse.** A lowered quota or a lapsed Pro stops **new** use and honours what exists: rented halls with confirmed requests stay, existing online classes stay bookable (the rule of DEC-163 item 6).
  7. **The rent in the UI is text, not a payment:** «600 ₴ залу напряму». `RentCharge.Settled` is set by the host by hand (DEC-096).
- Supplements: **DEC-094 rules 5, 6** (the model is hourly only; the monetisation is the quota) and **DEC-096**.
- Impacted Docs: `docs/domain/decision-log.md` DEC-094 (a «Supplemented by» line), `docs/architecture/` (entitlements), `docs/ui/page-canon.md` §5.
- Next Action: Tasks «Platform: IPlanQuotaQuery and limits from configuration» (P1), «Leasing: quota of halls on IsRentable» (P1).

## DEC-222
- Title: Online by quota instead of a Pro gate — 4 online classes a month without Pro; revises DEC-163 for online only (D16 M8)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-M8 (v2.1) and the owner's answers of the same day.
- Superseded: **Superseded in part by DEC-231 (D17-Q1, Q5):** items 1, 3 and 5 — the quota is **1 online class a week** (the week of the start, in the owner's time zone), a series is checked for every week, a hybrid class counts. Items 2, 4, 6, 7 stand.
- Owner: Danylo
- Related: #7286, #7325, #6978, #7308, DEC-163, DEC-093, DEC-221, `CreateScheduleSlotCommand`, `CreateSlotSeriesCommand`
- Decision:
  1. **Online is available to everyone within the quota of the tariff.** Without Pro: **4 online classes a month**, by the month of the class's **start**; with Pro: no limit. The number is configuration (DEC-221).
  2. **Subject — the owner of the slot** (as DEC-163 item 5): the studio when the slot is studio-owned, the practitioner otherwise; never the caller.
  3. **Where it runs.** The first guard of the create handlers (the place of `EnsureOwnerIsProAsync`), asking `IPlanQuotaQuery` for the limit and counting the owner's online slots of that month. A **series** is checked for **every month of its window**; a recurring template is checked when an occurrence is materialised.
  4. **Over the quota:** a new class and the materialisation of a template are refused with `platform.quota_exceeded.online_classes`; existing classes and bookings stay (DEC-163 item 6 is kept as it was).
  5. **Month boundaries** are those of the owner's time zone (the studio's `TimeZoneId`; a practitioner with no studio — the platform default zone); a cancelled class is not counted.
  6. **Default format.** The format is chosen from the context (DEC-220 M5); no default format or link is stored by this decision.
  7. **Open (recommendation, confirmed in the Task):** the gate on **saving a default** online format or link (`SetTenantClassDefaults`, `SetPractitionerClassDefaults`, DEC-163 item 5) — a default is not a class and counts nothing; recommended: lift the gate there and count each created class.
- Revises: **DEC-163 item 5 (the Pro gate) and item 6 (what lapses)**, for online only. The rest of DEC-163 (the link, who sees it, it never travels, capacity, repair, attendance) stands.
- Superseded: DEC-163 items 5–6 in part, by this record.
- Impacted Docs: `docs/domain/decision-log.md` DEC-163, `docs/ui/pages/events` create form copy («Online — Pro» lock, DEC-195/#7170).
- Next Action: Task «Scheduling: online quota instead of EnsureOwnerIsProAsync» (P1).

## DEC-223
- Title: Entry and first launch — the phone is the main door, the first screen is «З чого почнемо?», «Стати викладачем» is one sheet, an empty state has one action (D16 group E)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-E1…E5.
- Refined: **Refined by DEC-240 (D19-R2, R3):** item 1 for a guest — name and phone in one sheet, a payment choice, the consent line.
- Owner: Danylo
- Related: #7286, #7325, #7311, #7312, DEC-203, DEC-206, DEC-209, `docs/ui/pages/onboarding`, `docs/ui/pages/activate`
- Decision:
  1. **D16-E1.** The main door is the **phone** (a number is needed for a booking anyway); the second is the access key (passkey). Google and e-mail are folded into «Інші способи». The same shape is «Вітання» and the guest sign-in sheet on `/p`. **Refines D13-P6.**
  2. **D16-E2. «Вітання»:** the wordmark, one phrase, the ways to sign in, UA · EN at the bottom; no header and no dock.
  3. **D16-E3.** The first sign-in is «Актуальне» with no data: the title «З чого почнемо?» and three paths — «Знайти заняття поруч» · «Стати викладачем» · «Додати своє приміщення». The block disappears after the first booking or the first class. **Refines D14-H4; and D13-N9 / DEC-203 item 8: «Відкрити студію» → «Додати своє приміщення»** (the activation row in «Мої простори»).
  4. **D16-E4. «Стати викладачем»** is one sheet: what you teach · the address of the public page (the check «вільна ✓») · where.
  5. **D16-E5.** An empty state: a dashed circle with a mark, one phrase, at most one action («Розклад порожній → Створити перше заняття»; «Усе прочитано» — none).
- Measured in code 2026-10-12: phone sign-in, phone OTP (`PhoneOtpPurpose`, including `UnauthenticatedBooking`) and passkey endpoints exist; this is the order and the layout in the UI only.
- Edited in place: DEC-203 item 8 and #7312 (the activation row «Додати своє приміщення»).
- Impacted Docs: `docs/ui/page-canon.md` §5, briefs D-18, D-31, `docs/ui/components/FlowEmptyState/spec.md`.
- Next Action: the Feature «Вітання, перший вхід, «Стати викладачем» і порожні стани».

## DEC-224
- Title: Creating a premises is a five-step wizard; every term is set at creation; «Правила оренди» is only for editing (D16 group S)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-S1…S6 (v2.1).
- Supplemented: **Supplemented by DEC-284 (D28-Q1, Q2):** the quota of halls for rent is shown on step 5; «Без оренди» creates the hall without renting.
- Owner: Danylo
- Related: #7286, #7325, #7317, DEC-204, DEC-220, DEC-221, DEC-225, DEC-227
- Decision:
  1. **S1 «Ваше приміщення»:** the kind (a choice row: студия / зал / класс / коворкинг / офис) and the segment «Хто проводить заняття» (the mode, DEC-220 M2) with a one-line explanation.
  2. **S2 «Як вас знайти»:** logo, name, the page address (`flowos.in.ua/s/…`, the check «вільна ✓»), city.
  3. **S3 «Умови».** **У приміщенні** (switches): emergency power (with a note: generator / EcoFlow, hours of reserve), internet without power, shower, changing room, mats and props, no steps, **можна з дітьми**. **Поруч** (rows with a distance): metro, parking.
  4. **S4 «Під час тривоги»:** the shelter (a distance or «у будівлі»). The rule: «Пауза й укриття» (default) / «Продовжуємо на місці» / «Скасовуємо». The threshold: «Якщо довша за 45 хв → переносимо, оплата зберігається». The rule is visible to students before booking.
  5. **S5 «Умови оренди»:** the model is only «Погодинна оренда · без комісії» (a line, not a choice); the row «Залів для оренди у вашому тарифі» (the quota, DEC-221); the hour price and the evening price; «Безкоштовно для» — a list of teachers by agreement; confirmation Автоматично / Вручну; free cancellation (24 h). The caption: «Викладач платить вам напряму. FlowOS не бере відсоток — лише тариф.» The last dock key is «Створити». No revenue share, no mixed model.
  6. **S6. Principle:** all the terms of the relations and the settlements are set in the creation form; the sheet «Правила оренди» (W4-02) is for editing later.
- Form law: the wizard follows DEC-204 (steps, draft on every step, control vocabulary W5, from 1024 three columns).
- Impacted Docs: `docs/ui/page-canon.md` §5/§5b, `docs/ui/component-canon.md` §4a-event, brief C-01.
- Next Action: the Feature «Візард приміщення (5 кроків)».

## DEC-225
- Title: Hoteling surfaces — «Зали» inside «Розклад», «Запити на оренду», «Знайти зал», the rental sheet (D16 group R)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-R1…R6 (v2.1).
- Refined: **Refined by DEC-235 (D18-H1):** item 3 — the `ActionItem` «Підтвердити оренду» is closed by `HallRentalConfirmed`, `HallRentalDeclined` or `HallRentalCancelled`.
- Refined: **Refined by DEC-230 (D17-K5):** item 5 — the rental sheet follows the short-sheet rule; the hour price already visible in the list is not repeated.
- Owner: Danylo
- Related: #7286, #7325, #7312, #7209, DEC-203, DEC-208, DEC-215, DEC-221, DEC-228
- Decision:
  1. **R1.** The space still has three tabs (DEC-215). Inside «Розклад» a switch **«Заняття · Зали»**.
  2. **R2. «Зали»:** under the day of the week — how many hours are free. For each hall a strip 07–22: free — `tint`, rented — `take`, own schedule — `ink3`; on the right the hour price and the evening price. No labels on the strip; details on a tap.
  3. **R3. «Запити на оренду»** follows D14-G1; the action is «Підтвердити»; with auto-confirmation there is no block. The source is `ActionItem` (DEC-203 item 11).
  4. **R4. A teacher:** Меню → Викладання → **«Знайти зал»**; the parameters «коли · на скільки · де»; below a list of free halls: preview, name, distance, key conditions (⚡, shelter); the hour price is the main action (a choice, not a payment); by agreement — «безкоштовно».
  5. **R5. The rental sheet:** the hall, the date, capacity, distance, the confirmation mode; the duration as a segment; the switch **«Одразу створити заняття»** (on by default) opens the wizard with the chosen hall and time. The dock key is **«Забронювати»**; the sum is in the time line: «600 ₴ залу напряму». A request records an **obligation** to the host, not a payment through the platform (DEC-094 rule 6).
  6. **R6.** «Свій розклад має пріоритет» — a rule of the premises in the mode «Обидва».
- Naming: «Забронювати» in the UI, `HallRentalRequest` in code (DEC-228) — the module `Booking` and the aggregate `Booking` are class bookings.
- Impacted Docs: `docs/ui/page-canon.md` §5, `docs/ui/pages/workspace/spec.md`, `docs/ui/pages/admin/schedule/spec.md`, brief A-02.
- Next Action: Features «Зали і Запити на оренду», «Знайти зал і шторка оренди»; blocked by DEC-228 Tasks and by the ActionItem Feature.

## DEC-226
- Title: Event wizard additions — practice parts, the place, the settlement with the space (D16 group W)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-W1…W3.
- Supplemented: **Supplemented by DEC-250 (D21-P1):** for the organiser «особисто» the row is «Оплата · Передоплата / На місці»; the row «Розрахунок із простором» stands for a space.
- Refined: **Refined by DEC-231 / DEC-232 (D17-Q2…Q4, O1):** the step «Де» for an online or hybrid class carries the «Ліміт» indicator, any link with a recognised platform, and «Активувати Pro» in the dock.
- Owner: Danylo
- Related: #7286, #7325, #7317, DEC-204, DEC-220, DEC-228, DEC-229
- Decision:
  1. **W1. A complex practice.** Step 1 shows «Складники практики» instead of one discipline: parts with a discipline, a leader and a duration (Віньяса 60 · Звукотерапія 20 · Чайна церемонія 30), the total on top, «+ Додати частину». **Refines D13-W1.**
  2. **W2. The place.** Step 3 «Де», with an offline format: the segment «У просторі · Інше місце»; «Інше місце» is a map with a point and the field «Адреса або орієнтир».
  3. **W3. The settlement.** Step 4 starts with the row «Розрахунок із простором»: the rent with a sum («залу напряму») or «Безкоштовно · погоджено» with the space's name.
- Impacted Docs: `docs/ui/component-canon.md` §4a-event, briefs B-01, I4.
- Next Action: extends #7317 (the wizard); blocked by the domain Tasks of DEC-229 (parts, ClassPlace) and DEC-228 (rent).

## DEC-227
- Title: Conditions and alarm are shown — the sheet badges, the shelter line, the terracotta banner (D16 group A)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` D16-A1…A2.
- Supplemented: **Supplemented by DEC-266 (D22-A1, D24-A1):** the alarm is shown as a quiet banner in «Актуальне», never as a notification.
- Owner: Danylo
- Related: #7286, #7325, #7316, DEC-201, DEC-224, DEC-229
- Decision:
  1. **A1.** In the class sheet: «у приміщенні» badges (generator · shower) and the line «Поруч: укриття 150 м · метро 400 м».
  2. **A2. During an alarm:** a terracotta banner above the feed («Тривога · 12:20 — Пауза · укриття 150 м» + «Маршрут»); the class is in the state «тривога» with the line «Тривога · продовжимо після відбою»; the booked get a notification with the route to the shelter.
- Domain (DEC-229): the alarm is a state distinct from a pause (`ScheduleSlotStatus.Alarm = 4`); the source of alarms is a separate integration Task; nothing is implemented by this decision.
- Impacted Docs: `docs/ui/component-canon.md` §4d/§6 (the row state), `docs/ui/page-canon.md` §1 (banners layer).
- Next Action: the Feature «Умови й тривога в шторці та в стрічці»; blocked by the alarm Tasks (P2).

## DEC-228
- Title: Hall rental in Leasing — `HallRentalRequest`, `RentalTerms` (hourly), hall occupancy, the rent charge and the free-cancel rule (D16 §6 items 1–4)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` §6 items 1–4 (v2.1); owner answers of the same day.
- Refined: **Refined by DEC-284 (D28-E1, E2, K15, K16):** the evening is a window «від–до» (18:00–22:00 by default), outside it the day tariff; the price is counted by the rental step, each step at the tariff of its hour.
- Superseded: **Superseded in part by DEC-237 (D18-C1, C3):** item 4 — the rent charge is raised **at `HallRentalConfirmed` on the window** (`OccurrenceRef = "rental-<id>"`), and the free-cancel rule runs on `HallRentalCancelled`; the `ScheduleCreated` path stays for grants without a request. Item 5 and item 3 are **Refined by DEC-235** (the `ActionItem` closing; `Pending` in the day of the hall).
- Owner: Danylo
- Related: #7286, #7325, #7306, #7322, DEC-094, DEC-096, DEC-098, DEC-221, DEC-225, `src/Modules/Leasing`
- Decision:
  1. **`HallRentalRequest`** (the UI says «Забронювати»; the name avoids `Booking`) — a **new aggregate in Leasing**: a teacher requests a window of a hall; `Pending → Confirmed / Declined / Cancelled`. On confirmation a **`HostLease` for the window** is created, so `RentCharge`, the authorisation to create a slot and the draft of a class (#7306) are reused. **`HostLeaseStatus` is not extended** (`Proposed` is host → teacher, the request is the other direction).
  2. **`RentalTerms`** — hourly only: the hour price, the evening price, Auto / Manual confirmation, the free-cancel hours, «Безкоштовно для» (a list of teachers); keyed by `TenantId` and an optional opaque `HallId` (the price is per hall, D16-R2); `IsRentable` counts against the quota (DEC-221).
  3. **Hall occupancy by the hour** (Free / OwnSchedule / Rented) and «free hours of the day» — a read in Scheduling (own slots by `GetOverlappingAsync(hallId)`; rented windows from the leased grants it already projects).
  4. **The rent charge.** As in code: a `RentCharge` is created at `ScheduleCreated` under a live lease, independent of bookings; an empty class that is not cancelled still owes. **New rule in `RentChargeOnClassCancelledHandler`:** a cancellation earlier than `FreeCancelHours` before the start → `Cancelled`; later → the obligation stays. «Безкоштовно для» → `Waived`. `Settled` is set by the host by hand; the platform moves no money (DEC-096).
  5. **Events:** `HallRentalRequested`, `HallRentalConfirmed`, `HallRentalDeclined`, `HallRentalCancelled`; a Web handler creates the host's `ActionItem` and the teacher's notification; the leased grant projection is the existing one.
  6. **Quota check** at `IsRentable` through `IPlanQuotaQuery` (DEC-221).
- Supplements: DEC-096 (the charge), DEC-098 (the lease). Unchanged: DEC-094 rules 5 and 6.
- Impacted Docs: `docs/architecture/` (Leasing), `docs/domain/aggregates.md`, `docs/domain/events.md`.
- Next Action: the P1 Tasks «Leasing: HallRentalRequest», «Leasing: RentalTerms (Hourly) and the free-cancel rule», «Scheduling: hall occupancy by the hour», «Leasing: the quota of halls on IsRentable».

## DEC-229
- Title: Premises descriptor, conditions, class parts, place, alarm — the domain additions of D16 (§6 items 5–11)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D16-premises-hoteling.md` §6 items 6–12 (v2.1); owner answers of the same day.
- Owner: Danylo
- Related: #7286, #7325, #7308, #7309, DEC-107, DEC-109, DEC-163, DEC-220, DEC-227
- Decision:
  1. **Platform: `PremisesKind` and `OperatingMode`** (`Rental = 0`, `OwnSchedule = 1`, `Both = 2`), city and slug (the address page). Persisted by ordinal where an enum; written out explicitly.
  2. **`Amenities` and `Nearby` live in the existing `PlaceCharacteristics`** (`ITenantOwned`, one per tenant, today only `DisciplinesWelcomed`) — not on `Tenant`. Amenities are flags with an optional note, including «можна з дітьми»; Nearby is a kind plus a distance or «у будівлі / у дворі». Two separate sets.
  3. **Scheduling: class composition** — a class is an ordered list of parts (discipline, leader, duration); today `ScheduleSlot` has one `Discipline` string and one `InstructorId`.
  4. **Scheduling: `ClassPlace`** — a tenant-owned slot may have an address and coordinates with no hall (`HallId` optional); the format is `InPerson / Online / Hybrid` (`Hybrid = 2`, #7308); the default format by context (DEC-220 M5). Online keeps INV-SCH-010 (no hall, address or GPS).
  5. **`AlarmPolicy` of the premises** (Pause / Continue / Cancel; a threshold → a move with the payment kept) and the slot status **`Alarm = 4`**, appended after `Paused = 3` (#7309); the enum is persisted by ordinal.
  6. **Attendance guard (owner ruling):** a class paused by an alarm does **not** go to `Abandoned` through `OccurrenceTimeoutPolicy`; an acceptance criterion of the alarm Task.
  7. **The external alarm source** is a separate integration Task; **nothing is implemented** here. An «alarm in the region» event will pause the affected classes, move them by the threshold and send notifications (the booked get the route, DEC-227).
  8. **Auth: nothing to build** — phone and passkey exist (DEC-223).
- Impacted Docs: `docs/domain/place-characteristics-schema.md`, `docs/domain/aggregates.md`, `docs/domain/events.md`.
- Next Action: the P2 Tasks of the plan; the `Alarm` value and the Attendance guard wait for #7309.

## DEC-230
- Title: The short sheet — one rule for the title block, the time line and fact rows; the student's feed without payment marks (D17 K1–K5, L1, L2)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D17-online-sheets.md` D17-K1…K5, D17-L1, D17-L2.
- Supplemented: **Supplemented by DEC-274 (D26-B1):** the sheet of a booked class follows K1–K4 with «Де», «Що взяти» and «Скасувати».
- Refined: **Refined by DEC-240 (D19-C4):** K4 has one exception — the consent line under the button of a public sheet.
- Refined: **Supplemented by DEC-245 (D20-T3):** a sheet that asks asks one question at a time and does not ask what is already known.
- Owner: Danylo
- Related: #7286, #7365, DEC-209, DEC-212, DEC-213, DEC-225, DEC-232, `docs/ui/component-canon.md` §4e
- Decision:
  1. **D17-K1. The title block.** The title (Cormorant 26) and under it **one** line «who / where» — the teacher or the space · the distance. No eyebrow above.
  2. **D17-K2. The time line** between two rules: on the left the interval «start – end» (Cormorant 32), on the right **one** clarification — the date, «сьогодні», or a countdown «через 12 хв». The duration is not written separately.
  3. **D17-K3. Fact rows.** Below, one row per fact «name · value» (at most 2–3), then a choice or a switch if one is needed. Urgency is carried by the **colour of the value** (terracotta «до пт», green «до 18:00»), not by an eyebrow.
  4. **D17-K4. No explanatory captions** under the rows. A fact that is already visible on the previous screen (the price of an hour, the capacity in the list of halls) is not repeated in the sheet.
  5. **D17-K5. Applied to** «Приєднатися», the hybrid booking, the hall rental, «Оплата», «Взяти місце». **Refines D14-P1 (DEC-212), D14-S1 (DEC-213) and D16-R5 (DEC-225)** — the eyebrow with the deadline of those sheets becomes the colour of a value row.
  6. **D17-L1. The student's feed has no payment marks.** The normal state is silent; an exception is written as text on the right («не оплачено», terracotta). **Refines D14-G4 / DEC-209 item 5 for a student.** In the host's lists («Хто прийшов», «Учні») the marks stay.
  7. **D17-L2.** The circle of the type in «Потребує дії» stays (D14-G1, DEC-208): ✓ mark, +1 seat, ₴ pay, ▶ join / open.
- Refines: DEC-209 item 5, DEC-212 item 1, DEC-213 item 1, DEC-225 item 5 (lines only; the source rows are not edited).
- Impacted Docs: `docs/ui/component-canon.md` §4e, §4d, §6; `docs/ui/page-canon.md` §5; `docs/ui/components/PaymentDetail/spec.md`, `docs/ui/components/DetailSheet/spec.md`; briefs A-10, A-41.
- Next Action: the Task «Короткі шторки за правилом K1–K4» and the Task «Стрічка учня без знаків оплати»; the sheets of #7352, #7353, #7361 follow the rule.

## DEC-231
- Title: Online quota by week — 1 online class a week without Pro, hybrid counts; replaces the month of DEC-222 (D17 Q1–Q5)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D17-online-sheets.md` D17-Q1…Q5 and the owner's answers of the same day.
- Supplemented: **Supplemented by DEC-261 (D23-K9):** the week Mon–Sun in the owner's time zone is one definition shared with the tariff screen.
- Owner: Danylo
- Related: #7286, #7365, #7340, #7341, DEC-093, DEC-163, DEC-221, DEC-222, DEC-229
- Decision:
  1. **D17-Q1. The unit is a week.** Without Pro: **1 online class a week** (the calendar week Monday–Sunday, by the **start** of the class). With Pro: no limit. Offline: always no limit. A **hybrid class counts** towards the quota. The number is configuration (DEC-221).
  2. **Week boundaries** are those of the owner of the slot's time zone: the studio's `TimeZoneId`; a practitioner with no studio — the platform default zone. A class on Sunday 23:30 local time belongs to that week whatever its UTC date is. A cancelled class is not counted.
  3. **D17-Q5. A series** is checked for **every week** of its window (D16 §6 item 5 was by months); a recurring template is checked when an occurrence is materialised.
  4. **The contract.** `QuotaKind.OnlineClassesPerMonth` becomes **`OnlineClassesPerWeek`** (the value is not shipped; nothing is persisted by ordinal yet). The count covers the owner's non-cancelled slots whose `Format` is `Online` or `Hybrid` in the week of the start. The error key stays `platform.quota_exceeded.online_classes`.
  5. **D17-Q2. The indicator «Ліміт»** sits to the right of the caption «Формат» on the step «Де», shown only when the format includes online. The dot is green — this week is free, terracotta — taken.
  6. **D17-Q3. The panel** (tap): «Без Pro · 1 онлайн на тиждень», the status «вільно / зайнято», a strip of the month's weeks (past — grey, current — highlighted, future — outline), the row «Pro — без ліміту. Офлайн — завжди без ліміту».
  7. **D17-Q4. A taken week → the dock shows «Активувати Pro»** instead of «Далі»; «Чернетка» stays. The user can change the date to a free week or the format to offline.
  8. **Unchanged from DEC-222:** the subject is the owner of the slot (item 2); the lapse rule (item 4); the open point on the gate for saving a default format (item 7) — and now a default of «Гібрид» counts the same way as «Онлайн».
- Supersedes (in part): **DEC-222 items 1, 3 and 5** (the unit and the month boundaries); **DEC-221 item 3** (`QuotaKind` name), and the number «4 a month» wherever it was repeated.
- Impacted Docs: `docs/domain/decision-log.md` DEC-221, DEC-222; `docs/domain/diagrams/08-platform.mmd` (a snapshot — regenerate with `flowos diagram generate`); `docs/ui/page-canon.md` §5; `docs/ui/component-canon.md` §4e.
- Next Action: Tasks #7340 (the contract and configuration) and #7341 (the count) are changed, no new Task; the Task «Індикатор «Ліміт» і «Активувати Pro»».

## DEC-232
- Title: Online class — any link with a recognised platform, «Приєднатися» as an action, the host's room screen (D17 O1–O4, O6)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D17-online-sheets.md` D17-O1…O4, O6 and the owner's answers of the same day.
- Supplemented: **Supplemented by DEC-273 (D26-C1, K2, K3):** «Приєднатися» in «Актуальне» is the countdown strip; before the window it reads «відкриється о HH:mm».
- Supplemented: **Supplemented by DEC-265 (D22-R2):** «Приєднатися» is the class of urgency «Зараз» (live, otherwise push).
- Owner: Danylo
- Related: #7286, #7365, #6978, #7308, #7349, DEC-163, DEC-203, DEC-208, DEC-226, DEC-230, DEC-233, `src/BuildingBlocks/.../Online/MeetingLink.cs`, `src/Web/FlowOS.Web/Booking/OnlineJoinClient.cs`
- Decision:
  1. **D17-O1. The room is any link** (Zoom, Google Meet, Teams, YouTube…). The validation of DEC-163 item 2 stands unchanged (https, no credentials, a DNS host, no IP and no private suffix) — it is the rule that makes «any link» safe. The platform is **recognised by the host** and shown under the field («Google Meet ✓») and to the student in the sheet.
  2. **The platform is derived, not stored.** `MeetingLink.Provider` is a computed property (`Zoom`, `GoogleMeet`, `Teams`, `YouTube`, `Other`), no column and no migration. Recognition is **display only**: it never accepts or refuses a link, and FlowOS still never fetches, unfurls or checks it (DEC-163 item 2).
  3. **The link is not shown.** To the student the link is not printed; it is the `href` of a visually hidden anchor that the dock key activates (as now, DEC-163 item 3). **A server-side handler runs first**: the Blazor handler of the key calls the join command (the booking is confirmed, the window is open, `OnlineJoined` is published), and only then JS opens the link. **No redirect endpoint.**
  4. **D17-O2. «Приєднатися» is an action in «Потребує дії»** (`ActionItem`, DEC-203 item 11): `VisibleFrom = start − 15 min`, it expires at the end of the class. For the host the same action is «Відкрити».
  5. **The two windows differ on purpose.** The link window of DEC-163 item 3 (`MeetingLinkUnlockLead`, **−30 min** … +2 h) stays in the domain: a participant may enter earlier from the class sheet. The **−15 min** is only the visibility of the action. The action never appears for a class whose link is not open.
  6. **D17-O3. The sheet «Приєднатися»** (DEC-230): «Ранкова віньяса / Марія Бондар» → «08:00 – 09:00 · через 12 хв» → the row «Google Meet · оплачено»; dock «Назад · Приєднатися».
  7. **D17-O4. The countdown «через N хв»** is shown only when the start is nearer than the person's threshold (DEC-234).
  8. **D17-O6. The host during an online class:** «Іде зараз · онлайн», three numbers «у кімнаті · записані · ще ні», a list with switches (the mark of DEC-233); dock «Назад · Відкрити кімнату». «У кімнаті» counts the participants who joined through FlowOS.
  9. **The action is created** when a booking on an online or hybrid class is confirmed, and closed by the end of the class or by the cancellation of the booking.
- Impacted Docs: `docs/ui/page-canon.md` §5; `docs/ui/component-canon.md` §4e; `docs/ui/pages/me/feed/spec.md`; briefs B-01, A-10.
- Next Action: the Features «Онлайн: «Приєднатися» / «Відкрити» в Актуальне + шторка» (blocked by the ActionItem Feature), «Візард «Де»: будь-яке посилання + розпізнавання платформи», the domain Tasks `MeetingLink.Provider` and «Вхід через FlowOS».

## DEC-233
- Title: Presence by joining through FlowOS is a self-attestation; the hybrid choice is made when booking (D17 O5, O7, O8)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D17-online-sheets.md` D17-O5, O7, O8 and the owner's answers of the same day.
- Owner: Danylo
- Related: #7286, #7365, #7308, #7346, DEC-145, DEC-163, DEC-229, DEC-232, `ParticipantPart`, `PresenceEvidence`
- Decision:
  1. **D17-O5. Joining through FlowOS is the participant's own word.** `OnlineJoined` makes Attendance call the same path as `ConfirmOwnPresence`: `SelfAttestedAt` is set and the evidence is `PresenceEvidence.SelfAttested`. **There is no new `CommitKind`** (it describes where a part came from — `Booked`, `WalkIn`, `HostAnchor` — not who says it was present).
  2. **The host arbitrates as for any self-attestation:** the switch of the host overrides it, `PresenceDisputed` stays as it is. The others are marked by the host with the switch.
  3. **Opening a link outside FlowOS creates no evidence** (the rest of DEC-163 item 9 stands).
  4. **D17-O7. Hybrid.** At booking a student chooses «У залі · N місць» or «Онлайн» (a segment). The row below changes: «Google Meet · посилання за 15 хв» / «Світлий зал · address». The format can be changed until the start.
  5. **Seats.** Seats in the hall are counted **separately**, only for the in-person mode; the online mode has no seat limit. The booking carries the mode (`AttendanceMode`: `InPerson = 0`, `Online = 1`, append-only), and the capacity check counts confirmed bookings of the in-person mode. Needs `ClassFormat.Hybrid` (#7308).
  6. **D17-O8. Recording of a stream is not made in this wave** (no such concept in the domain).
- Superseded: **DEC-163 item 9** in part — entering through FlowOS is a presence evidence of the kind «self-attested».
- Impacted Docs: `docs/domain/aggregates.md` (Booking, Attendance), `docs/domain/events.md` (`OnlineJoined`), `docs/ui/page-canon.md` §5.
- Next Action: the Feature «Гібрид: вибір формату при записі» and the domain Tasks «Вхід через FlowOS», «Attendance: відмітка за OnlineJoined», «Booking: AttendanceMode».

## DEC-234
- Title: A person's countdown threshold — `PlatformCountdownPreference` in Notifications (D17 O4)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D17-online-sheets.md` D17-O4 and the owner's answers of the same day.
- Supplemented: **Supplemented by DEC-273 (D26-C2, K12):** the default threshold is 60 minutes; one personal value for the countdown strip and for «Зараз».
- Supplemented: **Supplemented by DEC-267 (D24-N2):** the personal settings of notifications live in «Профіль → Сповіщення» with the quiet-hours exceptions.
- Owner: Danylo
- Related: #7286, #7365, DEC-232, `src/Modules/Notifications/.../PlatformQuietHours.cs`
- Decision:
  1. **The setting.** Профіль → Сповіщення → «Показувати відлік за»: 15 хв · **30 хв (default)** · 1 год · «Не показувати». It decides from how far before the start the countdown «через N хв» appears in the sheets and rows (DEC-232 item 7).
  2. **Where it lives.** A new aggregate **`PlatformCountdownPreference`** in Notifications, `IPlatformOwned`, keyed by `ActorId` — one per person, tenant-agnostic, after `PlatformQuietHours` (#2861). It stores the lead in minutes and a flag «off»; it carries no `TenantId`.
  3. **Not elsewhere.** Not in `PractitionerProfile` (not every role has one), not in `Tenant`, not as a `PlatformNotificationPreference` row (that is a type × channel switch, not a value).
  4. **It is a display setting only.** It does not change when the action appears (DEC-232 item 5) or when a reminder is sent.
- Impacted Docs: `docs/domain/aggregates.md` (Notifications).
- Next Action: the domain Task «Notifications: personal countdown threshold» (P3).

## DEC-235
- Title: The host side of a hall rental — the request as an action, the day of the hall, «Оплати → Оренда», the history rows (D18 H1–H6, domain items 1, 5, 6)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D18-rent-operations.md` D18-H1…H6, domain items 1, 5, 6 and §5 (C4, C5, C7, C8).
- Owner: Danylo
- Related: #7286, #7382, #7337, #7339, #7349, #7354, #7360, DEC-208, DEC-211, DEC-215, DEC-225, DEC-228, DEC-230
- Decision:
  1. **D18-H1. The request is an action.** «Підтвердити оренду» is an `ActionItem` of the host (DEC-208), created by `HallRentalRequested` and **closed by** `HallRentalConfirmed`, `HallRentalDeclined` or `HallRentalCancelled`. DEC-225 item 3 and DEC-228 item 5 created it but did not say when it closes. **No `ActionItem` is created for a settlement** (`RentCharge` Due): the charge is Leasing's own state and its events are not among the types of #7349.
  2. **D18-H2. The request sheet** follows the short-sheet rule (DEC-230): «Марія Бондар / Камерний зал · Віньяса» → «18:00 – 19:30 · ср, 14 жовт.» → «Оренда · 525 ₴»; dock «Назад · Відхилити · Підтвердити».
  3. **D18-H3. The day of the hall** (a tap on the hall's strip in «Зали»): the title «Камерний зал», «8 місць · 250 ₴ / год · вечір 350 ₴», a strip of the week's days with free hours, then rows by the hour — start and end on the left; «Хатха · свій розклад»; «Ірина К. · оренда · 500 ₴»; «Марія Б. · запит → Підтвердити»; «Вільно · 3 год» in green; dock «Назад · Правила». It is a **composition in Web, host view only**: occupancy from Scheduling (DEC-228 item 3) plus the `Pending` requests from Leasing and the amount of a rental. **There is no new projection** — a pending request is not a grant — and the public «Знайти зал» never shows a pending request (#7361).
  4. **D18-H4. «Оплати → Від учнів · Оренда»** is a switch **inside** the tab, like «Заняття · Зали» in «Розклад» (D16-R1). On top «Чекає 1 025 ₴» (Cormorant 34) and on the right «Жовтень, отримано 4 300 ₴». **Refines DEC-215** (the three tabs and the graphic summary of a tab stay).
  5. **D18-H5. «Отримано» lives only in «Оплати → Оренда»**, in the block «Потребує дії»: «пн 14:00 · Ірина К. · 500 ₴ → Отримано». It is **the host's mark only** — a teacher never sees it (`SettleRentChargeCommand` is already on the landlord's side). Rent settlements never reach «Актуальне»; only requests do.
  6. **D18-H6. The rows of the history:** the sum on the right; «безкоштовно» — a green word; «скасовано вчасно» — the sum struck through; «пізнє скасування» — terracotta text, the sum stays.
  7. **The list query** (domain item 6): `RentCharge` by the host's `TenantId` — Due / Settled / Waived / Cancelled / Due + late — with the sums «чекає» (Due) and «отримано за місяць» (Settled by `SettledAt`, the month in the studio's `TimeZoneId`); payer names are composed in Web (they live in Platform/Practitioner).
- Refines: DEC-215 (items about the tab «Оплати»), DEC-225 item 3 and DEC-228 item 5 (the `ActionItem` closing), DEC-228 item 3 (the day of the hall adds `Pending`) — lines only; the source rows are not edited.
- Impacted Docs: `docs/ui/component-canon.md` §4e; `docs/ui/page-canon.md` §5; `docs/ui/pages/admin/payments/spec.md`, `docs/ui/pages/admin/schedule/spec.md`; briefs A-02, A-10, A-41.
- Next Action: extend the Tasks #7337, #7339, #7349, #7354, #7360, #7361; the Task «Leasing: list of the host's rent charges with sums».

## DEC-236
- Title: The teacher side of a rental — cancel with consequences, move a class online, the cancellation reason «перенесено онлайн» (D18 T1–T7, C2, C6, C8, domain items 3, 4)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D18-rent-operations.md` D18-T1…T7, domain items 3 and 4, §5 (C2, C6, C8).
- Supplemented: **Supplemented by DEC-255 (D21-K10):** the free-cancel reason «перенесено онлайн» belongs to one family «заняття змінено хостом».
- Owner: Danylo
- Related: #7286, #7382, #7308, #7338, #7340, #7341, #7361, #7373, DEC-163, DEC-222, DEC-225, DEC-228, DEC-231, INV-SCH-010, INV-SCH-011, INV-SCH-012
- Decision:
  1. **D18-T1. Cancelling a rental shows its consequences before the action** (a short sheet, DEC-230): «Камерний зал / Простір Дихання» → «18:00 – 19:30 · сьогодні» → «Безкоштовне скасування · минуло» → «Залишиться до сплати · 525 ₴» (terracotta). While the free-cancel window is open the two rows are «Безкоштовне скасування · до 18:00 вчора» and no sum. Dock «Назад · Скасувати оренду» (terracotta); when no class stands inside, no segment is shown (D18-T3).
  2. **D18-T2. A class inside a rental asks for a choice:** the label «Вечірня віньяса · 6 записаних», the segment «Скасувати заняття · Перенести онлайн», under it «Записи · збережуться» (online) / «скасуються» (cancel). The default is «Перенести онлайн» **if the week is free within the quota** (DEC-231) **or the teacher has Pro**; otherwise the default is «Скасувати заняття» and «Перенести онлайн» leads to «Активувати Pro». With several classes in the window **the choice applies to all** (D18-T5).
  3. **D18-C2. `MoveOnline(link)`** — a **narrow exception to INV-SCH-011**: only `InPerson → Online`, only as part of cancelling a rental, only before the start, the slot not cancelled. It clears the hall, address and coordinates (INV-SCH-010), sets the link by the rules of `MeetingLink` (INV-SCH-012) and raises `ScheduleUpdated`. **The quota and the link are checked before the first step** of the operation. The edit form keeps `EnsureFormatUnchanged`.
  4. **D18-T4. `TenantId` of the moved slot does not change** (the bookings are CRM clients of the landlord). In the host's «Розклад» the slot stays with the mark «онлайн · не в залі»; in «День залу» and in the public «Знайти зал» the window is free again.
  5. **D18-C6. Bookings are kept**, and after the move **a student may cancel outside the cancellation window with a full refund** — a new cancellation reason «перенесено онлайн», modelled on `CancelBecauseClassCancelled`. The booked people are notified: **a consumer of `ScheduleUpdated` that notifies the booked** does not exist today and is its own Task.
  6. **D18-T6. The entry point** is the rental row in the teacher's «Актуальне» and the rental sheet after booking (D16-R5).
  7. **D18-T7. The order of the operation:** first the class (move or cancel), then `HallRentalCancelled`; both parts are idempotent, so a repeat after a failure is safe.
  8. **D18-C8.** «Is the week free» is the **same query** as the indicator «Ліміт» (#7373) — one read in Scheduling.
- Superseded: INV-SCH-011 (note, not an edit of the rule) — the exception of item 3.
- Impacted Docs: `docs/domain/invariants.md` INV-SCH-011 (note); `docs/ui/component-canon.md` §4e; `docs/ui/page-canon.md` §5; briefs A-10, A-41.
- Next Action: the Tasks «Scheduling: MoveOnline», «Booking: the cancellation reason «перенесено онлайн»», «Notifications: tell the booked a class moved online», «Web: cancel a rental in one operation»; extend #7361.

## DEC-237
- Title: The rent charge on the rental window, the free-cancel rule on `HallRentalCancelled`, the late-cancellation mark and the evening threshold (D18 C1, C3, LC, EV, domain item 2)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D18-rent-operations.md` §5 D18-C1, C3, LC, EV and domain item 2.
- Supplemented: **Supplemented by DEC-268 (D25-O4, K1):** a settled rent charge is part of the «надійшло» of a space, composed in Web.
- Supplemented: **Supplemented by DEC-255 (D21-K10):** the free-cancel rule is generalised to the family «заняття змінено хостом».
- Owner: Danylo
- Related: #7286, #7382, #7337, #7338, DEC-096, DEC-098, DEC-225, DEC-228, DEC-235, DEC-236, `src/Modules/Leasing`
- Decision:
  1. **D18-C1. The charge is on the window.** `RentCharge` is created at `HallRentalConfirmed` with `OccurrenceRef = "rental-<id>"`; the sum is the **snapshot of `RentalTerms`** at confirmation (1,5 h × 350 = 525 ₴). The path through `ScheduleCreated` (a charge per slot at the lease's `RateKopecks`) **stays for ordinary grants without a request**. A class inside a confirmed rental raises no charge of its own.
  2. **D18-C3. The free-cancel rule runs on `HallRentalCancelled`**, not on `ClassCancelled`: a cancellation earlier than `FreeCancelHours` before the start → `Cancelled`; later → the obligation stays; «Безкоштовно для» → `Waived`. Moving a class online raises no `ClassCancelled`, so it never touches the charge.
  3. **D18-LC. The late cancellation is a separate mark:** `LateCancelledAt` (nullable) and `LateCancellationReasonCode` on `RentCharge`; **the status stays `Due`**, so `Settle` and `Waive` keep working. A new event `RentChargeLateCancelled`. The mark survives `Settle` — the history shows «пізнє скасування» for a charge later marked «Отримано».
  4. **D18-EV. «Вечір з»** is set by the host in `RentalTerms`; **the default is 17:00**. It fixes the evening price threshold that D16 and DEC-228 left undefined; the price of a window is computed from it.
  5. **`RentChargeStatus`** stays append-only: no new value (Due = 0, Settled = 1, Waived = 2, Cancelled = 3).
- Superseded: **Superseded in part: DEC-228 item 4** — the moment the charge is raised (the window, not each slot) and the event the free-cancel rule listens to; the amounts, `Settle`/`Waive`/`Cancel` and «records only, Settled = the landlord attests» are unchanged.
- Impacted Docs: `docs/architecture/` (Leasing), `docs/domain/aggregates.md`, `docs/domain/events.md`.
- Next Action: extend #7337 and #7338; the Task «Leasing: RentCharge.LateCancelledAt and the charge on the window».

## DEC-238
- Title: The public page of a space `/s` — the shared base with `/p`, tiles by operating mode, the conditions line, the schedule with renters' classes (D19 S1–S8, B1, C6, C7)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D19-public-space.md` D19-S1…S8, D19-B1 and §5 (C6, C7, C9, C10).
- Refined: **Refined by DEC-289 (D31-T1, K2):** item 10 — the light values of the stronger tint (`rgba(110,140,74,0.24)` / `rgba(94,122,63,0.6)`) follow the new hue of `take`.
- Supplemented: **Supplemented by DEC-258 (D23-L2):** the flag «Показувати на сторінці» is edited in the leader's sheet in settings.
- Supplemented: **Supplemented by DEC-254 (D21-N3):** the flag «Показувати на сторінці» is defined there.
- Owner: Danylo
- Related: #7286, #7402, #7403, #7310, #7319, #7343, #7344, #7360, DEC-206, DEC-217, DEC-220, DEC-223, DEC-229, DEC-236
- Decision:
  1. **D19-S1. The same base as `/p`:** the photo of the premises over the whole screen; at the bottom the eyebrow «Студія · Поділ, Київ», the name (Cormorant 40), the disciplines, the conditions line; the main button and «В обране» (DEC-242).
  2. **D19-S5. The header of the public pages (`/p` and `/s`)** carries only «Поділитися» on the right — **no search** (the page is opened by a link and there is no return to a list). The gallery dots sit at the bottom of the photo above the name; a small «на flowOS» under the main button leads to the catalogue. **Refines DEC-206** (D13-P).
  3. **D19-S6. The logo of the space lives in the section sheets,** beside the name in the sub-title («ПД Простір Дихання»), not in the header and not over the photo. A teacher's page has **no avatar** — the photo on the background is the face.
  4. **D19-S7. One profile, the accent follows the operating mode (D16-M2, DEC-229):** «Оренда погодинно» → the main button «Знайти вільний час · сьогодні вільно 6 год · від 250 ₴» and the tiles Зали · Умови · Розклад · Викладачі; «Свій розклад» → «Записатися», no «Зали»; «Обидва» → «Записатися» and the tile «Зали». There is no separate page for a rental.
  5. **D19-S2. The sections are tiles in one row** above the main button: «Розклад 24 · Абонементи 3 · Умови · Зали 2 · Викладачі 6» (the number on top, the label under it, tinted glass); the set depends on the mode. A teacher's `/p` keeps the vertical fan on the right. **Refines DEC-206** for a space.
  6. **D19-S3. The conditions line under the name is chosen by the host:** up to 2 items of Amenities / Nearby, an **ordered** list of keys. The choice is the row «Під назвою на сторінці · до 2 ›» at the end of the step «Умови» of the premises wizard (and later in the space settings).
  7. **D19-S4.** «Зали» is shown to **all visitors** (the showcase of hoteling) and only if the space has halls for rent; «Абонементи» only if there are plans.
  8. **D19-S8 + D19-C6. The schedule of a space shows every class in the premises**, including a renting teacher's (the teacher leads, the place is the hall). **A renter's class moved online (DEC-236) is hidden from the public schedule** — it is not the space's offer; the public read carries the mark «не в залі». In the host's «Розклад» it stays with the mark (D18-T4).
  9. **D19-C7. The tile «Викладачі»:** teachers with a linked account and consent (DEC-032) **plus instructors whom the host marked «Показувати на сторінці»** (a flag on `StudioInstructor`, **off by default**; D21-N3). An instructor is only a name, without a link.
  10. **D19-B1. Actions in sheets read as buttons:** the tinted pill is stronger — light `rgba(110,140,74,0.24)` / border `rgba(94,122,63,0.6)`, dark `rgba(159,187,124,0.24)` / `rgba(159,187,124,0.62)`; the main button of a sheet without a dock (public pages) is a `take` fill with light text and a shadow. **Refines DEC-217** (D15-T1).
  11. **Domain (§3 items 1, 2, 2a, 3):** the highlight is stored with `PlaceCharacteristics` (#7344); the public read-model of a space is a **composition in Web** (name, slug, logo, locality, `OperatingMode`, the highlighted conditions, the counters of classes a week, plans, rental halls, teachers, «сьогодні вільно N год · від X ₴» for the rental mode); the public schedule reads by `TenantId` (a renter's slot carries the landlord's tenant) and **filters** `IncludeInPublicFeed`, `ByInvitation` and the moved-online mark; «Перше заняття · безкоштовно» is the **space's** offer (`TenantTrialPolicy`), not a per-visitor right.
- Refines: DEC-206 (items 1–6: header and tiles of a space), DEC-217 item 1 (the strength of the pill) — lines only.
- Impacted Docs: `docs/ui/page-canon.md` §5; `docs/ui/component-canon.md` §4e, §9; `docs/ui/pages/s/[Slug]/spec.md`, `docs/ui/pages/p/[slug]/spec.md`; briefs D-01, D-03.
- Next Action: the Tasks «Web: the public read-model of a space», «Scheduling: the public schedule — «не в залі» and renters' classes», the Feature «Public page of a space `/s`»; extend #7310, #7319.

## DEC-239
- Title: The section sheets of a space — schedule, plans, conditions, route, halls (D19 R1, R4–R7)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D19-public-space.md` D19-R1, R4, R5, R6, R7 and §3 items 5, 6.
- Owner: Danylo
- Related: #7286, #7402, #7403, #7338, #7344, #7361, DEC-220, DEC-225, DEC-228, DEC-230, DEC-238
- Decision:
  1. **D19-R1. «Розклад»:** a strip of the week's days (a dot — there are classes that day, the chosen day underlined), under it the classes of the day: «hour · name / who» and the action-price on the right («300 ₴», «безкоштовно» for the first, «Черга» when full). An online class names the platform («Google Meet») in the caption (DEC-232; the link is never public).
  2. **D19-R4. «Абонементи»:** name · what it covers (ink3) · the price as the action; at the bottom «Перше заняття · безкоштовно». A purchase leads to the sign-in by phone, then to the payment.
  3. **D19-R5. «Умови»:** the first row is the address («вул. Сагайдачного, 12 / Поділ · 2 поверх») with the action «Маршрут»; then the groups «У приміщенні» (a name and a note), «Поруч» (a distance), «Під час тривоги» (the rule and the threshold). Visible before booking (D16-S4).
  4. **D19-R6. The map only on demand:** «Маршрут» builds the route from the current position at once (the system maps open with the destination). There is no separate map on `/s`.
  5. **D19-R7. «Зали»:** preview · name · «N місць · вечір X ₴» · the price of an hour as the action; below «Підтвердження · вручну / автоматично» and «Безкоштовне скасування · за 24 год». The action leads to the sign-in, then to the rental sheet (D16-R5, DEC-225).
  6. **Domain (§3 items 5, 6):** `StreetAddress`, `AddressLocality`, `Coordinates` and `Telephone` already exist on `Tenant`; **an optional refinement of the address («2 поверх») is new** (P3); the route link is built in the UI (a geo URI or a maps link). The public list of plans is the existing read of `/s/{slug}/buy`; the public list of halls reads `RentalTerms` (#7338).
- Refines: DEC-230 (the sheets follow the short-sheet rule).
- Impacted Docs: `docs/ui/pages/s/[Slug]/spec.md`; `docs/ui/page-canon.md` §5; `docs/domain/aggregates.md` (Tenant address).
- Next Action: the Feature «Public page of a space `/s`» (sections), the Task «Platform: the address refinement».

## DEC-240
- Title: The guest booking sheet — name and phone in one step, a payment choice, the consent line (D19 R2, R3, C4, C5, §3 item 4)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D19-public-space.md` D19-R2, D19-R3 and §5 (C4, C5); owner ruling on consents (2026-10-12).
- Refined: **Refined by DEC-281 (D28-B1…B3):** the guest form has the account switch and the separate consent «Новини простору»; the line of consent names FlowOS terms and the privacy policy.
- Owner: Danylo
- Related: #7286, #7402, #7403, #7352, #7374, #1411, DEC-212, DEC-223, DEC-230, `src/Web/FlowOS.Web/Booking/PublicBookingGuestRegisterEndpoints.cs`
- Decision:
  1. **D19-R2. One sheet that shows everything needed** (the short-sheet rule): «Вечірня віньяса / Марія Бондар · Світлий зал» → «19:00 – 20:15 · пн, 12 жовт.» → «Оплата» (a radio: «Перше заняття · безкоштовно» / «Разово · 350 ₴» / «Абонемент · від 1 600 ₴») → the fields «Ім’я» and «Телефон» in one row. **The name is mandatory** — otherwise an account is created with the number in place of a name (the code already refuses a new account without one, `booking.guest_name_required`; one word is accepted).
  2. **The button names the consequence:** «Записатися безкоштовно» / «Записатися · 350 ₴» / «Обрати абонемент».
  3. **D19-C5. The order:** name + phone → a code by SMS (OTP, `UnauthenticatedBooking`) → an account → the booking → the payment. «Перше заняття · безкоштовно» is shown as a choice; **the right is checked after the OTP**, and when there is none the sheet shows the updated price before the confirmation. **Today the payment choice is not a parameter** (the trial and the membership are picked automatically): it becomes one — a Task, P1.
  4. **D19-R3.** For a signed-in user the name and phone fields are not shown, and a payment way that is not available is muted with the reason (D14-P2).
  5. **Consent (D19-C4).** The basis of the processing for a booking is **the performance of a contract** — **no checkbox**. Under the button one line-link: «Записуючись, ви приймаєте умови й політику» (to `/terms` and `/privacy`; both exist and are published). This is a **deliberate exception to D17-K4 for public sheets only**. Marketing mailings are a **separate explicit opt-in**, never part of this line.
  6. **Risk recorded:** whether Privacy v2 covers the processing of a guest booking is not confirmed — a note on #1411 (no separate Task).
- Refines: DEC-223 (D16-E1 — the sign-in of a guest), DEC-230 (the exception of item 5), DEC-212 (D14-P2 muting).
- Impacted Docs: `docs/ui/component-canon.md` §4e; `docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md`; `docs/ui/page-canon.md` §5.
- Next Action: the Task «Booking + Web: the payment choice of a guest booking»; the sheet follows #7374.

## DEC-241
- Title: What a plan covers — `PlanScope {Group, Individual, Online, EventsAndWorkshops, Offsite}` (D19 M1–M3, §3 item 7)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D19-public-space.md` D19-M1…M3.
- Owner: Danylo
- Related: #7286, #7402, #7403, #7333, DEC-212, DEC-222, `src/Modules/Memberships`
- Decision:
  1. **D19-M1.** When a plan is created the group «Діє на» is a set of switches: **Групові заняття · Індивідуальні · Онлайн · Майстер-класи й події · Виїзні заняття**. Group and individual exist in the product (today one flag, `CoversIndividualSessions`); the rest are new areas.
  2. **D19-M2.** The student sees the scope **in capitals under the plan's name** («ГРУПОВІ · ОНЛАЙН»); the same text is in the creation form («Учні побачать …»).
  3. **D19-M3.** At booking a plan that does not cover the class is muted with one phrase (D14-P2), e.g. «не діє на майстер-класи». **Refines DEC-212:** the applicability of a plan to a class type is now **a set of areas, not one flag**.
  4. **Domain (§3 item 7).** `PlanScope` replaces the flag; `CoversIndividualSessions` maps to `Individual`. The check at booking reads the **type and format of the class** from a contract of Scheduling (`ScheduleEventType`, `ClassFormat`); **«Виїзні» needs a class property that does not exist yet** (`ClassPlace`, #7346) and stays unavailable until then. A migration keeps every existing plan valid.
- Refines: DEC-212 (applicability) — a line only.
- Impacted Docs: `docs/domain/aggregates.md` (Memberships); `docs/ui/pages/admin/memberships/new/spec.md`.
- Next Action: the Task «Memberships: PlanScope»; extend #7333.

## DEC-242
- Title: The term for `FollowEdge` in the UI — «В обране» / «В обраному»; no notifications, «Підписка» is only a payment (D19 F1, F2)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D19-public-space.md` D19-F1, D19-F2 and §5 (C1, C8).
- Supplemented: **Supplemented by DEC-256 (D23-T4):** in settings the row «Обране» replaces «Підписки».
- Owner: Danylo
- Related: #7286, #7402, #7403, DEC-032, DEC-206, DEC-238, `docs/domain/follow-actor-intentions-spec.md` §3
- Decision:
  1. **D19-F1. The term is «В обране» / «В обраному».** The button beside the main one: «В обране» → «В обраному ✓». **No public counter.** The person lands in the feed «Обране». «Стежити», «Стежу», «Підписатися», «Слідкувати» leave the UI (five words were in use); **«Підписка» stays only for the payment (`Subscription`)**.
  2. **D19-F2. Adding to «обране» gives no notification channel** (DEC-032, Article II). There is no sheet «Ви стежите» and no rows «Сповіщення». If a notification about the favourites is wanted, it is a **separate setting with an explicit consent** in the wave «Сповіщення й повідомлення» (D22).
  3. **D19-C8.** The number of people who added a space or a teacher is **seen by the host only**; it is never public.
  4. **The code names stay** (`FollowEdge`, `FollowActor`, `FollowStudio`, `FollowBlock`): the term is UI and docs; the spec §3 («Follow / стежити») is replaced for the UI by this decision.
- Superseded: **Superseded in part: DEC-206 item 5 / item 6** (the bell «Стежити» and the action «Стежити» in the sign-in sheet become «В обране»). **`follow-actor-intentions-spec` §3** — the vocabulary note (the file is a spec, not a DEC, so it carries a banner).
- Impacted Docs: `docs/domain/follow-actor-intentions-spec.md`; resx `PractitionerPublic.ActionFollow(ing)`, `Feed.Practitioner.Follow/Unfollow`, `Feed.ViewFavoritesFollows`, `Calendar.ProposeNoFollowed`, `PractitionerPublic.FollowFailed`.
- Next Action: the Task «Vocabulary: «В обране» in every surface and resource».

## DEC-243
- Title: Links and privacy — the session request goes to a teacher, demand is an aggregate from 3, recommendations are not on `/s`, a student sees only their own data (D19 F3–F6, C2, C3)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D19-public-space.md` D19-F3…F6 and §5 (C2, C3); owner ruling on the registry (2026-10-12).
- Supplemented: **Supplemented by DEC-270 (D25-D2, K5):** the threshold 3 is one constant; a host sees demand as an aggregate by discipline, time and format.
- Owner: Danylo
- Related: #7286, #7402, #7403, #6225, #6228, #6709, DEC-032, DEC-153, DEC-242, INV-REL-008, INV-REL-010, INV-REL-013, INV-PRIV-003
- Decision:
  1. **D19-F3 + C2. «Запит на заняття»** (`SessionInterestRequest`) stays as in the code: a student → **a teacher** (`PractitionerId`), the space is a **hint** (`StudioHintId`); it is seen only by the addressee, and it is available from «В обраному». There is no addressee «простір»: the sheet reads «Кому · Марія Бондар» → «Надіслати Марії».
  2. **D19-C3. A student never sees another student's request or a counter.** «Показати іншим» and «вже хочуть те саме · 4» are **not built**.
  3. **D19-F4. Demand for a host or a teacher** is an aggregate of requests by discipline and time, shown **from 3 people, without names** (#6225, #6228).
  4. **D19-F5. A recommendation** (`CollaborationRecommendation`) is the mechanic «a studio ↔ a practitioner», not «tell an acquaintance»; it is **not shown on `/s`**. To advise a class to an acquaintance is «Поділитися» (a link), without a new domain.
  5. **D19-F6. Privacy (GDPR).** A student sees **only their own data**: no other student's name, avatar, attendance, favourites or requests. The line «знайомі ходять сюди» with avatars is **withdrawn**. A number without names may be shown only where a decision allows it and **from 3**. Recorded as INV-PRIV-003; before this it lived only in the spec of `EventDetail` and in #6709.
- Impacted Docs: `docs/domain/invariants.md` (INV-PRIV-003); `docs/ui/components/EventDetail/spec.md`; `docs/ui/pages/s/[Slug]/spec.md`.
- Next Action: rewrite #6225, #6228; a guard for INV-PRIV-003 is a follow-up (the rule is by spec until then).

## DEC-245
- Title: The sheet «Як пройшло?» — one question at a time after a class: presence, «did it affect trust», roles, «Зараховано» (D20 T1–T10)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D20-after-class.md` D20-T1…T10.
- Supplemented: **Supplemented by DEC-265 (D22-R5):** the reflection prompt is not pushed; a row in «Потребує дії» and the digest.
- Owner: Danylo
- Related: #7286, #7390, #7369, DEC-042, DEC-044, DEC-057, DEC-147, DEC-208, DEC-230, `docs/ui/pages/me/close/[OccurrenceId]/spec.md`
- Decision:
  1. **D20-T1. The door.** After a class is sealed the student gets a row in «Потребує дії»: «вчора 19:00 · Вечірня віньяса · як пройшло?» with the action «Відповісти», visible while the reflection window is open. **The sheet replaces the page `/me/close/{OccurrenceId}`** (`TrustReflectionPage`, which had replaced `/me/reflection`); what the retired route does (a redirect or a 404) is part of the Task.
  2. **D20-T2. The window is 48 h from `ExpectedEndAt`**, as the constant `ActOccurrence.ReflectionWindow` already says (#3089). It is shown in the sub-title «вчора, 19:00 · змінити можна до вт, 20:15» — no separate line, no big time block. The «24h» in two code comments and in the specs was stale and is corrected with this decision; the 24 h grace of `OccurrenceTimeoutService` is a different rule and is not touched.
  3. **D20-T3. One question at a time, and what is already known is not asked.** This **supplements the short-sheet rule (DEC-230)** for sheets that ask.
  4. **D20-T4. Presence** is asked only when the student was not marked: «Вас не відмітили. Ви були на занятті? Так, був(-ла) / Ні» — `SelfAttestAfterSeal` (which acts after a timeout non-fulfilment); before the seal `ConfirmOwnPresence`. A student the teacher already marked is not asked.
  5. **D20-T5. «Чи вплинуло заняття на довіру? Ні / Так»**, the default is «Ні»: not every class moves trust, and «Ні» creates no signal (DEC-044: a signal is optional, per participant, per edge). **The question is shown only when `PendingReflectionEdgesFor` is not empty** — a «dormant» edge (both ends only self-attested, #3089) yields an empty set, and then the sheet reduces to the presence question or does not appear. A test for the dormant edge belongs to the Task.
  6. **D20-T6.** Only after «Так» the table of roles appears: one header «Зміцнило · Послабило» above two columns, each row an avatar, a name and two circles; a second tap clears the mark. This is `TrustSentiment {Strengthened, Weakened}` in `IssueTrustSignal`.
  7. **D20-T7. The rows are exactly `PendingReflectionEdgesFor`:** a student never rates a student (`act.student_student_edge_forbidden`, DEC-042); the addressee is Present and has a platform account (DEC-057); one signal per (who, whom, edge).
  8. **D20-T8. The row «Простір»:** the space's name and logo, while in the domain the signal goes to **the host person who was at the class** (the `Host` edge). When no host person was there there is no row; a tenant is never an addressee. The row is rare — the host must confirm their own presence — and this is accepted.
  9. **D20-T9. «Зараховано»** (W8-03) opens after «Готово»: the plan step, the streak of weeks, the reward with «Використати» — only the parts that actually changed.
  10. **D20-T10. A class without a studio gets an occurrence.** `ClassLifecycleSweeper` skips a slot with no tenant (#4952), so an independent teacher's class (online included) has no presence, no reflection and no «Зараховано». For such a class the occurrence is opened automatically, `hostSubject` is **the teacher themself** and there is no «Простір» row. Whether «Провести» opens an occurrence by hand for such a class is to be measured in the Task and the difference written there.
- Refines: DEC-230 (D20-T3 supplements the short-sheet rule). Supersedes in part the page `me/close` (the sheet replaces it; the commands are the same).
- Impacted Docs: `docs/ui/pages/me/close/[OccurrenceId]/spec.md`, `docs/ui/pages/me/feed/spec.md`, `docs/ui/components/FlowFeedItem/spec.md`, `docs/ui/page-canon.md`, `docs/architecture/domain/act-and-presence-blueprint.md`.
- Next Action: the Tasks «Student: the sheet «Як пройшло?» in place of /me/close», «Attendance + Scheduling: an occurrence for a class without a studio», «Attendance: the dormant edge in PendingReflectionEdgesFor (test)».

## DEC-246
- Title: The plan progress form `PathForm {Steps, Levels, Hours}` and the automatic «Зараховано» by discipline or series (D20 L1–L4)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D20-after-class.md` D20-L1…L4 and the owner answers of the same day.
- Owner: Danylo
- Related: #7286, #7390, #6274, #6573, DEC-146, DEC-154, DEC-245, `src/Modules/LearningPaths`
- Decision:
  1. **D20-L1. `PathForm {Steps, Levels, Hours}`** is a property of a `LearningPath`, set at creation and **immutable after the first enrolment**. `Levels` is an ordered list of names on the plan, the current level lives in the `Enrollment` and the teacher raises it; `Hours` is a goal in minutes on the plan, the accumulated minutes live in the `Enrollment`.
  2. **D20-L2. Presentation.** Steps — segments «4 з 8». Levels — names («Початковий · Базовий · Середній») with the current level partly filled. Hours — a bar to the goal «12 з 40 год», counted from the duration of the attended classes of the plan.
  3. **D20-L3. The step binds to a discipline** («any віньяса class») **or, optionally, to a series** (`RecurrenceGroupId`). There is no catalogue of class types; **the dangling `PathStep.ClassTypeId` (no referent anywhere in Scheduling) is replaced by this binding.** A step closes by itself when a matching class is sealed and the student was present: `OccurrenceSealed` → a Web handler → `MarkStepComplete`. A step without a class (content, practice) is closed by hand.
  4. **The subject mapping** is a Web composition: Attendance knows an actor, an enrolment knows `Client | PlatformActor`; the handler joins them through `Client.LinkedActorId`. `OccurrenceSealed` carries only `OccurrenceId, SlotId, TenantId`, so the handler reads the present parts, the slot and the enrolments itself (the precedent of `OccurrenceSealedMasteryHandler`). **No module reference and no new BuildingBlocks contract.**
  5. **D20-L4. The colour of a plan's dot is the element of its discipline;** «Навчання» is not tied to yoga (examples on the canvas: vinyasa, violin, meditation).
- Impacted Docs: `docs/domain/aggregates.md` (LearningPaths), `docs/domain/events.md`.
- Next Action: the Tasks «LearningPaths: PathForm, levels and hours», «Web: close a plan step from OccurrenceSealed».

## DEC-247
- Title: «Навчання» in place of «Досягнення»; no ranking, the leaderboard is removed (D20 A1–A2)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D20-after-class.md` D20-A1…A2.
- Supplemented: **Supplemented by DEC-256 (D23-M1):** the menu item «Досягнення» is removed.
- Owner: Danylo
- Related: #7286, #7390, #6273, #6573, #7335, #7358, DEC-154, DEC-217, DEC-245
- Decision:
  1. **D20-A1.** Меню → Моє → **«Навчання»** holds plans, the streak of weeks, rewards and badges. **There is no separate screen «Досягнення».** The standalone cell is retired (#6573) and its history is not rendered «beside the Enrollments cell» as DEC-154 item 8 said — it lives in «Навчання». **Refines DEC-217 item 4 (D15-S9)**: the streak, the badges (64 px, 3×N) and their grammar are the same, the place and the name change.
  2. **D20-A2. A student sees only their own data. There is no ranking.** `GET /gamification/leaderboard` and `GetLeaderboardQueryHandler` are **deleted**: the UI has no consumer, and the endpoint answered `(ClientId, Points)` to any principal with a tenant claim, with no role check. The «optional leaderboard» of `docs/domain/gamification.md` is withdrawn.
- Superseded: **Superseded in part: DEC-154 item 8** (the place of the achievement history).
- Impacted Docs: `docs/domain/gamification.md`, `docs/ui/pages/admin/gamification/spec.md`, `docs/ui/page-canon.md`.
- Next Action: rewrite #6573, #7358, #7312; the Task «Gamification + Web: remove the leaderboard».

## DEC-248
- Title: The owner's reward rules «за що → що», `RewardOwner`, and «trust is not gamification» (D20 R1–R8)
- Status: **RATIFIED BY THE OWNER 2026-10-12** — `decisions-D20-after-class.md` D20-R1…R8 and the owner answers of the same day.
- Owner: Danylo
- Related: #7286, #7390, #6570, #6571, #7335, DEC-044, DEC-146, DEC-154, DEC-246, RES-007
- Decision:
  1. **D20-R1. The owner configures rules «за що → що»** (W8-06). The owner is a studio **or a teacher without a studio**. This replaces «fixed award rules, no configuration aggregate» of DEC-154.
  2. **D20-R2. Triggers of the MVP:** N attendances · a plan completed · a streak of N weeks. «A concrete event» is later.
  3. **D20-R3. Rewards of the MVP:** a free class · a discount · a badge. A gift from the shop is later.
  4. **D20-R4. `RewardOwner = Studio | Practitioner`**, by the pattern of `PlanOwner` (DEC-146). `Reward` becomes `INullableTenantOwned` with `RewardOwner {Kind, Id}`; `RewardGrant` carries a `GamificationSubject` and a nullable tenant. **The slices of #6570 and `RewardOwner` are one set**, so the tables migrate once.
  5. **D20-R5.** A badge is **data of a rule**, not a closed enum. `RewardRule {Trigger, Threshold, RewardKind, Value, Owner}`; `PointCost` is not needed for a rule.
  6. **D20-R6. Issuing.** «A free class» is a **membership of one visit in Memberships** (`CreateMembershipCommand`); «a discount» is a **coupon in Payments, a separate slice after the MVP** (Payments has no coupon; `TrialPricingMode.Discounted` is stored and not charged). A teacher without a studio gets **only badges in the MVP**, until memberships and a payment subject without a tenant exist.
  7. **D20-R7. Trust is not gamification (RES-007).** A trust signal is never a trigger of a reward, and no rule may count signals.
  8. **D20-R8. Migration** of `Reward` / `RewardGrant` follows a measurement of the rows (staging, then prod **read-only** `count`): empty → a fresh schema; otherwise additive, `OwnerKind = Studio`, `OwnerId = TenantId`, the tenant becomes nullable. A double award for one class is excluded by distinct sources (`occurrence:<id>:<subject>`, `step:<id>`), and a consumer of attendances in Gamification (`OccurrenceSealed`) is part of the set.
- Superseded: **Superseded in part: DEC-154 item 6** («fixed award rules, no configuration aggregate»). The `Program` / `Rule` model of `docs/domain/gamification.md` is built in the reduced form of items 2–5.
- Impacted Docs: `docs/domain/gamification.md`, `docs/domain/aggregates.md`, `docs/ui/pages/admin/gamification/spec.md`.
- Next Action: rewrite #6570, #6571, #7335; the Tasks «Gamification: RewardRule and the owner's rules», «Gamification: a consumer of OccurrenceSealed», «Memberships: a free-class credit from a reward».

## DEC-249
- Title: The organiser of a class is a row and a sheet; a class in a foreign studio is a request that the studio confirms (D21 O1–O4, K1)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-O1…O4 and §9 (K1).
- Owner: Danylo
- Related: #7286, #7402, #7416, #7209, #7317, #7349, DEC-204, DEC-094, DEC-221, DEC-228, DEC-235, DEC-254
- Decision:
  1. **D21-O1. The organiser is a row, not a segment.** In step 1 of the wizard the control «Організатор» becomes the row «Організатор · <name> · <role> ›»; the underlined two-option segment is removed. The row opens the sheet «Хто організовує».
  2. **D21-O2. The variants** in the sheet: **особисто** (the teacher themself) · **мій простір** · **the studios where I teach** (N items, marked «за запитом»); the chosen one has ✓. The organiser decides who receives the payment (DEC-094 item 1) and whose Pro limits apply (DEC-094 item 7, DEC-221, DEC-231). One wizard replaces the two pages chosen by `EventCreateModeSwitch` (`/admin/schedule/new` and `/practitioner/events/new`).
  3. **D21-O3. A foreign studio is a request and a confirmation.** The review step shows the line «Організатор · потрібне підтвердження» and the button «Надіслати студії» instead of «Створити». The studio sees the request in «Потребує дії» with «Підтвердити / Відхилити»; the class appears in the studio's schedule only after the confirmation; until then the slot is the teacher's draft-request.
  4. **D21-O4.** «Особисто» with a rented hall: the place is chosen in step «Де» among the **confirmed rentals** (DEC-228, DEC-235).
  5. **D21-K1. A separate aggregate.** The request is `SlotHostingRequest` in Scheduling (`Pending → Confirmed / Declined / Cancelled`), **without any overlap with Leasing**: `HallRentalRequest` is a rental of a hall for money; a hosting request is a class whose organiser and payment recipient is the studio. On `Confirmed` the slot is published in the studio's tenant.
  6. **Domain.** The organiser of a slot is a value `Self | OwnSpace | HostStudio(tenantId)`; the list «studios where I teach» is read from the existing practitioner ↔ studio relation (`StudioCollaboration`, active). An instructor without an account cannot be an organiser (DEC-254). Today the organiser is only the choice of a page and `SlotOwner {Studio, Practitioner}`; a teacher cannot create a slot in a foreign tenant except through a lease grant.
- Refines: DEC-204 item 6 (the organiser is no longer an underlined segment) — **superseded in part**; DEC-204 item 1 (the step 1 list) is unchanged.
- Impacted Docs: `docs/ui/page-canon.md` §5; `docs/ui/components/EventCreateModeSwitch/spec.md`; `docs/ui/pages/admin/schedule/new/spec.md`, `docs/ui/pages/practitioner/events/new/spec.md`; `docs/domain/aggregates.md` (Scheduling).
- Next Action: Task «Scheduling: `SlotOrganizer` and Pro limits by organiser»; Task «Scheduling + Notifications: `SlotHostingRequest`»; extend #7209 and #7349.

## DEC-250
- Title: Payment terms of a class — Prepay or OnSite, a trial discount in percent, locked after the first booking (D21 P1–P3, K2–K4)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-P1…P3 and §9 (K2, K3, K4).
- Owner: Danylo
- Related: #7286, #7402, #7416, #7140, #7317, DEC-094, DEC-204, DEC-226, DEC-212, DEC-249
- Decision:
  1. **D21-P1. Where the terms come from.** For the organiser «особисто» step 4 shows «Оплата · Передоплата / На місці» and «Перше заняття». For a space the space's rules apply: the row «Розрахунок із простором» (DEC-226) and the switch «Перше заняття безкоштовне».
  2. **D21-P2. «Перше заняття».** Quick choices «Безкоштовно · −50% · Повна» and «Своя»; «Своя» opens the field «Знижка на перше заняття · N %». The teacher sets the discount themself.
  3. **D21-K2. The discount is stored as a percent on the slot;** the price of the trial = the slot price × (1 − N %). `TenantTrialPolicy` of a studio (an **absolute** `DiscountedPriceKopecks`) stays for the studio. Charging the discount at booking is part of the task — today `Mode = Discounted` is stored and not charged.
  4. **D21-K3. The timing value is narrower than the studio's enum:** for «особисто» it is `Prepay | OnSite`. DEC-094 leaves the **timing policy** with the venue's desk (a question about whose desk it is); a class without a venue has no desk, so the class carries its own timing. For a studio class the studio's `PaymentTimingPolicy` stands.
  5. **D21-P3 + D21-K4. After the first booking the terms are locked:** the segments become inactive and the row «Умови оплати зафіксовано · N записів» with a lock appears. A series copies the terms. Scheduling knows no bookings, so the flag «has bookings» is **passed into the command from the composition in Web** (the same way as the capacity and format locks).
  6. **Domain.** `PaymentTerms` on the slot: `Prepay | OnSite` and `TrialOffer {Free | Percent(n) | None}`; a Scheduling value that Payments and Booking read through a contract (Scheduling cannot reference Payments).
- Refines: DEC-094 (the timing policy of the venue — **Refined**: a venue-less class carries its own `Prepay | OnSite`); DEC-204 item 8 — the open question «where «перше безкоштовне» lives» is answered: a slot-level `PaymentTerms`; DEC-226 (the row «Розрахунок із простором» stands).
- Impacted Docs: `docs/ui/page-canon.md` §5; `docs/ui/pages/admin/schedule/new/spec.md`, `docs/ui/pages/practitioner/events/new/spec.md`; `docs/domain/aggregates.md`.
- Next Action: Task «Scheduling: payment terms on a slot» (blocks the discount charge in Booking); extend #7140.

## DEC-251
- Title: Schedule import — to drafts, one row at a time, a skipped row is not lost (D21 I1–I3, K6, K13)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-I1…I3 and §9 (K6, K13).
- Supplemented: **Supplemented by DEC-277 (D27-S4):** the same mechanism imports clients.
- Owner: Danylo
- Related: #7286, #7402, #7416, #4335, #7306, DEC-204, DEC-254
- Decision:
  1. **D21-I1. Entry and result.** Розклад → «+» → «Імпорт з таблиці»; the source is «Вставити / Файл CSV». The result goes to **drafts**, not into the schedule at once.
  2. **D21-I2. The error is shown during the import.** The import stops at the row and opens the sheet «Рядок 7 з 12»: the row data, the field with the error (red underline and the reason), the counter «Готово · 6 з 12». Choices: «Виправити» (fix and continue) or «Пропустити».
  3. **D21-I3. A skipped row is kept.** At the end it is in the group «Пропущено» with the reason and «Виправити»; the rest are in «Готово». The button «Створити N чернеток».
  4. **D21-N4 (DEC-254).** A leader's name that is not among the space's teachers and instructors stops the import with the sheet «Немає серед викладачів та інструкторів простору»: «Додати інструктора · Обрати зі списку · Пропустити».
  5. **D21-K6. Order of work.** Drafts depend on `ScheduleSlot.CreateDraft` (DEC-204 item 7, #7306): the Task of the import flow is blocked by it.
  6. **D21-K13. What already exists.** `ParseScheduleImportCommand` and `ConfirmScheduleImportCommand` and the page `/admin/schedule/import` (#4335) are the engine: rows are parsed with an error per row and an unmatched hall or instructor is carried (`UnmatchedInstructorName`); `Confirm` creates slots directly. #4335 is rewritten to the remainder — drafts, the row-by-row flow, creating an instructor, the spec.
  7. **Domain.** A row status `Ok | Error(reason) | Skipped`; a skipped row can be corrected and re-enter the batch.
- Impacted Docs: `docs/ui/pages/admin/schedule/import/spec.md`; `docs/ui/page-canon.md` §5.
- Next Action: rewrite #4335; Task «Web: the import flow»; blocked by #7306.

## DEC-252
- Title: The membership plan form — «Кількість занять / Безліміт» and the limits of the fields (D21 M1, M2, K5)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-M1, D21-M2 and §9 (K5).
- Owner: Danylo
- Related: #7286, #7402, #7416, #7355, DEC-215, DEC-241, DEC-246
- Decision:
  1. **D21-M1.** The type is a segment «Кількість занять / Безліміт». Fields: «Назва», «Занять» (only for «Кількість»), «Діє», «Ціна», then «Діє на» (`PlanScope`, DEC-241).
  2. **D21-M2. Validation:** the name is required; classes 1–100; validity 1–365 days; price greater than 0. An error is a red underline and a reason under the field («Вкажіть ціну»).
  3. **D21-K5. Existing plans.** Today `MembershipPlan.EnsureSellable` requires the name (≤128), visits > 0 without an upper bound, validity 1–3650 and price > 0. The new limits are applied **on creation and when the corresponding field is edited**; an existing plan is valid until the field is edited, so no stored plan becomes unreadable.
- Impacted Docs: `docs/ui/pages/admin/memberships/new/spec.md`, `docs/ui/pages/admin/memberships/plans/spec.md`; `docs/domain/invariants.md` (when the Task lands).
- Next Action: Task «Memberships: plan validation 1–100 / 1–365»; extend #7355.

## DEC-253
- Title: «Додати в календар» — one booking, Google link and `.ics`, never the room link (D21 C1, K7)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-C1 and §9 (K7).
- Supplemented: **Supplemented by DEC-274 (D26-K6):** «У календар» opens this block; «У Wallet» is a separate button beside it.
- Owner: Danylo
- Related: #7286, #7402, #7416, #7235, #4395, DEC-230, DEC-232, DEC-163, INV-SCH-012
- Decision:
  1. **D21-C1.** After a booking the sheet «Записано» (the short sheet, DEC-230 K1–K4: title · «Записано · хто · де» · time) carries a block «Додати в календар»: Google Календар (a link), Apple and Outlook (`.ics`). The same block is in the sheet of a class the student is booked to.
  2. **D21-K7. No room link in the file or in the Google link.** The place reads «онлайн · FlowOS» and the link to the class in FlowOS; «Приєднатися» opens the room by the rules of the window (DEC-232, INV-SCH-012). A link in a calendar file before the window would be a bypass of the window.
  3. **What exists.** `IcalFeedRenderer` renders a `VCALENDAR` for the token feed of a host (`/feeds/ical/{token}.ics`); there is no single-booking `.ics` and no Google link.
- Impacted Docs: `docs/ui/redesign/briefs/A-41-detail-sheets.md`; `docs/ui/pages/me/event/[SlotId]/spec.md`.
- Next Action: Task «Web: «Додати в календар» (`.ics` without the room, the Google link)»; extend #7235.

## DEC-254
- Title: Instructors — leaders without an account; the row «Веде»; the constraints; becoming a teacher without losing history (D21 N1–N5, K8, K12)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-N1…N5 and §9 (K8, K12).
- Supplemented: **Supplemented by DEC-258 (D23-L1…L5):** the leaders list, the sheet, the archive, the phone and the invitation.
- Owner: Danylo
- Related: #7286, #7402, #7416, #7411, #7345, #7406, DEC-031, DEC-032, DEC-057, DEC-238, DEC-249, DEC-251
- Decision:
  1. **D21-N1. Two words.** A host has leaders **without an account — «інструктори»** (in code `StudioInstructor` with no `LinkedActorId`); «Викладач» is a leader **with** an account. The UI does not mix them. **D21-K8:** the resources `Instructors.*` and the roster page are renamed in the vocabulary task; the generic «Викладач» of #7052 is narrowed to the account-holder.
  2. **D21-N2. The row «Веде».** Step 4 names the row «Веде», not «Викладач». The sheet «Хто веде»: teachers with an avatar and instructors with a dashed circle, the role on the right; «+ Додати інструктора» (name, an optional phone). **D21-K12:** one row while the class has one part; with several parts — a list of leaders by part (#7345).
  3. **D21-N3. Constraints of an instructor:** not an organiser (DEC-249), does not rent a hall, does not send a request to a studio, gets no trust signal and is not a row in «Як пройшло?» (DEC-057, DEC-245), owns no learning plan and no rewards, has no `/p`. On `/s` he is in «Викладачі» without a link and **only if the host turned on «Показувати на сторінці»** (off by default, DEC-238 item 9). The host marks presence at his class.
  4. **D21-N4. Import** of an unknown name — DEC-251 item 4.
  5. **D21-N5. An instructor becomes a teacher** when he accepts the invitation and the account is linked (`LinkedActorId`, the consent of DEC-032); the history of his classes stays.
  6. **What the code already keeps:** a class whose leader has no linked account names nobody as conductor and the host conducts (`ClassLifecycleSweeper`); DEC-057 keeps an unlinked leader out of reflection; `InviteCollaborationCommand` designates an existing placeholder (`TargetStudioInstructorId`, #4456), so the link keeps the history. **Not built:** the flag `ShowOnPublicPage`, creating an instructor from the wizard and from the import.
- Refines: DEC-032 (supplemented: the history survives the link); DEC-057 (supplemented: the list of constraints is explicit); DEC-238 item 9 (supplemented: the source of the flag is this DEC).
- Impacted Docs: `docs/domain/ubiquitous-language.md` (the `Instructor` row); `docs/ui/pages/practitioner/instructors/spec.md`; `docs/ui/page-canon.md` §5.
- Next Action: vocabulary Task (#7411 or beside); Task «Scheduling/Platform: `ShowOnPublicPage`, creating an instructor from the wizard and the import».

## DEC-255
- Title: Leader replacement — the request to a teacher, the assignment of an instructor, the original leader, the free cancel (D21 S1–S6, K9–K11)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D21-wizard-plus.md` D21-S1…S6 and §9 (K9, K10, K11).
- Supplemented: **Supplemented by DEC-275 (D26-W3, K10):** `SlotLeaderReplaced` updates the Wallet pass.
- Owner: Danylo
- Related: #7286, #7402, #7416, #7385, #7349, #7345, DEC-031, DEC-057, DEC-147, DEC-201, DEC-209, DEC-236, DEC-237, DEC-254
- Decision:
  1. **D21-S1. Who starts it.** The host of the class, or the leader who cannot come («Знайти заміну» in the slot sheet). Until a replacement exists the host has in «Потребує дії» «Марія не зможе → Замінити» and in the feed the red line «шукаємо заміну».
  2. **D21-S2. The sheet «Заміна викладача».** «Це заняття / Усі в серії», then the space's leaders with the state on the right («вільна», «інструктор», «зайнята о 19:00» — inactive). The original leader is not in the list.
  3. **D21-S3. A teacher is asked, an instructor is assigned.** «Марія просить замінити» in the teacher's «Потребує дії» with a response deadline and «Прийняти / Відмовитись»; an instructor is assigned by the host at once («Призначити»). **D21-K11:** two new `ActionItem` types in #7349 — `SlotHostingRequest` (DEC-249) and `SubstitutionRequest` — each with a deadline; a sweeper moves an expired one to `Expired`.
  4. **D21-S4.** If nobody accepted by the deadline the class stays with the host in «Потребує дії»: ask another or cancel the class.
  5. **D21-S5. The booked are told** «Веде Олена Коваль · замість Марії Бондар» and may stay or **cancel free outside the cancellation window** — the same reason family as D18-C6. **D21-K10:** one family of free-cancel reasons «заняття змінено хостом» (moved online, leader replaced) — generalise #7385 and the rule of DEC-237.
  6. **D21-S6. Who actually led.** The slot keeps the actual leader and the originally assigned one (as `OriginalStart`, DEC-201). Presence, the trust signal (DEC-245) and mastery (`DisciplineMastery`) go to the actual leader. The feed marks the class «заміна».
  7. **D21-K9. When a replacement is allowed.** Until the class starts it is a Scheduling operation (`ReplaceLeader(slot | series, newLeader)`). After the occurrence is open (the conductor is fixed at the start, DEC-147) a separate command moves the **Teacher part** in Attendance, **only the host**; mastery is already credited to every Present part.
  8. **Domain (§7 item 5b).** `ReplaceLeader`, `OriginalLeader`, `SubstitutionRequest {Pending → Accepted / Declined / Expired}`, the event `SlotLeaderReplaced` → a notification to the booked and the free-cancel reason. Today `ScheduleSlot.AssignInstructor` (DEC-031) exists with no request, no deadline, no original leader, no series scope and no notification; `SlotInstructorAssigned` is consumed only by the practitioner calendar sync.
- Refines: DEC-031 (**Refined:** the substitution gets a request, an original leader and a series scope); DEC-147 (**Supplemented:** the moving of a part after the open); DEC-236 and DEC-237 (**Supplemented:** the free-cancel reason is a family).
- Impacted Docs: `docs/ui/redesign/briefs/A-41-detail-sheets.md`, `docs/ui/redesign/briefs/A-10-feed.md`; `docs/ui/page-canon.md` §5; `docs/domain/events.md` (when the Task lands).
- Next Action: Task «Scheduling: `ReplaceLeader`, `OriginalLeader`, `SubstitutionRequest`»; Task «Attendance: moving the leader part after the open»; extend #7385 and #7349.

## DEC-256
- Title: The settings tree — Акаунт · Учень · Викладач · Простір, the composition of «Простір», the tariff of each owner (D23 T1–T5, K1)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D23-settings.md` D23-T1…T5 and §8a (K1).
- Owner: Danylo
- Related: #7286, #7402, #6941, #7052, #7053, DEC-178, DEC-205, DEC-221, DEC-231, DEC-242, DEC-257, `docs/ui/pages/settings/spec.md`
- Decision:
  1. **D23-T1. The order stays as ratified in #6941:** **Акаунт → Учень → Викладач → Простір · <назва>**. Only the groups of the person's roles are visible. (The unified `/settings` route with four sections already exists in code.)
  2. **D23-T2. The composition of «Простір» (D23-K1: no category disappears; some are merged and renamed):** **профіль і сторінка** (the former «Профіль простору» + «Сторінки»: name, logo, address, accent, cover) · **дисципліни** · заняття й політики · абонементи · **ведучі** (the former «Викладачі») · **зали й оренда** (the former «Приміщення») · **магазин** · **оплата** (the providers) · **інтеграції** (calendars + the space's Telegram + Messenger — the former separate categories) · **сповіщення учням** (the former «Сповіщення студії», the tenant defaults) · **доступи** (DEC-257) · **тариф і рахунки** (the former «Біллінг»). The row carries a short state on the right («3 викладачі · 2 інструктори», «без Pro»).
  3. **D23-T3.** «Викладач»: заняття · виплати · плани навчання · **тариф**.
  4. **D23-T4.** «Учень»: способи оплати · **обране** (instead of «Підписки», DEC-242). «Акаунт»: профіль і вхід · **що нового** (DEC-261).
  5. **D23-T5. The tariff is the owner's own** — a space and a teacher each have one; the limits of Pro belong to the owner (D17-Q, DEC-221, DEC-231).
  6. **D23-M1.** The menu item «Досягнення» is gone (DEC-247); «Публічна сторінка · N в обраному» — the number is seen by the owner only (DEC-243).
- Refines: DEC-178 (the list of what settings hold — **Refined**: the categories above); the tree of #6941/#7052 (page-canon §5a) — **Refined / Superseded in part**: the set of categories and their names, not the order.
- Impacted Docs: `docs/ui/page-canon.md` §5, §5a; `docs/ui/pages/settings/spec.md`; `docs/domain/ubiquitous-language.md`; `docs/ui/sitemap.md`.
- Next Action: Task «Web: the settings tree as one navigation model» (#6941); replace `Canvas: pending wave 10` in #6941, #5441, #6974.

## DEC-257
- Title: «Доступи» — an owner and administrators of a space (D23 K2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D23-settings.md` §8a (D23-K2).
- Supplemented: **Supplemented by DEC-279 (D27-A1, A2):** the «Доступи» screen; a role policy closes the lists before the launch.
- Owner: Danylo
- Related: #7286, #7402, DEC-256, DEC-258, DEC-032, DEC-153, `docs/architecture/authorization-model.md`
- Decision:
  1. **A new mechanism.** A space has an **owner** and **administrators**. An administrator can do everything except: the tariff and the invoices, the payment providers, and deleting the space.
  2. **On behalf of the space** the owner and the administrators write messages and see the notes about a student; the author is always visible (DEC-262: D24-I4; DEC-271: D25-K3).
  3. **What exists today.** A studio has one role, `FlowOSRoles.Host`; there is no screen and no invitation of a second person. How the existing Host accounts map onto owner and administrator is settled in the Task (the creator of the tenant is the owner).
  4. **Authorization is a policy, not a UI hide:** the three restricted areas are checked on the server.
- Impacted Docs: `docs/architecture/authorization-model.md`; `docs/domain/aggregates.md` (Platform); `docs/ui/pages/settings/spec.md`.
- Next Action: Task «Platform: the owner and administrators of a space» (P2) — blocks the conversation on behalf of a space (D24) and the note visibility (D25).

## DEC-258
- Title: Leaders in settings — teachers and instructors, the sheet, the archive, the phone, the invitation (D23 L1–L5, K3–K6)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D23-settings.md` D23-L1…L5 and §8a (K3, K4, K5, K6).
- Owner: Danylo
- Related: #7286, #7402, #6941, #7406, #1411, DEC-032, DEC-057, DEC-238, DEC-254, DEC-255, DEC-257
- Decision:
  1. **D23-L1. The list «Ведучі»** is split into **Викладачі** (with an account, an avatar) and **Інструктори** (without, a dashed circle). An invited person who has not accepted: «запрошення надіслано · чекає». «+ Додати інструктора» at the bottom.
  2. **D23-L2. The leader's sheet.** For an instructor: «Імʼя» and «Телефон» are edited in the sheet, «Зберегти» in the dock; «Веде» is read-only; «Показувати на сторінці» (off by default, DEC-238 item 9, DEC-254 item 3); «Запросити до FlowOS»; «Прибрати з простору» in red.
  3. **D23-L3. The invitation is a link to a phone (SMS).** An instructor who accepts becomes a teacher: the account is linked (`LinkedActorId`, the consent of DEC-032) and the history of his classes stays (DEC-254 item 5). **D23-K6:** without an SMS key the button does not fail silently — the host gets an explicit error and a fallback: an invitation link to copy.
  4. **D23-L4. «Прибрати з простору»** opens a confirmation: the future classes are first handed to another leader (the button «Замінити на N заняттях» → DEC-255), only then «Прибрати» (**D23-K5**: a dependency on `ReplaceLeader`). Past classes keep the name; the phone is deleted. At the person's request the name in the history is anonymised. It is an **archive, not a hard delete**: the instructor leaves the lists and the choice of a leader.
  5. **D23-L5. A teacher with an account is not edited by the host** — the profile belongs to the person. Only «Прибрати з простору» is available: the collaboration ends (`StudioCollaboration`) with the same order for future classes.
  6. **D23-K3. The model.** `StudioInstructor` (it lives in **Scheduling**) gets `IsArchived` and `ShowOnPublicPage`; the hard delete stays only for a row with no references (#4750, #6792); the spec phrase «no rename/delete» is replaced by the rules above.
  7. **D23-K4. The phone** of an instructor (a person without an account): the basis is the **legitimate interest of the space** (a working contact of the leader); it is kept while the instructor is active, **deleted on archive**, and **included in the export on request**. Linked to #1411 (the legal review, not confirmed).
  8. **What the code keeps today.** `CollaborationEnded` unlinks and deletes the row when nothing references it, otherwise it stays unlinked (#6792); there is **no** check of future classes. `InviteCollaborationCommand` designates an existing placeholder (`TargetStudioInstructorId`, #4456), but only for a person who already has a profile; an invitation by phone to a person without an account is **not built**.
- Refines: DEC-254 (supplemented: edit, archive, invitation); DEC-032 (supplemented: the history survives the link); DEC-057 stands.
- Impacted Docs: `docs/ui/pages/practitioner/instructors/spec.md`; `docs/domain/aggregates.md` (Scheduling); `docs/domain/ubiquitous-language.md`; privacy (`PrivacyRequest` export).
- Next Action: Task «Scheduling: `StudioInstructor` — edit, phone, `ShowOnPublicPage`, archive»; Task «Practitioner + Notifications: an invitation by phone (SMS) and a copyable link»; Task «Practitioner: ending a collaboration checks the future classes».

## DEC-259
- Title: The page of a space in settings — the accent with a contrast check, the cover, the conditions line (D23 P1–P3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D23-settings.md` D23-P1…P3.
- Supplemented: **Supplemented by DEC-288 (D30-K2):** the booking widget reads the space accent; `WidgetColour` overrides it until the accent exists.
- Owner: Danylo
- Related: #7286, #7402, #5441, DEC-238, DEC-256
- Decision:
  1. **D23-P1.** Above the form a preview of the `/s` card with the button «Записатися» in the accent colour.
  2. **D23-P2. The accent:** 6 ready colours + «Свій». The row «Контраст кнопки · 5,1 · AA». The contrast of the button text must be **≥ 4.5 (AA)**; otherwise the value is red («1,6 · замало») with the reason under the row, and **such a colour cannot be saved**. The check is also **on the server**.
  3. **D23-P3.** The cover (photo), «Під назвою · до 2» (the ordered list, DEC-238 item 6), the address with a refinement («2 поверх»).
  4. **What exists.** `Tenant` has no accent field today (only the accents of feed items); #5441 is open.
- Impacted Docs: `docs/ui/pages/admin/settings/studio/spec.md`; `docs/ui/page-canon.md` §5.
- Next Action: Task «Platform: the tenant accent with the AA check»; extend #5441.

## DEC-260
- Title: Payment and integrations in settings — the providers by group, cash, where a refund goes, the calendar link, the alarm source (D23 O1–O2, I1–I3, K7, K8)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D23-settings.md` D23-O1, O2, I1…I3 and §8a (K7, K8).
- Supplemented: **Supplemented by DEC-287 (D30-S3):** the ways offered at the issue of an unpaid order are the connected ones (the card, Tap to Phone, cash).
- Owner: Danylo
- Related: #7286, #7402, #6530, #4395, #7121, #7348, DEC-094, DEC-256
- Decision:
  1. **D23-O1. The providers by group:** **Онлайн** (monobank — картка · Apple Pay · Google Pay; LiqPay) and **На місці** (Tap to Phone monobank, the POS terminal of ПриватБанк, готівка — a switch). The state on the right: «підключено» or «Підключити». **D23-K7:** «підключено» is `PaymentProviderConnection.Status`; Apple Pay and Google Pay are properties of the monobank checkout, not providers; **«приймаємо готівку» is a new tenant setting** (today cash is only a kind of settlement, `SettlementKind.Cash`).
  2. **D23-O2. «Куди повертаємо»** — the way a refund goes (default «тим самим способом»). **D23-K8:** a new tenant field. A refund by T2P is «Повернути» in «Оплати» (#6530).
  3. **D23-I1. Calendar:** Google Календар (connected, the number of calendars); the iCal link with «Скопіювати · Оновити посилання · Вимкнути» (#4395) — the domain exists (`TenantFeedToken.Rotate / Disable / Reactivate`).
  4. **D23-I2. The channels of a space:** the space's Telegram bot and the Messenger of the space's page. A person's own Messenger connection (#7121) is in Профіль → Сповіщення (DEC-267).
  5. **D23-I3. Alarm:** «Джерело сигналу» (D16-A2, #7348). There are no alarm notifications (DEC-266).
- Impacted Docs: `docs/ui/pages/admin/payments/spec.md`; `docs/ui/pages/admin/settings/**`; `docs/domain/aggregates.md` (Payments).
- Next Action: Task «Payments: the tenant settings «приймаємо готівку» and «Куди повертаємо»»; extend #6530, #4395, #7348.

## DEC-261
- Title: The tariff screen and «Що нового» — weekly limits by owner, release windows by role (D23 R1, N1, N2, K9, K10)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D23-settings.md` D23-R1, D23-N1, D23-N2 and §8a (K9, K10).
- Owner: Danylo
- Related: #7286, #7402, #7340, #6974, DEC-221, DEC-231, DEC-256
- Decision:
  1. **D23-R1. The tariff:** at the top the state («Без Pro · безкоштовно» or «Pro до …»); the limits of the week (Mon–Sun, the owner's time zone) as bars, an exhausted one in red; below «З Pro — без ліміту»; «Активувати Pro» in the dock. Prices are not fixed on the canvas. **D23-K9:** the screen is blocked by #7340 (`IPlanQuotaQuery`, absent in code today); **the week Mon–Sun in the owner's zone is one definition** for D17-Q (DEC-231) and this screen.
  2. **D23-N1. «Що нового»:** the segment «Для мене / Усе» (by the person's roles); groups by the release window (date), the change title, role tags in capitals, a dot for unread. **D23-K10:** the audiences map `Client → Учень`, `Practitioner → Викладач`, `Studio → Простір`; «Акаунт» has no tag; «прочитано» and «N нових» are added (not built: `WhatsNewPage` and `ChangelogRelease` exist, with no read state).
  3. **D23-N2.** The entry: Профіль → «Що нового · N нових» and Налаштування → Акаунт.
- Refines: DEC-231 (supplemented: one definition of the week).
- Impacted Docs: `docs/ui/pages/me/whats-new/spec.md`; `docs/ui/pages/admin/settings/billing/spec.md`.
- Next Action: extend #7340 (blocks the screen) and #6974; Task «Web: «Що нового» — read state and «N нових»».

## DEC-262
- Title: Conversations — messages inside the service replace the manual send of a template; «Вхідні» have two tabs (D22 M1–M5, Q1, Q5; D24 I1–I4, C1–C4, K1–K3, K7)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D22-live-and-push.md` D22-M1…M5, Q1, Q5 and `decisions-D24-inbox-conversations.md` D24-I1…I4, C1…C4 and §5a (K1, K2, K3, K7, OWN, T).
- Owner: Danylo
- Related: #7286, #7402, #7418, #7349, #7121, #1967, DEC-153, DEC-032, DEC-210, DEC-257, DEC-264, INV-REL-007, INV-PRIV-003, ADR-0025
- Decision:
  1. **D22-M1. The main channel is inside FlowOS:** «Вхідні», the live update and the web push. Telegram and Messenger are an additional mirror for those who connected them. Email is only the mandatory: the sign-in and the security of the account, receipts, legal notices.
  2. **D22-M2 + D22-Q5. The system messenger is finished:** there is no conversation today («Написати» = `tel:` / `mailto:`, #1967). The manual send of a template through a channel (`SendNotificationSheet`) is replaced by a message in a conversation; a template becomes a draft of the text.
  3. **D24-I1. «Вхідні» have two tabs:** «Повідомлення» (conversations) and «Події» (the history of events, DEC-210). The unread counter is in the tab name and in the header badge.
  4. **D24-I2.** A conversation row: avatar · name · the context (a class or a role) · the last message · time · the unread dot.
  5. **D24-I3 + D22-M3. Who talks to whom:** only by existing relations — a space or a teacher ↔ a student (`TeacherStudentEdge`, a CRM client, DEC-153). Student ↔ student — no. An instructor (no account) has no conversation; the host writes on behalf of the space.
  6. **D24-I4. On behalf of a space** the owner and the administrators write (DEC-257); the conversation and the list **show who** wrote («Марія Б. · 19:01», «пише Анна М.»).
  7. **D24-C1…C3. The conversation:** at the top, with whom and in what relation; day separators, bubbles, a **class card** where a message belongs to it; the input field instead of the dock: back · «Шаблони» · text · send. **A chosen template is a draft:** it is put in the field with its substitutions and edited before sending; «+ Новий шаблон».
  8. **D24-C4. «Написати записаним»** from the class sheet: «Кому · N людей», the text, «Шаблони», «Надіслати M людям». Each receives it **in their own conversation**; participants do not see each other (INV-PRIV-003); replies arrive in those personal conversations. **D24-K3:** a CRM client **without an account does not receive** the message; the sheet shows «N без облікового запису · не отримають повідомлення · Запросити»; there is no fallback channel.
  9. **D22-Q1 + D24-OWN. A new module `Conversations`** (ADR-0025). The aggregate has no scope marker and a participant discriminator `Person(PlatformActorId) | Space(TenantId)`, like `SlotOwner`; it is recorded in the register of marker-less aggregate roots in `AGENTS.md`.
  10. **D24-K1, K2. The right to write is a contract,** declared in `BuildingBlocks` and implemented in `Relationships`: it takes (sender, recipient) and returns the basis — platform (`TeacherStudentEdge.IsChannelOpen`) or tenant (a CRM client, DEC-153) — or a refusal. `Conversations` **does not consume** the events of the relations; the guard `TeacherEdgeDeliveryReadGuardTests` is not edited; INV-REL-007 names `Conversations` as a sanctioned reader.
  11. **D24-K7.** A test: the list «Кому · N людей» gives no names to anyone but the owner and the administrators of the space.
  12. **D24-T. Templates.** System templates (`NotificationTemplates`, the Telegram and Messenger registries) stay the source of drafts; **a user template is a new entity** (a transfer was assumed in the draft and no user storage exists). #436 and #442 (the preferences, closed) stay closed; new work is separate Tasks.
  13. **D22-M4. A class room** (participants see each other only with each one's explicit consent, D19-F6; closes after the class + the reflection window) is a **future** decision and is not made here.
- Refines: DEC-210 (**Refined:** the history is a tab «Події»); DEC-153 (**Supplemented:** the contact disclosure is one basis of the right to write).
- Impacted Docs: `docs/domain/invariants.md` (INV-REL-007); `AGENTS.md` (the register); `docs/adr/0025-conversations-module-and-ownership.md`, `docs/adr/0026-live-signals-and-listen-notify-backplane.md`; `docs/ui/pages/me/notifications/spec.md`; `docs/ui/page-canon.md` §5.
- Next Action: Task «Conversations: the module, `Conversation`, `Message`, read state»; Task «BuildingBlocks + Relationships: the contract «can A write to B»»; Task «Conversations: user templates»; Task «Web: «Написати записаним»»; remove `SendNotificationSheet` after the replacement.

## DEC-263
- Title: Live updates — a data-free signal, an in-process broker, a LISTEN/NOTIFY backplane (D22 L1–L6, A2, Q3, Q4; D24 K4, K8, K9)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D22-live-and-push.md` D22-L1…L6, A2, Q3, Q4 and `decisions-D24-inbox-conversations.md` §5a (K4, K8, K9).
- Supplemented: **Supplemented by DEC-285 (D29-C3):** after a lost circuit the page reloads itself and the typed text returns from the draft; the data are fresh.
- Owner: Danylo
- Related: #7286, #7402, #7418, #7242, #7349, DEC-262, DEC-265, ADR-0026, ADR-0008, ADR-0014
- Decision:
  1. **D22-L1.** No separate SignalR hub for the UI: a live update is a server event → the component re-reads → `StateHasChanged` through the circuit the tab already has.
  2. **D22-L2. A signal carries no data.** A singleton `ILiveSignals` in Web with subscriptions by `ActorId` (and by `TenantId` for host screens); an outbox consumer publishes `{kind, refId}`; the component re-reads through the ordinary query with every access check.
  3. **D22-Q3. The initial kinds:** `ActionItemChanged`, `InboxChanged`, `SlotChanged`, `ConversationMessage`; the set is finalised in the wave.
  4. **D22-L3 + D22-A2. The backplane is PostgreSQL LISTEN/NOTIFY;** one instance — in memory behind the same interface. **D24-K4:** the backplane does not make several replicas possible by itself — a circuit is pinned to its process; ADR-0026 says so.
  5. **D22-L4 + D22-Q4 + D24-K9.** After the circuit reconnects the component re-reads everything; lost signals are not replayed. **#7242 (the retention of a circuit) is a precondition and goes to P2.**
  6. **D22-L5. What updates live:** the counter and rows of «Потребує дії», the «Вхідні» badge, the status of a feed row (replacement, pause, alarm, «іде»), «Хто прийшов», «Ліміт». The rest — on opening the screen.
  7. **D22-L6.** A separate hub is only for non-Blazor clients (the `<booking-door>` widget, the future DeveloperPlatform) — not now.
  8. **D24-K8.** The delay of `OutboxDrainWorker` is **measured before the word «live» is promised**.
- Impacted Docs: `docs/architecture/domain-event-outbox.md`; `docs/adr/0026`.
- Next Action: Task «BuildingBlocks + Web: `ILiveSignals` and the outbox consumer»; Task «Web: the LISTEN/NOTIFY backplane» (P2); raise #7242 to P2; measure the drain delay.

## DEC-264
- Title: Web Push — a `WebPush` channel, the permission after an action, the minimum in the payload (D22 P1–P5; D24 P1, P2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D22-live-and-push.md` D22-P1…P5 and `decisions-D24-inbox-conversations.md` D24-P1, D24-P2.
- Owner: Danylo
- Related: #7286, #7402, #7418, #7230, #7349, DEC-262, DEC-265, DEC-267
- Decision:
  1. **D22-P1. Web Push (VAPID) through the existing service worker** — a new channel `WebPush` in `Notifications` (appended at the **end** of `NotificationChannel`, which is persisted by ordinal). A subscription is a device: `PushSubscription {endpoint, keys, device, date}`. No native apps, no FCM/APNs.
  2. **D22-P2 + D24-P2. iOS:** push works only for a PWA added to the home screen (iOS 16.4+); the line «На iPhone спершу додайте FlowOS на головний екран · Як?» is shown on iOS only. The manifest (`display: standalone`, icons, maskable icons, `apple-touch-icon`) already exists.
  3. **D22-P3 + D24-P1. The permission is asked after an action, when a person waits for an answer** («Сповістити, коли Марія відповість?» · «Не зараз / Сповіщати»), not on the first sign-in. A refusal is not repeated more often than once in 30 days.
  4. **D22-P4. The payload is the minimum:** the class title, what happened, a link to the screen; **no names of other students**. `tag` = `ActionItemId`: a new notification about the same matter replaces the old one; after the decision the service worker closes it.
  5. **D22-P5.** Buttons in a notification («Прийняти», «Взяти місце») only where the platform supports them; otherwise a tap opens the sheet (#7230).
  6. **What exists.** `service-worker.js` has `install`, `activate`, `fetch`, `message` only; no `push`, `notificationclick`, no subscription store.
- Impacted Docs: `docs/architecture/eventing.md`; `docs/ui/pages/me/settings/spec.md`.
- Next Action: Task «Notifications: the `WebPush` channel and `PushSubscription` (a 404/410 removes the subscription)»; Task «Web: the service worker — `push`, `notificationclick`, close by `tag`»; Task «Web: the push permission sheet and the iOS hint».

## DEC-265
- Title: Routing by urgency — one source, three classes, one notification per matter (D22 R1–R5, A3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D22-live-and-push.md` D22-R1…R5, D22-A3.
- Supplemented: **Supplemented by DEC-273 (D26-K12):** the class «Зараз» reads the personal countdown threshold.
- Owner: Danylo
- Related: #7286, #7402, #7418, #7349, #7371, DEC-209, DEC-232, DEC-234, DEC-245, DEC-263, DEC-264, DEC-267
- Decision:
  1. **D22-R1. The source is `ActionItem` (#7349)** for what requires a decision and `NotificationRequest` for information. **One dispatcher** chooses the channels by the class of urgency and the settings.
  2. **D22-R2. Classes:** **«Зараз»** («Приєднатися», a class in 15 minutes) → live, otherwise push; **«Термін»** (a response deadline ≤ 24 h) → push, without push — Telegram / Messenger; **«Інфо»** (confirmations, «Як пройшло?») → in the app and the digest only.
  3. **D22-R3.** Quiet hours are kept; **what passes through them is chosen by the person** (DEC-267), by default nothing.
  4. **D22-R4.** One matter — one notification per device; the same fact is not duplicated in Telegram if the push is delivered (by the answer of the push service).
  5. **D22-R5 + D22-A3. «Як пройшло?» is not pushed:** trust is not begged for (DEC-245); a row in «Потребує дії» and the digest.
  6. **What exists.** The channel is chosen by the reachability of the recipient; there is no dispatcher by urgency, and `ActionItem` is not built.
- Refines: DEC-209 (**Supplemented:** `ActionItem` carries a class of urgency and a deadline); DEC-245 (**Supplemented:** no push for the reflection prompt).
- Impacted Docs: `docs/ui/redesign/briefs/A-10-feed.md`; `docs/architecture/eventing.md`.
- Next Action: extend #7349 (the class of urgency, the deadline); Task «Notifications: the channel dispatcher by the class of urgency, quiet hours and delivery».

## DEC-266
- Title: Alarm — FlowOS does not announce it; a quiet banner shows the state of the class and the studio's policy (D22 A1; D24 A1)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D22-live-and-push.md` D22-A1 and `decisions-D24-inbox-conversations.md` D24-A1.
- Supplemented: **Supplemented by DEC-273 (D26-C3, K1):** the rule of hiding a banner is general (the countdown and the alarm); the episode of an alarm is «slot + the moment it began»; the mark is stored on the actor.
- Owner: Danylo
- Related: #7286, #7402, #7418, #7347, #7348, DEC-227, DEC-229, DEC-263
- Decision:
  1. **D22-A1 + D24-A1. FlowOS does not announce an alarm** — specialised apps do. The product shows the **state** of the class and the **policy** of the studio for the time of the alarm (D16-A), and in the app a **quiet banner** in «Актуальне»: «Повітряна тривога» · «19:00 Вечірня віньяса — на паузі» · «Маршрут до укриття» · ✕. **No push, no sound.** A dismissed banner does not return until the next alarm.
  2. **Source.** The state comes from the slot status `Alarm = 4` (#7347); the signal source is the integration of #7348 (set-up only, not built).
- Refines: DEC-227 (**Supplemented:** the banner is quiet, never a notification).
- Impacted Docs: `docs/ui/pages/me/feed/spec.md`.
- Next Action: Task «Web: the quiet alarm banner» (after #7347).

## DEC-267
- Title: «Профіль → Сповіщення» — where, quiet hours with what passes through, no fine tuning by type (D22 Q2; D24 N1–N3, K5, K6)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D22-live-and-push.md` D22-R3, D22-Q2 and `decisions-D24-inbox-conversations.md` D24-N1…N3 and §5a (K5, K6).
- Owner: Danylo
- Related: #7286, #7402, #7418, #7121, #7371, DEC-234, DEC-260, DEC-264, DEC-265
- Decision:
  1. **D24-N1. «Куди»:** **У FlowOS — завжди**; Push on this device («Увімкнути»); Telegram; Messenger (the person's own connection, #7121); Email — **only the mandatory** (sign-in, receipts, legal).
  2. **D24-N2. Quiet hours:** the time + «Пропускати в тихі години» by type — the start of my class · a replacement or a cancellation · a reply before the deadline · a message. **D24-K5:** «пропускати» means **let through** the quiet hours; by default nothing passes.
  3. **D24-K6.** An exception affects only the **moment of delivery**, not the right to switch a type off; `Mandatory` is not weakened.
  4. **D24-N3.** Fine tuning by notification type is not on the first screen: the urgency is decided by the dispatcher (DEC-265), a person chooses only the channels and the quiet hours.
  5. **What exists.** `NotificationPreference` is per (tenant, recipient, type, channel) with `isMandatory`; `PlatformQuietHours` is one window (`Start`, `End`, `TimeZoneId`, `IsEnabled`) with no per-type exceptions; digest `PlatformDigestPreference`.
- Impacted Docs: `docs/ui/pages/me/settings/spec.md`; `docs/ui/pages/me/notifications/spec.md`.
- Next Action: Task «Notifications: quiet-hours exceptions by type»; Feature «Профіль → Сповіщення»; extend #7121.

## DEC-268
- Title: The overview of a space — four numbers, a comparison, attendance by weeks, the fill of classes (D25 O1–O7, K1)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D25-host-sees.md` D25-O1…O7 and §6a (K1).
- Owner: Danylo
- Related: #7286, #7402, #7419, #4628, #4689, #4690, #4691, DEC-215, DEC-235, DEC-270
- Decision:
  1. **D25-O1. The entry** is the chip «Огляд» in «Мої простори» (Огляд · Оплати · Розклад · Абонементи · Учні · Магазин).
  2. **D25-O2.** The period is «Тиждень / Місяць / Квартал» in the owner's time zone.
  3. **D25-O3. Four numbers with a comparison to the previous period:** **відвідування** (present), **заповненість**, **надійшло**, **нові учні** (and how many came back).
  4. **D25-O4 + D25-K1. «Надійшло» of a space includes the income from hall rent;** under the number the split «учні N · оренда N» (the sources are Payments and `RentCharge` Settled, DEC-237). It is a **composition in Web** (Payments and Leasing are read there, never referencing each other), as in D18-H5; when a number is needed as an event, `RentChargeSettled` has a subscriber in Web.
  5. **D25-O5. Attendance by weeks:** one row of bars of one colour with the value over each bar; the current unfinished week is lighter; a table on tap. Two measures are not combined on one chart.
  6. **D25-O6. The fill of classes** — rows with a bar, the fullest on top.
  7. **D25-O7.** The row «Попит · N запитів від 3+ людей» leads to DEC-270.
  8. **What exists.** `EventRollup` holds **counters by event type** (`TenantId`, `EventType`, `BucketStartUtc`, `Count`) and `PaymentFunnelRollup` the payment funnel: they serve the attendance by weeks; the fill (needs capacity) and the income (needs amounts) are composed from Booking, Attendance and Payments.
- Refines: DEC-215 (**Refined:** the chip row of a space starts with «Огляд»).
- Impacted Docs: `docs/ui/page-canon.md` §5; `docs/ui/pages/admin/**` (the overview spec is new).
- Next Action: Task «Web: the read model of the overview of a space (with rent)»; extend #4628, #4689, #4690, #4691.

## DEC-269
- Title: The overview of a teacher — all classes by every organiser, where they lead, only what is paid to them (D25 T1–T4, K2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D25-host-sees.md` D25-T1…T4 and §6a (K2).
- Supplemented: **Supplemented by DEC-278 (D27-T1):** «Мої учні» sits beside the overview in Меню → Викладання.
- Owner: Danylo
- Related: #7286, #7402, #7419, #6225, DEC-094, DEC-249, DEC-268, DEC-270
- Decision:
  1. **D25-T1.** The entry is Меню → Викладання → «Огляд». The same period and numbers over **all classes of the teacher**: «особисто», in their own space and in the studios where they lead.
  2. **D25-T2. «Де ви ведете»:** attendance by place (a space, «особисто», a studio) and who receives the payment («оплата простору / вам / студії»).
  3. **D25-T3. «Надійшло» is only the payments that come to the teacher** («особисто»). The income of a studio is not shown in the teacher's overview.
  4. **D25-T4.** Instead of the aggregate «Попит» — the teacher's own «Запити на заняття» (addressed to them, shown by name, as now).
  5. **D25-K2. A platform query of slots by the leader's `ActorId`, «only their own».** From a foreign studio only the **fact «я там вів»** is read (the date, the class, the attendance), **without the studio's data**. Today the tenant read (`GetInWindowAsync`) filters by `TenantId` only and cannot gather a teacher's classes across tenants.
- Impacted Docs: `docs/ui/pages/practitioner/**`; `docs/domain/commands-and-queries.md`.
- Next Action: Task «Scheduling/Web: the teacher's overview — a query of slots by the leader»; DEC-254 constraint: an instructor has no overview.

## DEC-270
- Title: Demand for a host — only aggregates from 3 people, without names; «Створити» opens the wizard (D25 D1–D3, K5)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D25-host-sees.md` D25-D1…D3 and §6a (K5).
- Owner: Danylo
- Related: #7286, #7402, #7419, #6225, #6228, DEC-243, DEC-268, INV-PRIV-003
- Decision:
  1. **D25-D1. Two groups:** **Запити на заняття** (`SessionInterestRequest` by the space's `StudioHintId`) and **Інтерес до дисциплін** (among the space's students).
  2. **D25-D2. Only aggregates from 3 people, without names** (INV-PRIV-003). A row: what · when / format · «N людей» · «Створити».
  3. **D25-D3.** «Створити» opens the wizard with the discipline, the days and the format taken from the request.
  4. **D25-K5. The threshold 3 is one constant** shared by every aggregate of demand, with a test that at 2 the row is absent and at 3 it appears.
  5. **What exists.** `SessionInterestRequest` (a student → a teacher, the space as a hint) exists; the aggregate from 3 and the interest in disciplines by space do not (#6228 is open).
- Refines: DEC-243 (**Supplemented:** the threshold is a constant and what a host sees is fixed).
- Impacted Docs: `docs/domain/invariants.md` (INV-PRIV-003); `docs/ui/pages/admin/crm/spec.md`.
- Next Action: extend #6228 and #6225; the guard of INV-PRIV-003 (the Task of D19) covers the constant.

## DEC-271
- Title: The student card — the header, «Написати» and «Подзвонити», five rows, the note, «Записати» (D25 S1–S5, K3, K4, K6)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D25-host-sees.md` D25-S1…S5 and §6a (K3, K4, K6).
- Supplemented: **Supplemented by DEC-277 (D27-S6):** the card has the block «Звідки в списку».
- Owner: Danylo
- Related: #7286, #7402, #7419, #6562, DEC-153, DEC-216, DEC-257, DEC-262, INV-PRIV-003
- Decision:
  1. **D25-S1. The header:** avatar, name, «ходить з <місяць>», the contact status («телефон розкрито / контакт не розкрито»).
  2. **D25-S2 + D25-K4. Actions:** **«Написати»** — a conversation (DEC-262); **«Подзвонити»** — only if the student disclosed the phone (DEC-153), otherwise there is no button. **`mailto:` is not shown at all;** #6562 is rewritten.
  3. **D25-S3. Rows:** Абонемент (the rest, the term) · Відвідування (total, last) · Наступне · Оплати (the last payment) · Навчання (the plan and the progress). Each leads to its own section. **D25-K6:** «Навчання» is hidden for a client without an account.
  4. **D25-S4 + D25-K3. The note** (`Client.PrivateNote`, `SetClientNoteCommand`) is seen **only by the owner and the administrators of the space** (DEC-257); the student does not see it; it **is part of the export of the person's data on request**. Today it is **not** in the export — **a GDPR defect**, filed as its own Task (P2).
  5. **D25-S5.** In the dock «Записати» — to enrol the student in a class (a sheet of choice).
- Refines: DEC-153 (**Supplemented:** the call is the only reach glyph; no `mailto:`); DEC-216 (the section «Учні» gets the card).
- Impacted Docs: `docs/ui/pages/admin/crm/spec.md`; privacy (`PrivacyRequest` export).
- Next Action: Task «CRM + Privacy: `PrivateNote` in the export on request» (P2); Task «Web: the student card — a summary of Memberships, Attendance, Scheduling, Payments, LearningPaths»; rewrite #6562.

## DEC-272
- Title: The word «борг» is not used until there is a debt mechanic (D25 W1, K7)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D25-host-sees.md` D25-W1 and §6a (K7).
- Owner: Danylo
- Related: #7286, #7402, #7419, #7323, DEC-271
- Decision:
  1. **D25-W1.** There is no word «борг» while there is no mechanic of a debt. In its place: «Оплати · останнє 450 ₴ · 2 жовт.» in the card, «чекає 250 ₴» in the list of students (an unpaid booking with a deadline, #7323).
  2. **D25-K7. Three occurrences in the resources are replaced:** two in `AdminResource.uk.resx` («Боргів з оренди немає», «є заборгованість») and one in `PublicResource.uk.resx` («Борг лишається за учнем…»); the public line is rephrased by meaning («неоплачений запис»).
- Impacted Docs: `docs/domain/ubiquitous-language.md`; the resources.
- Next Action: Task «Vocabulary: replace «борг»» (P3); depends on the deadline of #7323 for «чекає N ₴».

## DEC-273
- Title: The countdown strip in «Актуальне», the personal threshold, and one rule for hiding a banner (D26 C1–C3, K1–K3, K12)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D26-before-class.md` D26-C1…C3 and §6a (K1, K2, K3, K12).
- Owner: Danylo
- Related: #7286, #7402, #7371, #7376, DEC-232, DEC-234, DEC-265, DEC-266, INV-SCH-012
- Decision:
  1. **D26-C1. The strip.** When less than the threshold remains to a class the person is booked to, the top of «Актуальне» carries a **tinted strip**: the minutes as a large number, the title, the time and the hall, «Маршрут». For an online class — «Приєднатися» (D17-O2). A tap opens the sheet of the booked class (DEC-274).
  2. **D26-K2. Before the join window** (INV-SCH-012) the strip of an online class reads «Приєднатися відкриється о HH:mm» and carries no link.
  3. **D26-K3. One surface:** the strip **is** the surface of #7376 (D17-O2); there is one banner, and #7376 is rewritten under D26-C1.
  4. **D26-C2 + D26-K12. The threshold is 60 minutes by default** and one personal setting per actor — `PlatformCountdownPreference` (DEC-234, #7371, not built); «Зараз» of DEC-265 reads the same value.
  5. **D26-C3. Any banner at the top of «Актуальне» (the countdown, the alarm of DEC-266) has ✕ «Сховати».** A hidden banner does not return until the next event (the next class or the next alarm).
  6. **D26-K1. The episode and where the mark lives.** An alarm episode is «slot + the moment the alarm began» (or the id of the source event, #7348); a countdown is per slot. The «hidden» mark is stored **on the actor**, not in the browser. It is compatible with DEC-266 (a dismissed alarm banner does not return until the next alarm).
- Refines: DEC-234 (**Supplemented:** the default is 60 minutes, one value for the strip and for «Зараз»); DEC-266 (**Supplemented:** the rule of hiding is general); DEC-232 (**Supplemented:** the strip is the surface of «Приєднатися» in «Актуальне»); DEC-265 (**Supplemented:** «Зараз» reads the personal threshold).
- Impacted Docs: `docs/ui/pages/me/feed/spec.md`; `docs/ui/redesign/briefs/A-10-feed.md`; `docs/ui/page-canon.md` §5.
- Next Action: extend #7371 (default 60, one value) and #7376 (rewrite under D26-C1); Task «Web/Notifications: the «hidden until the next event» mark on the actor» (P3).

## DEC-274
- Title: The booked class sheet — where, what to bring, cancel without refund after the window of the slot's owner (D26 B1–B3, K4–K7)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D26-before-class.md` D26-B1…B3 and §6a (K4, K5, K6, K7).
- Owner: Danylo
- Related: #7286, #7402, #7235, #7416, DEC-094, DEC-204, DEC-230, DEC-253, DEC-255, DEC-276
- Decision:
  1. **D26-B1. The sheet** follows K1–K4 of DEC-230: the title · «Записано · хто · де» · the time with «через N хв» · **Де** (the address with its refinement + «Маршрут») · **Що взяти** · **Скасувати**.
  2. **D26-K4. After the window the cancellation is «Скасувати без повернення».** The cancellation is **allowed**, the payment is **not returned**, the seat goes to the first in the queue. There is **no paid late cancellation and no new money mechanic.** In the sheet: «Скасувати · без повернення оплати · вікно минуло о 15:00»; in the dock «Скасувати без повернення». Inside the window: «безкоштовно до 15:00». Today `Booking.Cancel` throws `booking.cancellation_window_expired` and the client maps it to `CancelOutcome.WindowClosed` («Скасування вже недоступне») — both change to a cancellation without a refund.
  3. **D26-K5. The window is the slot owner's** (DEC-094): a studio — `Tenant.CancellationWindowHours` (default 4), a teacher («особисто», a rented hall) — `PractitionerProfile.CancellationWindowHours`. **The sheet of a booked class exists for a slot with no studio too:** the `RequireTenantId` guard in `EventDetailClient` is removed.
  4. **D26-B2 + D26-K6.** At the bottom «У календар · У Wallet» side by side. «У календар» opens the block of DEC-253 (Google · Apple · Outlook · .ics); «У Wallet» is a separate button, shown by platform — iOS Apple Wallet, Android Google Wallet, desktop both — and an unsupported platform gets a clear refusal. The dock: «Скасувати запис».
  5. **D26-B3 + D26-K7. «Що взяти з собою»** is an optional field (≤ 200) in the **collapsed block «Додатково» of step 1** of the wizard; it is copied into a series; shown in the sheet and on the **back** of the pass, **never on the lock screen**. An edit after bookings does not notify; the pass updates.
- Refines: DEC-230 (**Supplemented:** the booked class sheet); DEC-253 (**Supplemented:** «У календар» opens the block, «У Wallet» beside it); DEC-204 item 1 (**Supplemented:** «Додатково» in step 1); DEC-094 (**Supplemented:** the cancellation window is the owner's).
- Impacted Docs: `docs/ui/pages/me/event/[SlotId]/spec.md`; `docs/ui/redesign/briefs/A-41-detail-sheets.md`, `I4-event-form.md`; `docs/domain/aggregates.md` (Booking, Scheduling).
- Next Action: Task «Booking: cancellation after the window without a refund» (P2); Task «Scheduling: `WhatToBring`, copied into a series» (P3); Task «Web: the booked class sheet for a slot with no studio».

## DEC-275
- Title: The pass in Apple Wallet and Google Wallet — the direction; the decision on the issuer and the keys waits for the research (D26 W1–W3, K8–K11)
- Status: **RATIFIED AS A DIRECTION BY THE OWNER 2026-10-13** — `decisions-D26-before-class.md` D26-W1…W3 and §6a (K8, K9, K10, K11). The implementation is gated by #7232 and ADR-0027.
- Owner: Danylo
- Related: #7286, #7402, #7232, #7230, #7427, DEC-201, DEC-255, DEC-274
- Decision:
  1. **D26-W1. The content:** the logo and the name, the title, the date, the time, the hall, who leads, the address. **D26-K11:** the name and the logo are the **organiser of the slot's** (D21-O2): a studio — its logo; «особисто» — the teacher's name and photo.
  2. **D26-W2. No QR:** presence is marked as now (D14-T).
  3. **D26-W3. The pass updates itself** on a change of the time, the place or the leader (DEC-201, DEC-255); a cancelled booking marks the pass «скасовано». The reminder on the lock screen **at the countdown threshold is a hypothesis of #7232 (item 3), not a promise** (D26-K8).
  4. **D26-K9. A guest without an account** gets a one-time link to the pass, with no device registration and no promise of updates. The store is platform-owned: `WalletPass {bookingRef, serial, authToken, devices}`.
  5. **D26-K10.** The consumers of `ScheduleUpdated`, `BookingCancelled` and `SlotLeaderReplaced` for Wallet arrive with the Wallet Task; the dependency on #7427 is explicit. Today `ScheduleUpdated` is read by the calendar sync and the Telegram announcements only.
  6. **D26-K8. Gate.** This record is the direction. ADR-0027 (the issuer — platform or per studio; certificates and keys in configuration, as VAPID; the privacy of the content on the lock screen) and the implementation Tasks follow the result of **#7232**.
- Impacted Docs: `docs/adr/` (ADR-0027, after #7232); `docs/ui/pages/me/event/[SlotId]/spec.md`.
- Next Action: finish #7232 (build / defer, issuer model, matrix); then ADR-0027 and Tasks «Wallet: issue, sign, update, `WalletPass`».

## DEC-276
- Title: Lists of people are not merged between owners; a booking follows the owner of the slot, not the tenant of the place (D27 G1–G4, K1, K8)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D27-people-lists.md` D27-G1…G4 and §7a (K1, K8, data).
- Supplemented: **Supplemented by DEC-281, DEC-282, DEC-283 (D28):** no account-less path and no path without a code on a practitioner's slot; the queue works for an actor subject; a rented slot shows the teacher in «Мої викладачі».
- Owner: Danylo
- Related: #7286, #7402, #7472, DEC-094, DEC-097, DEC-119, DEC-123, DEC-133, DEC-153, DEC-238, DEC-249, INV-PRIV-003, INV-REL-003
- Decision:
  1. **D27-G1. No merging between owners.** A space (a tenant, CRM `Client`) and a teacher (the platform, `TeacherStudentEdge` / `TeacherClientAct`) are different owners of data; one person has a separate record at each. The same person sees «Учні» as a space owner and «Мої учні» as a teacher.
  2. **D27-G2 + D27-K1. A booking follows the slot's owner** (`SlotOwner`), not the tenant of the place. **Variant B:** the booking **keeps the tenant of the place** (the hall, the alarm, the count in the hall's day) and its **subject is the student's `PlatformActor`**; the host's `Client` is **not created**. The owner of the student's data is the renting teacher (a `StudentProfile` + an edge, as for a venue-less class); the host sees **only the number** in the day of the hall. The payment goes to the slot's owner as before (DEC-094).
  3. **Refinement of DEC-119.** The rule «`Subject.Kind == PlatformActor` iff the booking has no tenant» is replaced: the subject and the tenant of a booking are two axes, as `SlotOwner` and `TenantId` are on a slot. A `Client` subject remains for a slot the tenant owns; a `PlatformActor` subject may carry a tenant when the slot's owner is a practitioner. Tenant-scoped readers (`GetBySlotAsync(tenantId, slotId)`: the roster, the reminders, the reflection) keep seeing such a booking; **none of them gives the host a name** (a test).
  4. **Routing.** One Web selector «whose booking is it» by `slot.Owner.Kind` replaces the copies of the condition. The call points are `PublicBookingEndpoints`, `PublicBookingGuestRegisterEndpoints`, `EventDetailClient`, `RescheduleClient`, `TelegramBookingAdapter`, `WidgetBookingClient` (linked and unlinked), `ConductorPhoneAddClient`, `BookingAdminClient`. The refusal `booking.not_a_venueless_slot` is replaced by the rule by owner. A guest on a teacher's slot **must get an account** (the unlinked path of #6213 does not apply). A plan purchase (`MembershipPurchaseClient`) is not a slot booking and stays with the plan's tenant.
  5. **D27-K8.** An owner who leads «особисто» in their own hall (D21 `Self`): the student is in «Мої учні», not in «Учні» of the space (G1).
  6. **Existing data.** Clients whose bookings are only on renters' slots (created before G2) **stay** in «Учні» of the space; new ones are not created.
  7. **D27-G3.** A student does not see other students: aggregates from 3 without names (INV-PRIV-003); no public counter (D19-C8). **D27-G4.** The map W13-01 is the canon «who is in which list»; every new point that creates a record of a person is added to it and to a DEC.
- Refines: DEC-119 (**Superseded in part:** the axis rule); DEC-094 (**Supplemented:** the data of a student of a rented slot belongs to the renter); DEC-123 (**Supplemented:** the edge of a rented slot is formed by the booking).
- Impacted Docs: `docs/domain/aggregates.md` (Booking); `docs/domain/invariants.md`; `docs/ui/redesign/surfaces-inventory.md` (the map W13-01).
- Next Action: Task «Booking + Web: routing of a booking by the slot's owner» (P1, a test per call point); Task «Booking: readers of a booking with an actor subject and a tenant».

## DEC-277
- Title: Students of a space — sources, segments by attendance, import, de-duplication (D27 S1–S7, K5, K7)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D27-people-lists.md` D27-S1…S7 and §7a (K5, K7).
- Owner: Danylo
- Related: #7286, #7402, #7472, #7356, #4335, #6562, DEC-133, DEC-216, DEC-251, DEC-271, DEC-276
- Decision:
  1. **D27-S1. The source tag «Звідки»:** **запис** (a platform participant, `ResolveOrCreateLinked`) · **абонемент** (a purchase) · **ведучий за телефоном** (#6362) · **гість** (no account: the widget, `/s` without registration, «Гість») · **вручну** (`CreateClientCommand`) · **імпорт**. The tag is derived from the existing paths, **no new aggregate**.
  2. **D27-S2.** A person without an account: a dashed avatar and «Запросити» (`ClientInvitation` → `Client.Link`); no messages (D24-K3).
  3. **D27-S3 + D27-K5. Segments by attendance, not by the CRM status,** mutually exclusive: **Нові** — the first attendance ≤ 30 days; **Ходять** — a visit ≤ 30 days and not new; **Зникли** — the last visit > 30 days; **Усі**. The threshold is **one constant, 30 days**. A read «the last visit of a client» is needed (none exists today).
  4. **D27-S4 + D27-K7. Import of clients** (CSV / paste) by the mechanism of #4335 (DEC-251): a preview, the errors by row with «продовжити / виправити». Imported are without an account, tag «імпорт». A phone matching an existing student → the row «Перевірте» with «Обʼєднати»; a row **without a phone → «Виправити»**; a repeated import is idempotent; the switch «Надіслати запрошення всім» (SMS) is off by default.
  5. **D27-S5. De-duplication:** linked — by (tenant, actor), then by email (as now); unlinked — by (tenant, phone) on exactly one match (no unique index on a phone exists today). The host gets **a merge of two `Client`** and a rule on the phone.
  6. **D27-S6.** The student card has the block **«Звідки в списку»** (the source and the date); the note is for the owner and the administrators (DEC-271).
  7. **D27-S7. Filters:** Без облікового запису · Чекає оплату · Абонемент закінчується · Звідки.
- Refines: DEC-216 (**Supplemented:** the segments are by attendance, mutually exclusive, 30 days); DEC-251 (**Supplemented:** the same mechanism imports clients); DEC-271 (**Supplemented:** «Звідки в списку»).
- Impacted Docs: `docs/ui/pages/admin/crm/spec.md`; `docs/ui/redesign/briefs/C-18-people.md`.
- Next Action: extend #7356 (the read of the last visit, the constant, the definitions); extend #4335; Tasks «CRM: the source tag», «CRM: merge of two clients and the phone rule», «CRM + Web: import of clients».

## DEC-278
- Title: «Мої учні» of a teacher — sources, the students of a studio as a name and a count, erasure is mandatory (D27 T1–T6, K2, K3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D27-people-lists.md` D27-T1…T6 and §7a (K2, K3).
- Owner: Danylo
- Related: #7286, #7402, #7472, #7356, #6652, #4953, DEC-097, DEC-123, DEC-153, DEC-276, DEC-277, INV-REL-003, INV-REL-005
- Decision:
  1. **D27-T1.** «Мої учні» is a new item of Меню → Викладання (tabs «Огляд · Учні · Виплати · Сторінка»); the same segments (DEC-277); a separate tab **«Підписники»** (names, the block — as now).
  2. **D27-T2. Sources:** **особисто** / **онлайн** (a venue-less booking forms the edge automatically) · **оренда · зал** (DEC-276) · **запрошення** (`TeacherStudentInvitation`). A pending invitation is not shown (14 days, then scrubbed).
  3. **D27-T3 + D27-K2/K3. The students of a studio where the teacher leads** stay in their list (as now: `TeacherClientAct` on `OccurrenceSealed`), tagged «<Студія> · студія», but **only the name and the number of their classes** — no contact, payments, plan or the studio's notes. The tag is **read at display** by `OccurrenceRef` (through the occurrence's tenant, composed in Web); **the chain row is not changed** (`TeacherClientAct` carries no tenant, DEC-097, INV-REL-003, INV-REL-005). A contact only through the edge and the disclosure (DEC-153).
  4. **D27-T4. Erasure is mandatory.** `ClientDataErased` of a studio must scrub the copy of the name at the teacher (`TeacherClientProfile.ScrubOnClientDataErased`). **A GDPR defect, P2:** the method exists and **has no consumer**. The label is a one-time copy of the studio's `FirstName` (DEC-097).
  5. **D27-T5.** A person without an account is **not** in a teacher's list and no new entity is introduced: the way is an invitation.
  6. **D27-T6. The teacher's student card:** Відвідування (your classes) · Наступне · Оплати вам · Навчання (your plan); «Звідки в списку»; **no studio note**.
- Refines: DEC-097 (**Supplemented:** the display is cut to a name, a count and a tag; the erasure consumer is required); DEC-269 (**Supplemented:** «Мої учні» sits beside the overview).
- Impacted Docs: a new spec `docs/ui/pages/practitioner/students/spec.md` (today only `students/invite` exists — the spec is written first by the Feature); `docs/domain/invariants.md` (INV-REL-003…006); privacy.
- Next Action: Task «Relationships: a consumer of `ClientDataErased` → `ScrubOnClientDataErased`» (P2); Task «Web: «Мої учні» — the menu item, the segments, «Підписники», the cut display»; extend #7356.

## DEC-279
- Title: «Доступи» screen and the role policy that protects the lists (D27 A1–A3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D27-people-lists.md` D27-A1…A3.
- Owner: Danylo
- Related: #7286, #7402, #7472, #7435, #7412, DEC-257, DEC-271, INV-PRIV-003
- Decision:
  1. **D27-A1. The screen «Доступи»:** the owner · the administrators (+ «Додати адміністратора», an invitation · pending); a panel «Може / Лише власник» by D23-K2 (DEC-257); «Забрати доступ».
  2. **D27-A2. A role policy** (the owner / an administrator) closes the groups `/clients`, `/bookings`, `/orders` and `PeopleClient`; **a single `tenant_id` claim is no longer enough.** Today these groups hold `RequireAuthorization()` and the claim, which only a host account carries (`AssignTenant` at onboarding). With «Доступи» the tenant accounts become several, so the policy **blocks the launch of «Доступи»**.
  3. **D27-A3.** The guard of INV-PRIV-003 (#7412) covers `/clients`, `/bookings`, `/orders`, `PeopleClient` and `PastClassClient`.
- Refines: DEC-257 (**Supplemented:** the screen and the dependency of the policy).
- Impacted Docs: `docs/architecture/authorization-model.md`; `docs/ui/pages/settings/spec.md`.
- Next Action: extend #7435 and #7412; Task «Web + Platform: a role policy on `/clients`, `/bookings`, `/orders`, `PeopleClient`» (P2).

## DEC-280
- Title: Wide screens ≥ 1024 — a rail, a list and a right panel (D27 W1, W2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D27-people-lists.md` D27-W1, D27-W2.
- Owner: Danylo
- Related: #7286, #7402, #7472, DEC-207, DEC-255, DEC-262, DEC-268, DEC-271, DEC-274
- Decision:
  1. **D27-W1.** From 1024: a rail + a list + a right panel (as DeskSpace and DeskActual). «Учні»: a list + the student card; «Вхідні»: conversations + a conversation with the input and «Шаблони»; settings: the tree + a section + a panel; the overview: four numbers in a row, charts in two columns.
  2. **D27-W2. No new decisions** for the row «Широкі екрани · хвилі 8, 9, 12»: «Як пройшло?» and the booked class with the countdown — a panel to the right of «Актуальне» of the student; a leader replacement — a panel to the right of «Розклад»; the wizard steps «Хто й скільки» and «Перевірка» — the layout of D20, D21 and D26.
- Refines: DEC-207 (**Supplemented:** the wide-screen layout of the people and inbox surfaces).
- Impacted Docs: `docs/ui/component-canon.md` (FlowMasterDetail, DeskSpace, DeskActual); the canvas rows W13-04…W13-06 and W13-11…W13-15.
- Next Action: none beyond the canon; the surfaces use the existing master-detail component.

## DEC-281
- Title: The guest booking form — the account switch, the marketing consent «Новини простору», consent by action with a recorded version (D28 B1–B4, K1, K2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D28-consents-limits.md` D28-B1…B4 and §9a (K1, K2 and the report's proposals K3–K5).
- Supplemented: **Supplemented by DEC-298 (D33-P1):** the guest form of an instructor's event has no «Обліковий запис» switch and the toggle «Новини <імʼя викладача>».
- Supplemented: **Supplemented by DEC-290 (D32-A6, K-A6):** the consent given at sign-in is recorded through `ConsentRecord` with the channel `sign-in`; DEC-293 keeps «consent by the act» until #1411 decides.
- Supplemented: **Supplemented by DEC-288 (D30-K1, K5):** in the widget the form has no account switch and the consent channel is `widget`.
- Owner: Danylo
- Related: #7286, #7402, #7491, #6213, #1411, #7408, DEC-032, DEC-133, DEC-240, DEC-276
- Decision:
  1. **D28-B1. The switch «Обліковий запис FlowOS»** under «Імʼя · Телефон» (see own bookings, get messages · a code by SMS) is **on by default** (the code already defaults the checkbox ON). Off — a booking without an account (#6213): a `Client` without `LinkedActorId`, no messages in FlowOS (D24-K3). **On a slot a practitioner owns the switch is not offered** — a guest there must get an account (DEC-276 item 4).
  2. **D28-B2. «Новини простору»** is a separate consent, **off by default**: the space's marketing mailing (new classes, schedule changes). Without it only the messages about the booking arrive. Stored on the `Client`, withdrawn by a link in the message (a person without an account has no actor to sign in as), checked before every mailing of the space.
  3. **D28-B3 + D28-K1/K2. Consent by action, no checkbox,** accepted **until #1411 decides**: the line under the form reads «Записуючись, ви погоджуєтесь з умовами FlowOS і політикою приватності. Простір бачить ваші імʼя й телефон.» There is **no document «умови простору»**; the links are the platform's `/terms` and `/privacy`. If an explicit mark is required only this element changes.
  4. **D28-B4. The fact of consent is recorded** with the version of the **platform's** terms and policy (`LegalDocument.Version`), the time and the channel (`/s`, widget): a `ConsentRecord` on the booking / client, **separate from `AttributionInfo`** (utm). Today consent is the boolean `GdprConsentGiven = true` set by the act, with no version and no time.
- Refines: DEC-240 (**Refined:** the text of the consent line and the two switches); DEC-032 (**Supplemented:** the recorded version); DEC-276 (**Supplemented:** no account-less path on a practitioner's slot).
- Impacted Docs: `docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md`; `docs/ui/redesign/briefs/D-05-booking.md`; `docs/domain/aggregates.md` (CRM, Booking).
- Next Action: Task «Booking + Web: the account switch and `ConsentRecord`» (P2); Task «CRM + Notifications: the «Новини простору» consent — storage, withdrawal by link, the check in mailings» (P2); a note on #1411.

## DEC-282
- Title: The last seat is taken — the queue, also for an actor subject; the SMS code — 3 attempts per purpose, a 60-second resend, a path without a code (D28 T1–T2, C1–C3, K6, K7, K9)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D28-consents-limits.md` D28-T1, T2, C1…C3 and §9a (K6, K7, K9 and the report's proposals K8).
- Supplemented: **Supplemented by DEC-290 (D32-K3):** the attempts of the code of the door are a parameter of the purpose of sign-in.
- Supplemented: **Supplemented by DEC-288 (D30-K4):** the widget has no path without a code and no queue.
- Owner: Danylo
- Related: #7286, #7402, #7491, #6213, #7353, DEC-133, DEC-213, DEC-240, DEC-276, DEC-281
- Decision:
  1. **D28-T1.** If the last seat is taken between the opening of the form and the sending, a plate «Останнє місце щойно зайняли» explains it; the name and the phone **stay**. Today the booking page shows the generic `Booking.Error.ClassFull` and has no queue; after a registration the person is already signed in.
  2. **D28-T2 + D28-K6. The main key is «Стати в чергу · ви N-а»,** beside it «Інші заняття сьогодні». The queue is the existing mechanic (D14-S, #7353) and **works for a booking with an actor subject** (a practitioner's slot, DEC-276) the same way as for a client of a space.
  3. **D28-C1 + D28-K7. 6 digits, 3 attempts,** after an error «Код не підходить · ще N спроби». **The number of attempts is a parameter of the purpose `UnauthenticatedBooking`,** not of all doors (`PhoneVerificationCode.MaxAttempts = 5` stays for sign-in, registration and the account-key change); the answer carries `attemptsLeft` (today only the codes `OtpIncorrect` / `OtpAttemptsExceeded`).
  4. **D28-C2. A resend after 60 seconds** with the counter «Надіслати ще раз через 0:42», **enforced on the server** per number and purpose (today only a per-IP window, `BookingPhoneOtpSend`: 5 per 10 minutes); «Змінити номер» stays beside the number.
  5. **D28-C3 + D28-K9. «Записатися без облікового запису» is a path without a code.** The phone is **not confirmed**: the space sees «телефон не підтверджено». Consequence: an unconfirmed phone **does not match** an existing client by phone (DEC-133, #6213: the dedup key is a verified phone); a new record is created and the host merges (DEC-277). The path is not offered on a practitioner's slot (DEC-281).
- Refines: DEC-213 (**Supplemented:** the queue is offered at the lost seat); DEC-276 (**Supplemented:** the queue for an actor subject); DEC-133 (**Supplemented:** an unconfirmed phone is never a dedup key).
- Impacted Docs: `docs/ui/pages/s/[Slug]/book/[SlotId]/spec.md`; `docs/ui/redesign/briefs/D-05-booking.md`.
- Next Action: Task «Booking + Web: the lost seat → the queue, with the input kept» (P2, after #7353); Task «Platform: OTP — attempts per purpose, `attemptsLeft`, a resend interval per number» (P2); a decision in the Task on the queue entry of an actor subject.

## DEC-283
- Title: «Мої викладачі» — one surface for the links, the disclosure per edge, closing a link is irreversible (D28 M1–M4, K10, K11, K13)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D28-consents-limits.md` D28-M1…M4 and §9a (K10, K11, K13 and the report's proposals K12).
- Owner: Danylo
- Related: #7286, #7402, #7491, #6562, #6950, DEC-032, DEC-153, DEC-276, DEC-277, INV-REL-007
- Decision:
  1. **D28-M1 + D28-K13. Меню → Моє → «Мої викладачі»** lists the teachers with whom there is a link (`TeacherStudentEdge`) and the spaces where the person is booked; under the name what is visible («бачить телефон» / «лише повідомлення у FlowOS»). It **replaces the student's lens of «Люди» in settings** (#6950); «Люди» stays for a teacher and a space.
  2. **D28-M2 + D28-K10. The sheet «Що бачить <ім'я>»:** the switches **Телефон** and **Email**. The disclosure is **an override per edge on top of the global setting** (today one phone and one email per student for all teachers, `StudentProfile.DisclosedTeacherPhone / Email`, DEC-153 item 2); an existing edge inherits the global value. Messages in FlowOS — «завжди» while there is a link.
  3. **D28-M3 + D28-K11. «Прибрати з моїх викладачів» closes the link and it is irreversible** (INV-REL-007: `IsChannelOpen = false` is terminal): the contact is hidden, writing is impossible, the bookings stay. A sheet asks: «Марія не бачитиме контакт і не зможе писати. Записи лишаються. Повернути звʼязок — лише новим записом або її запрошенням.» The edge row stays (`RevokeChannel` does not delete it).
  4. **D28-M4 + report K12.** The spaces are read-only: «імʼя й телефон із запису · власник і адміністратори» (DEC-032, D27). A space appears only where a `Client` exists; for a rented slot the teacher is shown, not the space (DEC-276). The deletion of data at a space is a request for erasure (GDPR), not here.
- Refines: DEC-153 (**Refined:** the disclosure is per edge over the global value); DEC-276 (**Supplemented:** a rented slot shows the teacher).
- Impacted Docs: `docs/ui/components/PeopleSettingsBody/spec.md`, `docs/ui/components/TeacherContactConsent/spec.md`; `docs/ui/pages/me/settings/spec.md`; `docs/ui/redesign/briefs/C-18-people.md`.
- Next Action: Task «Relationships: a disclosure override per edge» (P2); Feature «Мої викладачі» (P2); extend #6562.

## DEC-284
- Title: The hall quota on step 5 and «Без оренди»; the evening tariff «Від – До», charged by the rental step (D28 Q1–Q2, E1–E3, K15–K17)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D28-consents-limits.md` D28-Q1, Q2, E1…E3 and §9a (K15, K16, K17 and the report's proposal K14).
- Owner: Danylo
- Related: #7286, #7402, #7491, #7340, #7342, #7337, #7338, DEC-221, DEC-224, DEC-228, DEC-231, DEC-237
- Decision:
  1. **D28-Q1.** An excess of the quota of halls for rent is seen **at once on step 5** of the premises wizard: a red row «2 з 1 · понад ліміт» and which hall is already rented out.
  2. **D28-Q2.** In the dock **«Без оренди»** (create the hall without renting; the own schedule works) and **«Активувати Pro»**. The server check is the same (#7342).
  3. **Order of work (report K14).** `IPlanQuotaQuery` (#7340) → the check at `IsRentable` (#7342) → step 5. Neither the quota query nor `IsRentable` exists in code today.
  4. **D28-E1. The border of the evening is «Від – До»,** by default 18:00–22:00, in «Правила оренди» → «Вечір». **D28-K15:** outside the window the **day tariff** applies.
  5. **D28-E2 + D28-K16. The price is counted by the rental step** from the rules (30 minutes); each step is charged at **the tariff of its hour**; «half an hour = half an hour's price» is withdrawn. The example in the sheet: «17:00–19:00 = 300 ₴ + 400 ₴».
  6. **D28-E3 + D28-K17.** «Вихідні — увесь день за вечірнім» is an option, **off by default**; weekends are **Saturday and Sunday** in the studio's time zone, **no holidays**.
  7. **What exists.** `RentalTerms` is not built (#7337, #7338); the evening price is one field in DEC-228. The earlier note «вечір з 17:00» in #7338 is replaced by the window.
- Refines: DEC-228 (**Refined:** the evening is a window «від–до»; the step is the rental step); DEC-224 (**Supplemented:** the quota on step 5); DEC-221 (**Supplemented:** the quota is shown at creation).
- Impacted Docs: `docs/ui/pages/practitioner/venues/spec.md`; `docs/ui/redesign/briefs/C-32-space-bookings-policies.md`.
- Next Action: extend #7342 («Без оренди», step 5) and #7338 (the window, the per-step price, weekends); Task «Leasing + Web: the quota row on step 5» (P2, after #7340/#7342).

## DEC-285
- Title: The connection band instead of the reconnect card, the automatic reload with a component draft store, the offline data cache as a separate decision (D29 C1–C4, K1–K9)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D29-connection-empty.md` D29-C1…C4 and §2a (K1…K9).
- Owner: Danylo
- Related: #7286, #7402, #7492, #7242, #7239, #7241, #6622, #3897, #3839, #7306, DEC-204, DEC-263
- Decision:
  1. **D29-C1 + K2 + K3 + K9. A thin band under the header** replaces the card of `#components-reconnect-modal` (#3897): «Немає звʼязку. Перепідключаємось — дії поки недоступні». The screen stays readable, the content muted, the buttons inert; **no modal and no «Reload»**. The band appears after a **delay of 1–2 s** (a constant, refined by the telemetry of #7239). Blazor Server does not queue actions, so nothing is promised to «wait». A manual «Сторінку не вдалося оновити · Оновити» remains **only** while the automatic reload is cooling down (30 s).
  2. **D29-C2 + K8. No internet** — the same band: «Немає інтернету. Дії недоступні, доки звʼязок не повернеться» **only when `navigator.onLine === false`**, otherwise «Немає звʼязку»; no claim of accuracy.
  3. **D29-K1. «Показуємо збережене» is not promised.** An offline cache of data contradicts the guarantee of `service-worker.js` (#3839: only a fixed list of tenant-agnostic static assets is cached, nothing carrying tenant or user data) and needs **its own DEC and an ADR** — storage by actor, term, cleaning at sign-out and at a change of account or space, a shared phone. Until then the guarantee stands.
  4. **D29-C3 + K4. A lost circuit (#7242):** the page reloads itself, the typed text is restored from the draft, the band «Сторінку оновлено. Чернетку збережено» with ✕; the data are fresh (D22-L4). A **dirty screen reloads only when the draft is guaranteed written**; otherwise the earlier warning stays; the 30-second guard against a loop stays.
  5. **D29-C4 + K5 + K7. The draft:** a component store `IDraftStore` through JS interop; the component puts the value back in `OnInitialized`, **JS does not set the DOM**. The key is **`actorId + screen + object`**; the term is the session of the tab; cleared on sending and **at sign-out** (the same message that clears the cache of the service worker); excluded by field attributes — `type=password`, `autocomplete=one-time-code`, the payment fields.
  6. **D29-K6. The wizard has only the server draft** (D13-W, DEC-204 item 7, `ScheduleSlot.CreateDraft`, #7306); the store does not duplicate it. Until #7306 the wizard has no draft.
  7. **What exists.** An own card with «Повторити» / «Перезавантажити»; the auto-reload of a **clean** screen (#6622) with a 30-second cooldown; the telemetry of reconnect episodes (#7239); no drafts, no online / offline events; the retention of a circuit stays at the default of 3 minutes, a number to be decided by #7242 (ADR-0008).
- Refines: DEC-263 (**Supplemented:** the reconnect behaviour of D22-L4); DEC-204 item 7 (**Supplemented:** the wizard has no second draft).
- Impacted Docs: `docs/ui/pages/me/feed/spec.md`; `docs/ui/component-canon.md`; `docs/ui/redesign/briefs/A-10-feed.md`.
- Next Action: extend #7242 (the band, the automatic reload; the retention number stays its decision); Task «Web: the connection band» (P2); Task «Web: `IDraftStore` and restoration in components» (P2); Task «ADR: the offline cache of data» then its implementation (P3).

## DEC-286
- Title: Empty states — how a list fills; `FlowEmptyState` gets `Title` and `Steps`; a zero counter is not shown (D29 E1–E6, K10–K14)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D29-connection-empty.md` D29-E1…E6 and §2a (K10…K14).
- Owner: Danylo
- Related: #7286, #7402, #7492, #7489, #7459, #7468, DEC-262, DEC-268, DEC-278, DEC-283
- Decision:
  1. **D29-E1 + K10. An empty state says how the list fills:** a title, one line, **2–3 numbered ways**, one action. `FlowEmptyState` gains **`Title` and `Steps`**; the action stays **one**. The spec and the mockup come first.
  2. **D29-K12. Applied on pages and tabs, not in the cells of the feed** (there — the assist rows, §0 / §6a).
  3. **D29-E2. «Мої учні»:** booked to your class (in person, online, in a rented hall) · accepted an invitation · came to your class in a studio (a name only). Action «Запросити учня».
  4. **D29-E3 + K11. «Повідомлення»:** write to a student from the card · write to the booked from the class sheet · students write to you if you are linked. **No action** — an accepted exception.
  5. **D29-E4. «Огляд»:** the numbers after the first closed class, the comparison after a full period; «надійшло» after the first payment or rent; demand from 3 people. Action «Відкрити розклад».
  6. **D29-E5 + K14. «Мої викладачі»:** appears after a booking or an accepted invitation; the phone is not visible until you open it. Action «Знайти заняття».
  7. **D29-E6 + K13. A zero counter in a tab («Повідомлення · 2») is not shown** — one rule in the canon (§ counters), not per surface.
- Refines: `component-canon.md` §4 «Empty state» (**Refined:** a title and numbered ways; the single action stays).
- Impacted Docs: `docs/ui/components/FlowEmptyState/spec.md`; `docs/ui/component-canon.md` §4.
- Next Action: Task «Web: `FlowEmptyState` — `Title`, `Steps`» (P3); Task «canon: the zero-counter rule» (P3); extend #7489, #7459, #7468 and the «Мої викладачі» Feature.

## DEC-287
- Title: The shop order — its payment state, «Видати» in one step with the payment, cancel with the stock back (D30 S1–S4, K6–K9)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D30-shop-widget.md` D30-S1…S4 and §5a (K6, K7, K8, K9).
- Owner: Danylo
- Related: #7286, #7402, #7511, #5950, #6089, #6088, #7334, #6359, #2873, DEC-216, DEC-260, ADR-0017
- Decision:
  1. **D30-S1 + D30-K8. The payment state** is under the name in «Нові замовлення»: **«оплачено · N ₴»** (green) **only when Payments has a settlement of the order**, otherwise «оплата при видачі · N ₴». The word «карткою» is withdrawn. The axis «pending» of the old cell «Замовлення» goes (#5950; #6089 was closed as its duplicate). Today `OrderFeedItem.IsPending` reads `Order.Status == Pending`, which `Order.Place` never sets; the payment state is read from Payments in the Web composition (`OrderPlacedProvisionsPaymentsOrderHandler` provisions the Payments order, `GetOutstandingOrdersInWindowQuery` does not depend on the subject). There is **no online payment of a shop order** at present; the public shop is a catalogue, so in practice the second line shows.
  2. **D30-S2. «Видати» of a paid order** is at once, the order closes.
  3. **D30-S3 + D30-K7. «Видати» of an unpaid order** opens a sheet: the lines, «Оплата · при видачі», «Як платить» — Картка · Tap to Phone / Готівка by the connected ways (DEC-260). The key **«Отримати N ₴ і видати»** does payment and issue **in one step**: **the settlement first (Payments), then the issue (Shop)**; a repeat is idempotent; if the issue fails the settlement stays visible in «Оплати» and the order stays «до видачі». The two modules are two transactions; no saga store is introduced.
  4. **D30-S4. «Скасувати замовлення»** is red in the sheet; the goods return to stock (`CancelOrderHandler` already releases the stock; `PaymentRefundOwedOnShopOrderCancellationHandler` records a refund owed).
  5. **D30-K6. The state «видано»** is a new value `OrderStatus.Issued = 4` appended **at the end** (`Pending = 1, Confirmed = 2, Cancelled = 3`; the column is stored as an integer, so the order of existing values is untouched), together with #7334.
  6. **D30-K9. No receipt is promised.** The tax receipt (ПРРО) is its own line (#4294, #4295); the phrase «Чек — покупателю» of D30-S3 is withdrawn.
- Refines: DEC-216 (**Supplemented:** the sheet «Видати» and the payment state of «Магазин» D15-S8); DEC-260 (**Supplemented:** the ways offered at issue are the connected ones).
- Impacted Docs: `docs/ui/pages/me/feed/spec.md` («Замовлення»); `docs/ui/redesign/briefs/A-10-feed.md`; `docs/domain/aggregates.md` (Shop).
- Next Action: extend #5950, #7334, #6359; Task «Shop + Payments: «Отримати і видати», settle then issue, idempotent» (P3).

## DEC-288
- Title: The booking widget — the schedule by day, the space accent, the form of /s without the account switch, no path without a code (D30 W1–W4, K1–K5)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D30-shop-widget.md` D30-W1…W4 and §5a (K1…K5).
- Owner: Danylo
- Related: #7286, #7402, #7511, #5442, #7229, #7258, #5441, #7494, ADR-0024, DEC-259, DEC-281, DEC-282
- Decision:
  1. **D30-W1 + D30-K3. The schedule by day** (Сьогодні · Завтра · the days of the week), a row «час · назва · хто, місця · Записатися». **Full classes are not shown** (the spec of `/embed/s/{Slug}` stands: «a full class is absent, not greyed»); the header reads «Київ · лише вільні місця» and the time zone of the space is visible. **There is no «У чергу» in the widget.**
  2. **D30-W2 + D30-K2. The colour of the buttons is the space's accent;** the widget **reads** the accent, and `WidgetColour` in the widget settings is an **override** until the tenant accent exists (#5441). The AA 4.5 check is the one shared rule (`WidgetColour` already enforces it).
  3. **D30-W3 + D30-K1. The form is the form of `/s` without the switch «Обліковий запис FlowOS»:** the frame has no cookie, so an account can neither be created nor signed in (ADR-0024; the spec: no email field, no «create an account» checkbox; a phone with an account books as that account without a session). The fields: the name, the phone, «Новини простору» (off), the consent line extended with «Обліковий запис FlowOS можна створити після запису.» The account is created **after**, by the link «Створити акаунт» on the screen «Записано».
  4. **D30-W4 + D30-K4. A confirmed code is mandatory;** the path without a code of D28-K9 does not exist in the widget (a frame on a foreign site). The attempts and the resend of the purpose `UnauthenticatedBooking` (DEC-282) apply. If the last seat is taken after sending, a plate and a link to the queue on `/s`.
  5. **D30-K5.** The consent given in the widget is recorded through `ConsentRecord` (#7494) with the channel `widget`; `GdprConsentGiven: true` without a version in `WidgetBookingClient` goes.
  6. **State.** The widget is built behind `Release.Booking.EmbedWidget` (#7250 the page, #7251 the loader); turning it on is #7258.
- Refines: DEC-281 (**Supplemented:** the widget variant of the form and the channel); DEC-282 (**Supplemented:** no path without a code in the widget); DEC-259 (**Supplemented:** the widget reads the accent). ADR-0024 is not contradicted.
- Impacted Docs: `docs/ui/pages/embed/s/[Slug]/spec.md`; `docs/ui/redesign/briefs/D-05-booking.md`.
- Next Action: extend #5442, #7229, #7258; Task «Web: the widget form — no switch, the extended consent line, «Створити акаунт», the channel `widget`» (P3); Task «Web: the widget schedule by day with the space accent» (P3).

## DEC-289
- Title: Accessibility of the tokens — the light `take`, the hover, the avatar letters, the names of switches and colour radios (D31 T1–T4, L1–L2, P1)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D31-accessibility.md` D31-T1…T4, D31-L1, L2, P1 and §2a (K1…K5).
- Owner: Danylo
- Related: #7286, #7402, #7512, #5441, DEC-202, DEC-217, DEC-238, DEC-259, `docs/ui/design-tokens.md`
- Decision:
  1. **D31-T1. The light `--take` is `#58733a`** instead of `#5e7a3f`. The text of a button (`#f9f5ee` on `take`) was **4.46** — below AA for 16 px — and is **4.92**. The tints of the light theme (`--take-lo`, `--take-glow`, `--take-rgb`, `tint`, `tintBd`) are derived from the same hue (`rgba(88,115,58,…)`). The dark theme does not change.
  2. **D31-T4 + D31-K1. The hover `--take-hi` is darker than the base:** `#6e8c4a` → `#4f6a33` (`#f9f5ee` on it is **5.6**, was **3.5**). `--take-ink` `#495e30` does not change.
  3. **D31-T2. The avatar of a teacher** (`#8a9e6c`): dark letters `#2a2620` instead of light (2.6 → **5.15**); the background stays.
  4. **D31-T3.** The secondary text on light surfaces is not lighter than `#6b6458` (5.6 on `#fbf9f5`).
  5. **D31-L1. Every `role="switch"` has an accessible name** (the visible caption of the row → `aria-label`). There is no `FlowSwitch` component; the places without a name are `CookieConsent`, `StudioSettingsBody`, `AppearanceSettingsBody` (`BookingSettingsBody` has them). **D31-L2.** The colour variants of the accent are `role="radio"` with the name of the colour («Оливковий», «Синій» …).
  6. **D31-P1.** The rule for new screens: axe A/AA = 0 before hand-over, both themes. The check was axe-core 4.10 over 47 boards of waves 10–16: 2 classes of violations (41 nodes) before, 0 after. There is no axe in the repository's tests today.
  7. **D31-K3. The replacement is one change.** The token, its derivatives, the fallback literals `var(--take, #5e7a3f)` and `rgba(94,122,63,…)` (`app.css` — 8 places, `.razor.css` — 44) and `docs/ui/design-tokens.md` move **together**: `DesignTokenDocFidelityGuardTests` compares the document with `radzen-theme.css`. **This record changes neither the CSS nor `design-tokens.md`.**
- Refines: DEC-217 (**Refined:** the tints of the light theme derive from `rgba(88,115,58,…)`); DEC-238 item 10 (**Refined:** the light values `rgba(110,140,74,0.24)` / `rgba(94,122,63,0.6)` of the stronger tint follow the new hue); DEC-202 (the primary action stays tinted glass).
- Impacted Docs: `docs/ui/design-tokens.md` (with the implementation Task); `docs/ui/component-canon.md` §9; `wwwroot/css/radzen-theme.css`.
- Next Action: Task «Web: the `take` token and derivatives, the literals, `design-tokens.md` in one change» (P2); Task «Web: the avatar letter colour» (P3); Task «Web: accessible names of switches and colour radios» (P2); Task «CI: axe in component tests» (P3, a new dependency, justified in the Task).

## DEC-290
- Title: One door for sign-in and sign-up; the SMS code is the primary and Telegram the reserve; the other ways in a sheet (D32 A1–A9, K-A1, K-A5, K-A6, K3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D32-doors-errors.md` D32-A1…A9 and §6a (K-A5, K-A1, K-A6, K3, K-X1).
- Supplemented: **Supplemented by DEC-294 (D33-D1…D4):** the Telegram wait with a timer, the e-mail door as two requests (sign-in does not tell «no such e-mail» from «wrong password»), «Перевірте пошту», the new password with visible rules.
- Owner: Danylo
- Related: #7286, #7518, #7523, #7494, #7496, #5249, DEC-116, DEC-117, DEC-120, DEC-121, DEC-122, DEC-281, DEC-282
- Decision:
  1. **D32-A1 + K-A1. One door.** There is no separate «Реєстрація» in the interface. `/account/register` already redirects to `/account/sign-in?mode=register`; `mode=register` and the POST endpoint `/account/register` are removed **together**, as a separate Task.
  2. **D32-A2, A3. The welcome screen** has **Телефон** (the main one), **Ключ доступу** and the link «Інші способи»; the sheet lists **Telegram** (confirm in the bot), **Google**, **Facebook**, **E-mail** (mail and password) with the note «Ті самі кнопки — і для входу, і для нового облікового запису». The buttons of a provider follow its brand rules.
  3. **D32-A5 + D32-K-A5. The code of the door is sent by SMS** (6 digits, a resend after 60 s, «Змінити номер», as D28-C) and **«Отримати код у Telegram» is the reserve** path. **This replaces items 1 and 2 of DEC-122** («the primary branch of the door is Telegram; SMS is an alternative the person chooses») — **Superseded in part**, the cost of SMS is accepted knowingly. **The rest of DEC-122 stands:** the response does not reveal whether a number is bound to Telegram (anti-enumeration, #5249); the server does not fall back silently except after a failed send to an already chosen Telegram chat (item 6). For a number with no binding «код у Telegram» opens the bot by a link. A person without an account has no account-less path at sign-in.
  4. **D32-K3. The attempts** of the code of the door: today 5 per 10 minutes (`PhoneVerificationCode.MaxAttempts`) and a per-IP limit; there is no lock of the account. The number is a parameter of the purpose of sign-in (#7496); the screen does not show it before an error.
  5. **D32-A4, A6. A person who signed in by another way** is asked for the phone when it is needed for a booking (D28); several ways are one account, added in «Профіль → Безпека». A new number after the code: **only the name** (the surname optional), the phone «підтверджено ✓»; consent **by the act** («Продовжуючи, ви погоджуєтесь…», as D28-B3); the versions of the documents are recorded through `ConsentRecord` with the channel `sign-in` (#7494). The e-mail is not asked for.
  6. **D32-A7, A8.** The Telegram wait (`/account/telegram-signin/waiting`) and the doors of e-mail and Facebook (`/forgot-password`, `/reset-password`, `/verify-email`, `/complete-facebook-signup-form`) ask only what is missing, one action per screen. `/complete-phone-signup-form` is W17-03.
  7. **D32-A9 + D32-K-X1. Sign-out has no page of its own:** it goes straight to the welcome screen with the plate «Ви вийшли». Today `/account/sign-out` is a confirmation page whose «Скасувати» leads to `/admin/schedule` — a defect for a student, fixed independently.
- Refines: DEC-122 items 1–2 (**Superseded in part**); DEC-121 (**Supplemented:** the door is one for sign-in and sign-up); DEC-282 (**Supplemented:** the attempts are a parameter of the purpose of sign-in).
- Impacted Docs: `docs/ui/pages/account/sign-in`, `register`, `sign-out`, `telegram-signin-waiting`; `docs/ui/redesign/briefs/D-18-auth-door.md`; `docs/ui/page-canon.md` §5.
- Next Action: Tasks «Web + Platform: the sheet «Інші способи», the SMS primary and the Telegram reserve» (P2), «Web: sign-out without a confirmation» (P3), «Web: remove `mode=register` and the POST door» (P3); extend #7494 (channel `sign-in`), #7496.

## DEC-291
- Title: The invitation screen — a teacher's or a space's, and the four reasons it does not work (D32 I1–I5, K-I1)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D32-doors-errors.md` D32-I1…I5 and §6a (K-I1).
- Owner: Danylo
- Related: #7286, #7518, #7523, #7437, DEC-032, DEC-153, DEC-276, DEC-277
- Decision:
  1. **D32-I1. `/invite/{token}` gets a screen** instead of a redirect to the sign-in with no explanation (`InvitationEndpoints` is a `MapGet`). On top: who invites (the avatar, the name, what they lead).
  2. **D32-I2. The title «Марія запрошує вас у свої учні»** and three facts: the classes in the calendar; you can write to each other; **the phone is closed until you open it** (DEC-153). The term is visible.
  3. **D32-I3.** The action: «Прийняти · увійти телефоном» (not signed in) / «Прийняти» (signed in); «Не зараз» has no consequence.
  4. **D32-I4 + D32-K-I1.** An invitation of a **space** (`ClientInvitation`) is the same screen with the space on top and only for a `Client` of the space; the facts are what the space sees (the name and the phone, D27). An invitation of a **teacher** is `TeacherStudentInvitation`.
  5. **D32-I5. «Запрошення вже не діє»** has a separate line for each reason — **«минув строк» · «відкликано» · «вже прийнято» · «невідоме»** (the code already tells them: `relationships.invitation_expired`, `_revoked`, `_already_accepted`, `invite_unknown`) — and three ways: ask for a new one; book a class (the link appears after a booking); already accepted — sign in. The action is «Сторінка Марії» (`/p`).
  6. **What exists.** Both invitations live **14 days** and are single-use; today the reasons arrive as `error=` on the sign-in screen.
- Impacted Docs: a new spec `docs/ui/pages/account/invite/spec.md` (no spec exists); `docs/ui/pages/account/sign-in/spec.md`.
- Next Action: Task «Web: the `/invite/{token}` screen for both invitations and the four reasons» (P2).

## DEC-292
- Title: Errors and service pages — what happened, what with your data, one action; the shared «Посилання застаріло»; maintenance at the edge (D32 E1–E6, K-E3, K-E4, K-E5, K9)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D32-doors-errors.md` D32-E1…E6 and §6a (K-E3, K-E4, K-E5, K9).
- Supplemented: **Supplemented by DEC-296 (D33-T1, T2):** the owner's and the administrators' view of a suspended space — the display reason, the facts, viewing without writes; booked classes are never cancelled by the platform.
- Refined: **Refined by DEC-294 (D33-E1):** the reason is named only when it is known exactly — for the invitations «минув строк / відкликано / вже прийнято»; for the Identity links (reset, e-mail confirmation) «строк або вже використано» until an own token exists (#7531).
- Owner: Danylo
- Related: #7286, #7518, #7523, #6971, DEC-290, DEC-291
- Decision:
  1. **The rule for every page:** what happened → what with your data → one action; no «Ой», no technical words; the logo and the language on top.
  2. **D32-E1. 404** «Такої сторінки немає»: three address hints (`/s/назва`, `/p/імʼя`, «Актуальне»), the action «Знайти заняття». **D32-E2. 403** «Немає доступу»: for whom the page is, **who you are signed in as** (the name, the last digits of the phone), who gives access (Налаштування → Ведучі); «До «Актуальне»», «Увійти іншим обліковим записом».
  3. **D32-E4 + K-E4. 500** «Щось пішло не так»: the error is on our side, the data are in place; **a code** (`TraceId`) with «Скопіювати»; «Спробувати ще раз», «Написати в підтримку» (the code goes into `/feedback`). The code travels through `StatusCodePages` (a cookie or `TempData`) or `/error/500?ref=`; a test proves it discloses no detail. Today `/error/500` is static.
  4. **D32-E3 + K-E3. A suspended space.** The student's view is **on `/s/{Slug}` and in the booking** (the error `tenant.suspended`), **not** on `/account/tenant-unavailable`: only a signed-in person with a tenant in the token reaches that page — the owner or an administrator (the screen W18-07). A **public status by slug** is a separate Task. The reason is not known at the moment of the display; the owner sees the state, the reason comes from Billing when it exists.
  5. **D32-E5 + K-E5. Maintenance is a static Cloudflare page** (#6971) whose end time comes from configuration; it refreshes itself by its own script. **The announcement in «Що нового» a day before is a separate decision later** (a source of the schedule is needed); the line is removed from W17-10.
  6. **D32-E6 + K9. «Посилання застаріло»** is one screen for any expired link: what the link is → why it does not work → one action («Надіслати нову» or «Увійти»). The reason is named **only when known exactly**: the invitations and the codes of the phone differ «expired» from «used»; the tokens of Identity (a password reset, an e-mail confirmation) **cannot be told apart** today, so the screen says «посилання не діє» until an own token or a wrapper exists (a separate P2 Task).
- Impacted Docs: `docs/ui/pages/error/403`, `404`, `500`; `docs/ui/pages/account/tenant-unavailable`; a new spec for «Посилання застаріло».
- Next Action: Tasks «Web: 404, 403, 500 by the rule, the code on 500» (P2), «Web: «Посилання застаріло» shared screen» (P2), «Platform: an own token or a wrapper over Identity tokens — expired vs used» (P2), «Public: the status of a suspended space by slug» (P3); extend #6971.

## DEC-293
- Title: The cookie banner with two equal keys and the legal document page with a version, a date and «Що змінилося» (D32 L1–L2, K-L1, K-L2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D32-doors-errors.md` D32-L1, L2 and §6a (K-L1, K-L2).
- Owner: Danylo
- Related: #7286, #7518, #7523, #1411, DEC-281, DEC-290
- Decision:
  1. **D32-L1 + K-L1. The cookie banner** («Потрібні — для входу й запису. Аналітика — лише з вашої згоди») has **two equal keys «Лише потрібні» / «Дозволити все»**, a link **«Налаштувати»** (the categories analytics and marketing) and a link «Політика приватності». It is shown **when the GTM container is configured** (`Analytics:Gtm:ContainerId`). Today the keys are unequal («Дозволити все» is the primary) and there is a third key «Керувати».
  2. **D32-L2 + K-L2. The document page** (`LegalDocumentPage`) shows the title, **the version and the date of effect**, **«Попередні»** (a public list of versions), the plate **«Що змінилося»**, the content by sections and the other documents (Приватність · Оферта · Повернення · Видалення даних · Контакти). **«Що змінилося» is a field of the document's translation (`ChangeSummary`)**; today `LegalDocument` has the version, the status, `EffectiveFrom`, `PublishedAt` and the translations (the title, the body) and no such field; the previous versions are kept and not published.
  3. **The text of a document is the owner's and #1411's;** the consent by the act (DEC-281) stays accepted until #1411 decides.
- Impacted Docs: `docs/ui/pages/privacy/spec.md`; the spec of `CookieConsent`.
- Next Action: Task «Web: the cookie banner — equal keys, «Налаштувати», shown by the GTM container» (P3); Task «Legal: `ChangeSummary` and the public list of previous versions» (P3).

## DEC-294
- Title: The e-mail and Telegram doors — one request each, one check-your-mail screen, a new password with visible rules (D33 D1–D4, K-D2, K3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — `decisions-D33-links-pwa-icons.md` D33-D1…D4 and §11a (K-D2, K3).
- Owner: Danylo
- Related: #7286, #7518, #7535, #7525, #7526, #7531, DEC-116, DEC-117, DEC-121, DEC-290, DEC-292
- Decision:
  1. **D33-D1. The Telegram wait** (`/account/telegram-signin/waiting`): «Підтвердіть у Telegram», the status «Чекаємо підтвердження» with a timer, «Відкрити Telegram», «Інший спосіб». The page continues by itself once the bot confirms (it polls `/account/telegram-signin/status`; the code lives `TelegramLinkCode.Lifetime` = 15 minutes). If Telegram does not open on this device, the screen says to confirm on the phone. Today the screen has no timer.
  2. **D33-D2 + K-D2. E-mail sign-in and e-mail sign-up are two different requests in one door.** Sign-in by an unknown e-mail keeps the answer `invalid` and **does not tell «no such e-mail» from «wrong password»** (anti-enumeration). An account is created **only in `mode=register`**, with the confirmation letter; a typo can never create somebody else's account. The label on the e-mail screen is «Вхід або реєстрація», with the link «Зареєструватися поштою». Item 1 of DEC-290 (the `mode=register` mode and the POST door go together) is **not** changed: this DEC only fixes what the e-mail screen does until that Task lands.
  3. **D33-D3. «Перевірте пошту»** is one screen for password reset and e-mail confirmation: where it was sent, the term, three hints (check the spam folder; not that mail — change it; you can sign in by phone), «Надіслати ще раз» after 60 s.
  4. **D33-D4 + K3. The new password.** The rules are shown before an error and tick as the person types, **by the actual Identity policy**: at least 10 characters, a digit, an upper-case and a lower-case letter, a symbol. After the change the other devices are signed out (`UpdateSecurityStampAsync`) and **this one stays** (`RefreshSignInAsync`), signed in at once.
- Refines: DEC-290 item 6 (the doors of e-mail and Facebook ask only what is missing) — **Supplemented** with the concrete screens.
- Impacted Docs: specs `account/telegram-signin-waiting`, `account/forgot-password`, `account/reset-password`, `account/verify-email`, `account/sign-in`; brief D-18.
- Next Action: Task «Web + Platform: «Перевірте пошту» and the visible password rules» (P2); the Telegram wait with the timer joins Task #7525.

## DEC-295
- Title: The ways to sign in — add and remove, never the last one; sign out of the other devices; the list of devices deferred (D33 S1–S2, K5)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — D33-S1, D33-S2 and §11a (K5).
- Owner: Danylo
- Related: #7286, #7518, #7535, #7242, DEC-290, DEC-122
- Decision:
  1. **D33-S1. «Способи входу»** in `/account/settings/security` is a list: Телефон (the main one), Ключ доступу (device, date), Telegram, Google, Facebook, E-mail і пароль — each with «Додати» / «Прибрати». **Any one can be removed except the last.** The phone is changed by a code to the new number. Today the guard (`last_credential`) exists for the phone, e-mail, passkeys and the external logins; **the Telegram binding has no such guarantee** and gets it in the Task.
  2. **D33-S2 + K5. «Вийти на всіх інших пристроях»** is `UpdateSecurityStampAsync` followed by `RefreshSignInAsync` — P2. **The list «Де ви ввійшли» (device, browser, city, when; «Вийти» in each row) is deferred**: it needs a store of sessions and a geolocation by IP, that is new personal data, and is a separate decision (P3). W18-06 is drawn without the list.
- Impacted Docs: spec `account/settings` (security).
- Next Action: Task «Platform + Web: the list of ways to sign in with the «not the last» guard for Telegram» (P2); Task «Platform: sign out of the other devices» (P2); the list of devices is **not** filed.

## DEC-296
- Title: A suspended space — the owner sees why and can look, nothing booked is cancelled by the platform (D33 T1–T2, K-T2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — D33-T1, D33-T2 and §11a (K-T2).
- Owner: Danylo
- Related: #7286, #7518, #7535, #7532, DEC-292, DEC-276
- Decision:
  1. **D33-T1. `/account/tenant-unavailable` for the owner and the administrators:** «Простір призупинено», the reason **when it is known from Billing**, three facts — what the students see («зараз не приймає записи» and the contacts), what is open for viewing (the schedule, the students, the payments, the history), what is unavailable (new bookings, payments, mailings) — and the actions «Оплатити тариф», «Змінити тариф».
  2. **K-T2. The reason is a separate field for display** — it is **not** the free text the operator wrote to `Tenant.Suspend(actor, reason ≥ 10 characters)` (that text is for the operator and the audit and goes to the owner only through a separate, reviewed field).
  3. **D33-T2. A booked class is never cancelled by the platform.** To hold or to cancel is the owner's decision; on a cancellation the students are written to on the owner's behalf. I found no consumer that cancels classes on suspension — the behaviour stays.
  4. **Viewing in a suspended space** is an **exception in `TenantSuspensionMiddleware` for `GET` of a fixed set** (the schedule, the students, the payments, the history) **plus a ban on writes**; P2 with tests. Today the middleware cuts everything (HTML → redirect, API → 403, except sign-out and the page itself).
- Refines: DEC-292 item 4 (the student's view of a suspended space on `/s`) — **Supplemented** with the owner's view.
- Impacted Docs: spec `account/tenant-unavailable`; `TenantSuspensionMiddleware` documentation.
- Next Action: Task «Platform + Web: read-only access in a suspended tenant and the display reason for the owner» (P2).

## DEC-297
- Title: A personal link to a booking made without an account — no SMS of its own, one-time cancellation, minimum data (D33 B1–B3, K-B1, K-B3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — D33-B1…B3 and §11a (K-B1, K-B3).
- Owner: Danylo
- Related: #7286, #7518, #7535, #7242, DEC-153, DEC-274, DEC-281, DEC-282, DEC-122
- Decision:
  1. **D33-B1 + K-B1. A booking made without an account (D28-B1 off) gets a personal link** to the booking: the class, when, where + «Маршрут», who leads, the payment + «Квитанція», «Додати в календар», «Скасувати запис · безкоштовно до …» by the cancellation rule of the class (DEC-274). The screen warns that the link is personal. **There is no SMS of its own with the link** (an SMS costs money, DEC-122 item 5). The link is on the «Записано» screen, in the calendar event and in Telegram when it is bound. **An SMS with the link is sent only for a paid booking** (there is a receipt and a refund).
  2. **The link is private data:** `noindex`, revocable, **cancellation through it is single-use**, it shows the minimum (the name, no phone).
  3. **D33-B2. After a cancellation:** the refund (the amount, the card, the bank's term), the place offered to the first in the queue (D14), the instructor and the space see the cancellation; an offer to create an account is a secondary link.
  4. **D33-B3 + K-B3. The link lives until the end of the class + 30 days**; after that — «Посилання застаріло» (DEC-292). A cancellation after the free window follows the rule of the class and shows the amount withheld before the confirmation. **The term of the link does not change the retention of the booking and of the receipt** (`data-retention.md`).
- Impacted Docs: a new public spec of the booking link (to be written with the Task); `data-retention.md` unchanged.
- Next Action: Task «Booking + Payments + Notifications + Web: the personal link — token, receipt, one-time cancellation» (P2; large, split in the Task).

## DEC-298
- Title: The guest forms of an instructor event and of a membership purchase (D33 P1–P2, K-P1, K-P2)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — D33-P1, D33-P2 and §11a (K-P1, K-P2).
- Owner: Danylo
- Related: #7286, #7518, #7535, DEC-119, DEC-276, DEC-281, D23-K7
- Decision:
  1. **D33-P1 + K-P1. `/events/{SlotId}/book`** (an instructor's event without a space): the header with the instructor, the title, when, where + «Маршрут», and the D28 form — the name, the phone, the code, **«Новини <імʼя викладача>»** (off) instead of «Новини простору», the line of consent. **There is no «Обліковий запис FlowOS» switch** — the account is required on an instructor's slot (DEC-281, DEC-276) — **and no price** while the event has no payment in the domain (DEC-119). Today the page is `[AllowAnonymous]` but offers only sign-in.
  2. **D33-P2 + K-P2. The purchase of a membership** (`/s/{Slug}/buy/{PlanId}`): the name, the price, the price per class, the term («30 днів від першого заняття»), what it applies to (directions as chips) and what it does not, «Для кого» (a signed-in person or a code by phone), «Як оплатити»: «Карткою зараз», **«На місці» only when the space accepts it (D23-K7) and the payment is recorded by the host**, otherwise one button; the consent to the terms and the **refund rules of the space**; «Оплатити N ₴». Today the page redirects to sign-in and pays online only.
- Impacted Docs: specs of the booking widget and `s/{Slug}/buy`; the guest form of D28.
- Next Action: Task «Web: the guest form on `/events/{SlotId}/book` and on the membership purchase» (P2).

## DEC-299
- Title: PWA — the offline page, the install prompt after the first booking, and the app icon, link cards and wordmark (D33 W1–W2, A1–A3, K-W1, K-W2, K-A1…K-A3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — D33-W1, W2, A1…A3 and §11a (K-W1, K-W2, K-A1, K-A2, K-A3).
- Owner: Danylo
- Related: #7286, #7518, #7535, #7232, #3839, DEC-289
- Decision:
  1. **D33-W1 + K-W1. `offline.html`:** «Немає інтернету», the page opens by itself when the connection returns, bookings and payments are not lost. **No promise of an offline cache** (D29) and **nothing about Wallet** until Wallet (#7232) is built.
  2. **D33-W2 + K-W2. «FlowOS на головному екрані»** (Android/Chrome, `beforeinstallprompt`) — a sheet **after the first booking** (an event from Booking), never at the first sign-in: the icon, two facts, «Встановити» / «Не зараз». «Не зараз» is kept in `localStorage` for **30 days** (not account data). The iPhone prompt is W10b-07.
  3. **D33-A1 + K-A1. The app icon is not replaced — the trisceleon stays.** Only what failed the five checks is fixed: **the colour of the mark `#4f6a33`** (4.53 against `#e8ddc8`, instead of 3.59), **a monochrome icon in the manifest**, **a 16 px favicon** without the outer ring (the holes merge at 16 px); **`manifest.id`** is added. The variant «f» is dropped. D33-A2 lists the set: `icon-192/512` (any), `icon-maskable-192/512`, `apple-touch-icon` 180 (opaque), the monochrome one, `favicon` 16/32 and SVG, `manifest.id`; `<link rel="icon">`, `apple-touch-icon` and `manifest` are already in `App.razor`.
  4. **K-A2. The wordmark of the interface is the wordmark of `og-default`** (the handwritten line «flow» with the wave and «OS»). It is already the canonical `docs/ui/components/FlowWordmark/brand/wordmark-mono.svg` (5 paths, `currentColor`) that the `FlowWordmark` component inlines; no new asset is drawn and the traced file is not committed as a brand asset. The italic text «flow» on the canvas is replaced everywhere.
  5. **D33-A3 + K-A3. Link cards (OG) 1200×630 by the type of page** (a space, an instructor, an event) are **rendered when the page changes and stored as a file**; the style is `og-default` (beige `#e8ddc8`, the wordmark, the address); the text is at least 40 px at 1200 (the address on `og-default` is raised to 40 px); **no personal data of students**. Today only `BookingPage` and `PublicContentPage` give a per-page OG and there is no renderer.
- Impacted Docs: `docs/ui/blueprints/mobile-pwa-experience.md`; `docs/ui/brand-mark-wordmark-and-spinner.md` (unchanged: the wordmark was already settled).
- Next Action: Task «Web: `offline.html`, the install sheet, `manifest.id`, the monochrome icon and the 16 px favicon» (P3); Task «Web: link cards rendered by the type of page» (P3).

## DEC-300
- Title: One icon set — the line 1.1 px on screen, a State modifier, the menu on FlowIcon, accessible names (D33 I1–I5, K-I1…K-I3)
- Status: **RATIFIED BY THE OWNER 2026-10-13** — D33-I1…I5 and §11a (K-I1, K-I2, K-I3).
- Owner: Danylo
- Related: #7286, #7518, #7535, DEC-289
- Decision:
  1. **D33-I1 + K-I1. The line is 1.1 px on screen at every size — a deliberate lightening**, not an alignment: today `_sw` already compensates the size (`sm 1.3 / md 1.5 / lg 1.75` × 24 / Size). The premise of «≈0.9 px at 16» was wrong and is corrected. In the 24 grid `stroke = 1.1 × 24 / Size`; the ends and the joins are round, no fill.
  2. **D33-I2 + K-I2. The state is a modifier in the top-right corner, one per icon**: a mark of ⌀ 6.6 centred at (18.5; 5.5) with a cut-out of ⌀ 11.2 in the base. The marks: plus, check, clock, cross, a **take** dot (new), a **fire** dot (needs action); the mark has the line and the colour of the base, only the dots are coloured. `State` is an **optional parameter** (the default is as now), the mask id is unique per instance.
  3. **D33-I3. The 14 pairs base + state** — `calendar+plus/check/clock/x`, `person+plus/check/clock`, `mail+dot`, `studio+plus/alert`, `ticket+check/clock`, `bell+dot/alert` — are drawn as **a separate package**; the remaining ~118 names are not touched except for the line. In code: `<FlowIcon Name="calendar" State="check" />`. The only new base is `learning` (a book).
  4. **D33-I4 + K-I3. One set — FlowIcon.** The «Меню» tiles (`WorkspaceTileIcons`) move to FlowIcon with the **same 12 meaning keys**; Lucide and the empty Solar adapter are removed. Duplicates: `email` → `mail`, `teacher-profile` → `profile`; «Студії» — `studio`.
  5. **D33-I5. Accessibility.** An icon beside text is `aria-hidden`; the state is repeated in a word («3 нових», «прийшов»); a button with only an icon has its Ukrainian `aria-label` **on the button**, not the technical key on the icon (today `aria-label` is the key, e.g. «check»).
- Refines: DEC-289 (the icon contrast) — **Supplemented** with the line weight.
- Impacted Docs: `docs/ui/components/FlowIcon/spec.md`; `docs/ui/design-tokens.md` is **not** changed here (no token value moves).
- Next Action: Task «Web: FlowIcon line 1.1 px and the optional `State`» (P2); Task «Web: the menu tiles on FlowIcon, remove Lucide and Solar, merge duplicates, the aria rule» (P3); the 14 pairs as a separate package.
