# Practitioner Infrastructure Spec

Trace ID: TRC-PRACTITIONER-INFRA-001
Parent epic: #452
Related: TRC-PRACTITIONER-FIRST-001, TRC-TRUST-ECONOMY-001, TRC-CD-001
Depends on: practitioner-first-blueprint.md
Issue: #562

---

## Purpose

Define the **persistence and infrastructure contract** for the Practitioner
platform context: the two-`DbContext` model, what each context owns, how the two
are kept separate, how the append-only TrustLedger is enforced at the database
level, and the migration scope that the CD pipeline (`cd-spec.md`) provisions.

This is the infrastructure layer for the domain defined in
`practitioner-first-blueprint.md`. It does **not** restate aggregates, state
machines, commands, or events — those are canonical there. This spec covers only
**how that domain is persisted and migrated**, and the rules infrastructure must
honour so the domain invariants survive into the database.

Layering reminder (`AGENTS.md` → Architecture Rules): the domain decides; this
infrastructure layer must not add business logic. Everything below is mapping,
configuration, and migration scope.

---

## 1. Two-DbContext model

The platform runs **two** EF Core contexts with **independent migration
histories**. They must never be joined at the database level
(`practitioner-first-blueprint.md` §1).

```
PlatformDbContext (no TenantId)         TenantDbContext (shared DB + TenantId filter)
───────────────────────────────         ─────────────────────────────────────────────
PractitionerProfiles                     StudioCollaborations   (TenantId + PlatformActorId)
TrustLedgerEntries (append-only)         InstructorAssignments  (TenantId + PlatformActorId)
TrustMilestones                          Bookings, Sessions, Attendance, Memberships, ...
PractitionerPublicPage (read model)
```

| Context | Scope | Ownership marker | Tenant filter |
|---------|-------|------------------|---------------|
| `PlatformDbContext` | Platform-wide, no tenant | `IPlatformOwned` (no `TenantId`) | **None** — never filtered by tenant |
| `TenantDbContext` | Per-tenant (shared DB) | `ITenantOwned` (`TenantId`) | Global query filter on `TenantId` |

Rationale: a practitioner's identity, trust ledger, and milestones are portable
and outlive any single studio relationship — they cannot carry a `TenantId`. A
collaboration, in contrast, only exists inside a studio's tenant.

### Enforcement

- `IPlatformOwned` entities are verified to carry **no** `TenantId` by
  `PlatformScopeInvariantTests` (architecture tests, `tests/Architecture/`).
- The architecture-test suite already enforces "no cross-context EF navigation"
  (`cd-spec.md` §2) — adding a navigation property from a `TenantDbContext` entity
  to a `PlatformDbContext` entity (or vice versa) must fail the boundary tests.

---

## 2. Cross-context join key — `PlatformActorId`, never a FK

Cross-context references use `PlatformActorId` as a **plain value column**, not a
foreign key, and not an ORM navigation:

- `StudioCollaboration` and `InstructorAssignment` (in `TenantDbContext`) store
  `PlatformActorId` as a `Guid` value. No FK constraint to `PractitionerProfiles`
  exists — the two contexts may live in separate schemas (and, later, separate
  databases) and an FK would couple them.
- Reads that need data from the other context go through **published read models
  / query contracts**, never `Include`/navigation across the boundary
  (`practitioner-first-blueprint.md` §7, §11).

This keeps the two contexts independently migratable and deployable, and preserves
the rule that no context reads another's internal aggregates directly.

---

## 3. Append-only TrustLedger persistence

`TrustLedger.Balance` is **derived** (`practitioner-first-blueprint.md` §3) and
must never be persisted as a mutable column. The append-only guarantee is enforced
at three layers:

1. **Domain** — `TrustLedgerEntry` is an immutable record with no update/delete
   methods.
2. **Application** — the repository exposes append + read only; no update path.
3. **Database** — no `UPDATE`/`DELETE` migrations are ever generated against
   `TrustLedgerEntries`. The only sanctioned mutation is the erasure anonymisation
   in §4. A constraint/trigger preventing PK-row updates backs this
   (`practitioner-first-blueprint.md` §12).

There is **no** `Balance` column anywhere. Any migration that adds one is a defect.

---

## 4. GDPR erasure / anonymisation

`RequestErasure` (`practitioner-first-blueprint.md` §8) must satisfy GDPR Art.17
without breaking the append-only ledger:

