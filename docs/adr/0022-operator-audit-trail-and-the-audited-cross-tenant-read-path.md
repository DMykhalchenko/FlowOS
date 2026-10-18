# ADR-0022: Operator Audit Trail and the Audited Cross-Tenant Read Path

Trace ID: N/A
Status: Accepted
Related: #5963 (this decision), #5961 (platform backoffice foundation), #5971 (implements the trail),
#5978 (studio directory, first consumer), #5879 (users page, first personal-data reader), DEC-134
(operator role model), DEC-135 (this decision's DEC entry), DEC-011 (only its InstructorAssignment part is DEC-031's) (a platform actor has no tenant),
`docs/architecture/tenant-context.md`, `docs/architecture/tenant-strategy.md`,
`docs/architecture/saas-readiness.md`, `docs/architecture/data-retention.md`,
`docs/architecture/authorization-model.md` → *Audit for Privileged Actions*

Owner ruling, 2026-09-21, recorded on #5963: this ADR writes the ruling as decided; it does not reopen it.

## Context

The platform backoffice (`/platform`) reads across tenants — users, studios, notifications, integrations —
and mutates platform state. `tenant-context.md`, `tenant-strategy.md` and `saas-readiness.md` each require
an explicit, audited cross-tenant path. None exists:

- The only audit table, `platform.admin_audit_logs` (`AdminAuditLog`), is keyed by `TenantId`, is fed only
  by four `Tenant` events (`Suspended`, `Activated`, `Deactivated`, `StudioSettingsUpdated`) and is never
  read. A platform-scoped action has no honest tenant to write there (`data-retention.md` already says so
  for `PrivacyRequest`).
- Per-aggregate audit fields exist where a workflow needed one (`ResolvedBy`, `ResolvedAtUtc`,
  `ResolutionNote` on `PrivacyRequest`; `data-retention.md`) — they record *who discharged a duty*, not
  *who looked at whom*.
- **No read is audited at all.** A platform operator can open a person's record and leave no trace.

A second fact shapes the read-path decision and is easy to assume away: **FlowOS has no EF global tenant
query filters.** Measured 2026-09-21: `HasQueryFilter` and `IgnoreQueryFilters` each appear in 0 files
under `src/` and `tests/` (control: `ITenantOwned` appears in 68 files under `src/`, so the search
could have found something). `tenant-context.md` ("No EF Core global query filters … in this task") and five `src/` comments agree;
`data-access.md` ("Tenant-aware query filtering by default"), `practitioner-infrastructure-spec.md` and
`content-hub-blueprint.md` describe an intended filter that was never built — they are aspiration, not
behaviour, and `data-access.md` is annotated in the same change.
Tenant isolation is done by an explicit `TenantId` predicate in each repository query. So "bypassing the
tenant filter" is, today, **writing a query that spans tenants** — omitting or widening that predicate —
not calling a framework escape hatch. The read-path rule below has to constrain that, and must also hold
if filters are introduced later.

## Decision

### 1. The operator audit entry

A single central, **append-only** operator audit trail, in the Platform module, platform-scoped.

| Field | Meaning |
|---|---|
| `Id` | entry identity |
| `Actor` | `PlatformActorId` of the operator (never a `TenantId`; DEC-011); null only on a migrated legacy row |
| `LegacyActor` | the original actor string of a migrated `AdminAuditLog` row that cannot be resolved to an operator; null on every new entry |
| `Action` | dot-namespaced key, e.g. `platform.users.lookup`, `platform.users.open`, `platform.tenants.suspend`, `platform.roles.grant` |
| `SubjectKind` + `SubjectId` | what was acted on or read (`User`, `Studio`, `PrivacyRequest`, …); null for a search that resolved to no subject |
| `SubjectStudioId` | nullable `Guid` — the studio the subject belongs to, when it belongs to one. A **reference, not a scope**: deliberately not typed `TenantId`, because `PlatformScopeInvariantTests` matches `TenantId`/`TenantId?` under any property name and its exception list is empty |
| `Reason` | required for a change; optional for a read |
| `SearchTerm` | present only for a search, **stored masked** (`+38067***12`); the unmasked term is never persisted |
| `CorrelationId` | the request's correlation id, so an entry joins to the structured log |
| `OccurredAt` | UTC |

- **Scope marker:** `IPlatformOwned` (carries a `PlatformActorId`, never a `TenantId` as owner) under
  `PlatformScopeInvariantTests`. `SubjectStudioId` is a plain `Guid` for the reason in the table; the entry
  declares no `ITenantOwned` / `INullableTenantOwned`. `PlatformScopeInvariantTests` is the arbiter of this
  choice — if it turns red, the shape is wrong, not the test. The entry is a Domain type in the Platform
  module (the current `AdminAuditLog` sits in Infrastructure and is not the model).
- **Append-only:** the type exposes no mutator; the store grants no update or delete path in application
  code; rows leave only through the retention sweep (§4), which is the sole delete path and is itself recorded in the trail. An entry is written in the **same transaction** as the
  change it records, and a read entry is written by the read that it describes (§3), from its own scope resolved through
  `IServiceScopeFactory` (the circuit's `DbContext` is shared — `AGENTS.md` → *Architecture Rules*). **If the
  audit insert fails, the read fails closed and returns no data**; it never returns data unaudited.
- **Central, not instead of the aggregate fields.** `ResolvedBy` and friends stay where `data-retention.md`
  puts them. The central trail is added *in addition*.

### 2. Which reads are audited

- **Every search for a person or a studio** — with the search term stored masked.
- **Every opening of a detail view that shows personal data** — with the subject's id.
- **Not audited:** queue lists that carry no personal data.
- Granularity is **one entry per search and one per detail opening**, not one per row returned: a search
  result list that shows only masked or non-personal fields is covered by the search entry; the moment a
  row is opened, that is its own entry.
- Every operator **change** is audited regardless of area (`authorization-model.md` → *Audit for
  Privileged Actions*: cross-tenant access, role changes, payment/refund, integration/security config).

### 3. The read path

- Each module that holds data the backoffice must read exposes an **`Application/PlatformAdmin/`** folder
  of platform-admin queries. **These are the only code allowed to span tenants** (bypass the tenant
  predicate or, if introduced, the query filter).
- Every such query **requires an operator context** — who is reading — as a mandatory parameter, and
  **writes its own read-audit entry** before returning. A query with no operator context does not compile.
- `Web` composes a detail view out of several modules' platform-admin queries. **No Backoffice module reads
  other modules' schemas, and no event-sourced read model is built** for this.
- **Architecture test** (`tests/Architecture/`): the tenant-filter bypass exists only under
  `Application/PlatformAdmin/`. The codebase has no filters yet (see Context), so isolation by predicate needs
  a mechanism the test can see:
  - A repository method that spans tenants lives on a dedicated `IPlatformAdmin*Repository` interface (or
    carries a `[CrossTenantRead]` marker). **Only types in an `Application/PlatformAdmin/` namespace may
    reference those interfaces or the operator-audit writer contract.** This is reflection-testable; it
    scans the `Application` assemblies loaded from disk as `ScopeMemberScan` does (#2387).
  - `IgnoreQueryFilters` appears in no `src/` file outside such a folder — vacuously true today, and bites
    the day a filter is introduced.
  - **Both assertions must first assert their scan is non-empty** (an empty scan passes). Neither has
    anything to protect until #5978 / #5879 add the first `PlatformAdmin/` folder; the guard lands with #5971.
  - **Acceptance for #5971:** the test is shown to fail against a deliberately added violation before it is
    trusted. A statically-detected "query omitted its `TenantId` predicate" is not attempted — it is not
    feasible, which is why the marker is the seam.

### 4. Fate of `AdminAuditLog`, and retention

- **`AdminAuditLog` is migrated into the central trail, then dropped.** Existing rows become entries
  (`Actor` mapped to the operator id where resolvable, otherwise carried as the original actor string;
  the old `TenantId` becomes `SubjectStudioId`; `Action` re-keyed into the dot-namespaced form). A row whose actor string cannot be resolved to an operator
  keeps it in `LegacyActor` and leaves `Actor` null. The
  four `Tenant` events keep feeding the trail through the outbox. Migration and drop are one change under #5971,
  in that order, so no row is lost between them.
- **Retention: 24 months**, matching `data-retention.md` ("Audit logs: 24 months, or longer if
  contract/compliance requires"). A scheduled sweep deletes entries older than that; it is the only delete
  path (§1). This supersedes any shorter figure written elsewhere (the users-page lookup audit carried 12
  months until corrected to 24 in commit `9005dae90`).

## Considered Options

**(A) One central operator trail, platform-scoped, plus module-local `PlatformAdmin/` queries — chosen.**
One place to answer "who looked at this person", one seam a test can guard, and no module reads another's
schema.

**(B) Keep `AdminAuditLog` and add a nullable tenant — rejected.** It is `TenantId`-keyed and Tenant-event
only; retrofitting a nullable key changes a tenant-scoped table into a platform-scoped one and keeps two
audit shapes alive. Migrating is cleaner than mutating.

**(C) Per-aggregate audit fields only — rejected.** They cannot record a *read*, and there is no single
place to query an operator's activity. Kept, but as a complement.

**(D) A Backoffice module with its own cross-module read model — rejected.** It would read other modules'
schemas, breaking the module boundary (`AGENTS.md` → *Development Rules*), or duplicate their data into an
event-sourced projection nothing else needs.

**(E) Audit at the HTTP/middleware layer — rejected.** It sees a URL, not a subject: it cannot tell a list of
non-personal rows from a personal-data detail view, and would either over-log or miss reads.

## Consequences

- #5971 implements the trail, the migration of `AdminAuditLog`, and audits every existing platform-admin
  action; #5978 and #5879 are the first `PlatformAdmin/` queries and must write read entries.
- Every platform-admin read pays one extra insert. Search terms are masked, so the trail itself carries
  less personal data than what it audits; it is still personal-data-adjacent (an operator's interest in a
  person), so reading it takes the DEC-134 permission `platform.operations.read`.
- The architecture test's second assertion is real work, not a one-line grep, because today's isolation
  mechanism is a predicate, not a filter.
- Retention deletes the trail at 24 months; a dispute older than that has no central record, only whatever
  the aggregate fields kept.

## Rollback / Revisit Criteria

- Revisit if EF global query filters are adopted: assertion 1 of §3 stops being vacuous and assertion 2 can
  be replaced by it.
- Revisit if the read-audit write measurably slows a platform-admin list (then batch by request, not skip).
- Revisit the 24-month figure only together with `data-retention.md`, never on its own.
- Reopen the read granularity (§2) only on an owner instruction.

## Implementation notes (#5971, 2026-09-21)

The decision above stands. Implementing it turned up places where the text could not be followed to the letter, or
was silent. Each is recorded here rather than left in the code as an unexplained difference. The two marked
*(decided)* were put to the person running the session as options and chosen; the rest are consequences of the
code's own constraints.

1. **A sentinel actor, not a null *(decided)*.** §1 says `Actor` is null on a migrated legacy row, but the scope
   marker it also mandates, `IPlatformOwned`, declares `PlatformActorId ActorId` — not nullable. The entry keeps
   one type and one marker: `ActorId` is never null, and a row whose actor cannot be resolved carries the
   well-known `OperatorAuditEntry.LegacyOperator` (the all-zero id) with the original string in `LegacyActor`.
   Nothing can mint the sentinel by accident; a real operator id is a random Guid. The property is named `ActorId`
   for the marker's sake, not `Actor`.
2. **Actors known only as a string.** `StudioSettingsUpdated` is written by a studio Host or by the provisioning
   and seeding jobs (`"seed"`, `"provisioning"`), none of which is an operator with a `PlatformActorId`. It is
   recorded under the same sentinel with the string in `LegacyActor` — so `LegacyActor` means "an actor recorded
   only as a string", not strictly "a migrated row". Unlike migrated rows it is written by new code.
3. **The retention sweep has an actor too.** §1 makes the sweep the sole delete path and requires it to be
   recorded, and every entry has an actor. A second sentinel, `OperatorAuditEntry.SystemActor`, names it, distinct
   from `LegacyOperator` so "an unknown person" and "the system" never mix. A sweep that deleted nothing records
   nothing: one daily "deleted 0" row would bury the entries the trail exists for.
4. **Cross-module changes go through the outbox *(decided)*.** §1 asks for an entry "in the same transaction as the
   change it records". Legal publish (ContentHub) and practitioner suspend (Practitioner) live in modules with their
   own `DbContext`, and a module may not reference another, so neither can stage a row in the Platform trail inside
   its own transaction. Their events carry the acting operator's id (`OperatorId`, null for the startup legal seeder
   and other system actors — a null is skipped, not attributed); a Web outbox handler writes the entry. What is
   atomic is the event; the entry appears when the outbox drains, seconds later, and is written idempotently:
   delivery is at-least-once, so the entry carries a nullable `SourceEventId` (the outbox message id) under a
   unique index. This is the one field beyond §1's table. **Changes made inside the Platform module** (tenant
   suspend/activate/deactivate, privacy resolve, conversion-lead resolve, discount grant/remove, invoice
   issue/confirm) do not go through the outbox: their handler stages the entry on the module's own scoped
   `DbContext`, so the aggregate's `SaveChangesAsync` commits both together — strictly stronger than the outbox
   path, and what §1 literally says. The four Tenant events therefore no longer feed the trail through the outbox as
   §4 planned: the three operator events are staged by their handlers (which hold the operator's id, which the event's
   string actor does not), and `StudioSettingsUpdated` is written by `TenantRepository` in the same transaction.
5. **`Reason` is optional on the entry.** §1 says required for a change. The entry cannot know which changes demand
   one; each action enforces its own rule (studio suspend and role grant, both mandatory-reason, when built). The
   entry stores what it is given.
6. **The guard's marker and folder.** §3 allows an `IPlatformAdmin*Repository` name *or* a `[CrossTenantRead]`
   marker. The name pattern would also catch `IPlatformAdminLookupAuditRepository` (#5879), an audit **writer**, so
   the guard uses only the explicit attribute, in `FlowOS.BuildingBlocks.Application.Platform`. The folder is
   `<Project>.Application/PlatformAdmin/` (`FlowOS.Modules.Platform.Application/PlatformAdmin/`), not a bare
   `Application/PlatformAdmin/`. §3's "operator-audit writer contract" restriction is read as applying to
   cross-tenant **reads**: change handlers stage entries from their own module's Application (item 4), which is
   what §1 requires, and confining `OperatorAuditTrail` to `PlatformAdmin/` would forbid every audited change.
   Neither assertion has a real subject until #5978 / #5879 add the first `PlatformAdmin/` folder; each first
   asserts its scan found something and is shown to fail against a violation built for the purpose.
7. **Not done here.** `PlatformAdminLookupAudit` (#5879, `IPlatformGlobal`, string operator, 24-month sweep of its
   own) is a second audit shape that already shipped; folding it into this trail is a follow-up, not part of
   #5971. The audit-log **page** is #5973 (`/platform/audit`, `docs/ui/pages/platform/audit/spec.md`);
   `ListOperatorAuditEntries` is built here because the trail is unread without it, and it audits its own view
   before reading a row. #5973 added one thing to it: a refused view-audit write is rethrown under its own key,
   `platform.audit.view_not_recorded` (`ListOperatorAuditEntriesHandler.ViewNotRecorded`), so the page can say
   «the log refused to be read unaudited» instead of «the read failed» — two states an operator must not
   confuse with an empty log. The fail-closed behaviour itself is unchanged. Every load and every page or
   filter change is one view entry: a paging click is an operator reading a different slice of other operators'
   activity, and the page says so in a standing line rather than batching them.

## Related Documents

- `docs/domain/decision-log.md` → DEC-135, DEC-134, DEC-011
- `docs/architecture/data-retention.md`, `docs/architecture/authorization-model.md`
- `docs/architecture/tenant-context.md`, `docs/architecture/tenant-strategy.md`, `docs/architecture/saas-readiness.md`,
  `docs/architecture/data-access.md`
- ADR-0002 (shared PostgreSQL with `TenantId` isolation), ADR-0004 (module boundary and contract model),
  ADR-0015 (transactional outbox)