- The profile row is deleted; the **ledger is anonymised, not deleted** — an
  `UPDATE` replaces `ActorId` with a sentinel UUID, preserving the immutable
  entries (and the counterpart actors' shared-act integrity) while severing
  identity.
- This `ActorId`-only `UPDATE` is the single exception to the no-mutation rule in
  §3. It must be a dedicated, named migration/operation — never a general update
  path on the entry.
- `PractitionerPublicPage` projection rows for the actor are removed; active
  `StudioCollaboration`s end via the `PractitionerProfileDeleted` reaction (in the
  tenant context).

---

## 5. Read-model / projection persistence

`PractitionerPublicPage` (backing `/p/{slug}`, see
`practitioner-public-page-spec.md`) is a **read model** projected from
`PractitionerProfile` + the Scheduling read model:

- Persisted in `PlatformDbContext` (keyed by `ActorId`), updated by handlers on
  `NamirDeclared`, `DisciplineAdded`, `AvailabilityWindowSet`, and profile
  lifecycle events (`practitioner-first-blueprint.md` §2).
- Session/availability data shown on the public page is read from the Scheduling
  read model **through the projection contract** — the projection composes the two
  sources at write time; the page query never joins contexts at read time.
- The projection is rebuildable from the source aggregates (it holds no
  authoritative state).

---

## 6. Migration scope (for CD)

`cd-spec.md` §3.2 runs migrations as an explicit, backup-gated step. With two
contexts there are **two migration histories**, applied in a defined order:

| Order | Context | Notes |
|-------|---------|-------|
| 1 | `PlatformDbContext` | Profiles, ledger, milestones, public-page read model. Append-only constraint on `TrustLedgerEntries`. |
| 2 | `ContentHubPlatformDbContext` | Platform-scoped `PlatformContentPage` (ContentHub v2 — ADR-0013, DEC-047). No `TenantId`. Added after `PlatformDbContext`, before `TenantDbContext`. |
| 3 | `TenantDbContext` | Collaborations, assignments, and all tenant modules; `PlatformActorId` value columns (no FK to platform). |

- Each context has its own EF migrations assembly/history table; a migration in
  one never references tables in the other.
- The DB backup in `cd-spec.md` §3.2 step 4 covers **both** contexts' schemas
  before either runs.
- `TrustLedgerEntries` migrations are append-only: schema-additive changes only,
  no destructive column operations on existing entries (the anonymisation in §4 is
  a runtime operation, not a schema migration).

---

## 7. Tenant rules (persistence view)

Restating only the persistence-relevant rules from
`practitioner-first-blueprint.md` §11 for infrastructure implementers:

| Rule | Enforced by |
|------|-------------|
| `PractitionerProfile` / `TrustLedger` / `TrustMilestone` have no `TenantId` | `IPlatformOwned`, `PlatformScopeInvariantTests` |
| `PlatformDbContext` data is never filtered by `TenantId` | No global tenant query filter on that context |
| `StudioCollaboration` / `InstructorAssignment` always carry `TenantId` | `ITenantOwned`, tenant global query filter |
| Cross-context joins use `PlatformActorId` value, never FK navigation | Architecture boundary tests |
| Tenant admins cannot read a practitioner's `TrustLedger` | Ledger lives in `PlatformDbContext`, no tenant-scoped query path |

---

## 8. Open questions

| Question | When to resolve |
|----------|-----------------|
| **Discipline tag on `TrustLedgerEntry`** — practice qualities are per-discipline (`discipline-taxonomy.md` OPEN #3); `TrustLedgerEntry` likely gains a `PractitionerDiscipline` reference. Confirm before the ledger schema is frozen — a later add is an additive migration, but per-discipline `Balance` derivation changes the read model. | Before TrustLedger implementation |
| Multi-discipline practitioner — one `TrustLedger` with discipline-tagged entries, or one ledger per discipline? (`practitioner-first-blueprint.md` §13) | Before Practitioner context final review |
| Schema strategy for `TenantDbContext` — shared schema + `TenantId` (current default) vs per-tenant schema; affects collaboration/assignment migrations | Before SaaS multi-tenant hardening (M4) |
| Append-only enforcement mechanism — DB trigger vs revoked `UPDATE`/`DELETE` grants on `TrustLedgerEntries` | Before TrustLedger implementation |
| `PractitionerPublicPage` read model — same `PlatformDbContext` vs a dedicated read replica (`practitioner-first-blueprint.md` §12 names a replica) | Before public discovery implementation |

---

## References

- `docs/architecture/domain/practitioner-first-blueprint.md` — Practitioner domain (aggregates, events, §11 tenant rules, §12 persistence impact)
- `docs/product/trust-economy.md` — Довіра invariants (immutable ledger, derived balance, privacy)
- `docs/architecture/cd-spec.md` — migration step, backup gating, two-DbContext migration scope
- `docs/product/discipline-taxonomy.md` (TRC-MASTERY-MAP-001) — discipline/element taxonomy; `TrustLedgerEntry` discipline-tag OPEN note (renamed from mastery-map.md, T6-2)
- `docs/ui/practitioner-public-page-spec.md` — `/p/{slug}` consumer of the `PractitionerPublicPage` projection
- `docs/ui/blueprints/calendar-hoteling-spec.md` — `StudioCollaboration` as basis for hoteling tiles
