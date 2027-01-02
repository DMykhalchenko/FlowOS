# Architecture and development rules — the full text behind AGENTS.md

Trace ID: TRC-PROC-AGENT-CONFIG-001

The finer conditions, reasons, measurements and cases behind the rules of `AGENTS.md`, moved here word for word on 2027-01-02 (#14146) so that a
session does not read them before every task. **`AGENTS.md` is the rule: where the two differ, it wins.** Change a rule there;
add a case or a measurement here.

## Architecture Rules

For non-trivial domain work, identify in order:

1. Bounded context
2. Business workflow
3. Aggregate root
4. Entities and value objects
5. Commands and queries
6. Domain events
7. Invariants and typed errors
8. Tenant rules

Only then consider persistence, API, and UI. Do not start from database tables, EF migrations, CRUD pages, DTOs, or UI forms.

Before proposing a non-trivial domain or module-boundary change, read the derived diagrams instead of reconstructing the model by opening projects cold:

- `.tmp/flowos/diagrams/modules/<Module>.mmd` — the module's domain class diagram: aggregates, value objects, inheritance, and the events each type raises.
- `.tmp/flowos/diagrams/module-dependency-graph.mmd` — the cross-module dependency graph, derived from real `.csproj` `ProjectReference` edges. It shows the boundary the architecture tests enforce, so a proposed reference that would add an edge here is visible before it is written.

`flowos issue get <N>` **injects** the module class diagram for the issue's `domain:*` label directly into its output, generating it on demand — so a fresh clone needs no setup step. When no diagram applies it says which case it is (`no domain: label`, or `domain:ui maps to no module under src/Modules`); silence would read as "no diagram is relevant", which is a different claim. `--no-diagrams` opts out.

Generate them by hand with `flowos diagram generate <Module>` / `--all`; `flowos diagram list` shows what exists. They are **derived, host-local artifacts** under `.tmp/` — never committed, so a fresh clone has none and you generate the ones you need.

**Record what you read.** Every Feature/Task/Bug carries a required `Design sources reviewed:` field, and the PR template repeats it under *Traceability*. Name what you actually read before writing:

- **`domain:*` module work** — the module class diagram, and for a boundary change the cross-module dependency graph.
- **`domain:ui` work** — the **canon spec** (`docs/ui/components/<Name>/spec.md`, `docs/ui/pages/<area>/spec.md`; resolve with `flowos canon <component|route>`). There are no aggregates in the Web layer to draw, so a class diagram is not the artifact — the spec is.

`flowos issue get <N>` injects whichever applies. `N/A` remains a legitimate answer, but say why.

The field was `Diagrams reviewed:` until flowos-ops#706, when nine consecutive UI issues answered `N/A` **truthfully** — no class diagram applied — while the canon specs that *did* apply changed two decisions outright. **A required field whose honest answer is almost always `N/A` teaches people to skip it**, which is the silent decay the rule exists to prevent. Name the artifact the work actually has.

**Freshness contract.** A diagram that no longer describes the code is worse than none, because it is trusted. When a change touches a module's domain types, regenerate that module's class diagram before you rely on it again or cite it in review. The cross-module graph needs no such care — `flowos context rebuild` regenerates it on every commit. `flowos diagram check [<Module>…]` reports any *generated* diagram whose sources have moved on (exit 2 on findings, `--fix` to regenerate); a diagram you never generated is not drift. The pre-commit hook runs the check for the modules whose domain files are staged — non-blocking, `FLOWOS_HOOK_DIAGRAM=1` to enforce.

Layering: Domain → Application → Infrastructure → UI.

- `src/BuildingBlocks/` — shared kernel. Only primitives, `TenantId`, and cross-cutting contracts. No business logic.
- `src/Modules/<Name>/` — one bounded context per module, split into Domain / Application / Infrastructure.
- `src/Web/` — composition root and host. No business logic.
- Domain layer has zero infrastructure dependencies. Application orchestrates; domain decides.
- **Aggregate roots raise domain events via a `DomainEvents` collection, and a transactional outbox DELIVERS them (#2544 / ADR-0015, shipped).** `DomainEventOutboxInterceptor` drains every tracked aggregate's events into an outbox table INSIDE the same `SaveChanges` transaction — an event exists iff its aggregate's commit did — and `OutboxDrainWorker` dispatches each row to any `IOutboxEventHandler` registered for that type. It is **universal, not per-module** (registered open-generic, so every `DbContext` has it). **`b.Ignore(x => x.DomainEvents)` is NOT an opt-out** — it is required EF mapping hygiene; the interceptor reads events off the aggregate INSTANCE at runtime, so a context that `Ignore`s the collection still publishes every event. Reading `Ignore(DomainEvents)` as "this module is disconnected" is a common and wrong inference.
- **The gap is CONSUMERS, not delivery. To react to an event, register an `IOutboxEventHandler` for its type** — never a `SaveChangesAsync` override or an in-process post-commit dispatcher, which would fire on work that may still roll back. Most event types have no handler and the drainer marks those handled-with-no-subscriber **deliberately, not as an error**, so the gap is silent. Two traps worth carrying here rather than in the doc: **`IOutboxEventHandler` is NOT generic** — it declares a `string EventType`, so a search for `IOutboxEventHandler<T>` finds nothing and that zero reads exactly like "no subscribers exist" (cost three people a false start on #3639); and **any consumer count is stale by default** — do not read one, run the census. Mechanism, the census command with its controls, and the current measurement: [`docs/architecture/domain-event-outbox.md`](../../architecture/domain-event-outbox.md).
- Value objects are immutable. Aggregates enforce all invariants; the application layer must not bypass domain logic.
- **Every EF `DbContext` is registered `Scoped`, and in Blazor Server one DI scope is the circuit** (the lifetime of a user's live connection) — so a `DbContext` is shared by every component on screen, and two components with overlapping async data calls (a parent's gate check and its child's independent query, e.g.) race on it and crash (`InvalidOperationException: A second operation was started on this context instance`, #2453). A Web-layer `I*Client` implementation must not constructor-inject a repository, Application handler, or `DbContext` directly — it must resolve them per-operation from a fresh `IServiceScopeFactory` child scope (see `StudioSettingsClient`, ADR-0014). Enforced incrementally by `WebClientScopeIsolationGuardTests` (`tests/Architecture/`) against an allowlist that shrinks as each client migrates (#2454).

## Development Rules

- Make only high-confidence changes. When uncertain about a module boundary or domain invariant, ask rather than guess.
- Never reference one module's internals from another. Cross-module communication goes through domain events or explicit contracts only.
- Every entity and aggregate must implement `ITenantOwned` — tenancy is a hard invariant across all modules. Tenant-owned data is tenant-scoped by default (shared database with `TenantId` isolation).

  **`ITenantOwned` is the default, and three other scopes exist — each with a marker AND a guard that holds it to it.** An aggregate whose subject may be a person *rather than* a studio cannot be tenant-owned, because a platform actor has no tenant (DEC-011) — and that decision is what `IPlatformOwned` **is**, so implementing the marker is how an aggregate inherits the ratification instead of needing its own. 22 domain types do, measured 2026-09-05: `PractitionerProfile` (DEC-011's own subject) and `Telegram…PlatformTelegramBinding` (DEC-101/ADR-0005 — the platform bot speaks to a person before any studio exists) among them, and — **ratified before they are written, deliberately** — `DeveloperPlatform…DeveloperAccount` and `AppRegistration` (DEC-114/#5032: a developer exists before any studio installs anything, and one published app serves many tenants) will join them. Those last two are in no module yet; the entry runs ahead of the code because `ITenantOwned` is BOTH the default and what the architecture tests enforce, so an author reaching for the default would ship the wrong answer green.

  | The aggregate belongs to | Marker | Guard | Ratified by |
  |---|---|---|---|
  | a studio — the default | `ITenantOwned` | `TenantOwnershipCoverageTests` | — |
  | a person | `IPlatformOwned` (carries a `PlatformActorId`, never a `TenantId`) | `PlatformScopeInvariantTests` | DEC-011 |
  | the platform itself, and so to nobody | `IPlatformGlobal` (declares no member, on purpose) | `PlatformGlobalScopeTests` | DEC-075/#3554 — narrow, named exception for a nullable, audit-attribution `PlatformActorId` (who last acted, not who owns it): DEC-142 |
  | a studio only sometimes | `INullableTenantOwned` | `TenantOwnershipCoverageTests` | DEC-109 |

  **The register below is NOT a census of platform-scoped types — it is the FOURTH shape, the one no guard can recognise on its own:** an aggregate root that declares **no scope marker at all** and discriminates its subject with a value object instead (`SubscriptionSubject`, `ConnectionOwner`, `SlotOwner` are the same shape three times, deliberately, so a later slice can map one onto another). Nothing about such a type looks wrong to a compiler or to any of the three guards above — an aggregate that simply *forgot* tenancy is structurally identical to one that renounced it — which is exactly how `Subscription` stayed an **unrecorded** exception for months: this line existed, `Subscription` contradicted it, and nothing surfaced the contradiction, which is how the next reader concludes the rule is soft. So the criterion for a row here is mechanical — *no marker* — and `PlatformScopeRatificationGuardTests` fails the build for a marker-less aggregate root that has none (DEC-115).

  (The table of marker-less aggregate roots is in `AGENTS.md` → *Development Rules*, where a test reads it.)

  A new marker-less aggregate needs a DEC entry naming it and a row here in the same change. Adopting one of the four markers needs neither — the marker is the declaration, and its guard is the enforcement. **A hard invariant with undocumented exceptions is not an invariant — it is a habit.**

  A second, narrower exception class exists for a type that is only *sometimes* tenant-owned and so cannot satisfy `IPlatformOwned`'s "never carries a `TenantId`" contract either: a nullable `TenantId`. Two shapes cover it — `TenantOwnershipCoverageTests.DeclaredExceptions` for a type that cannot implement any interface (`Tenant`, the aggregate that *defines* a tenant and so does not belong to one; `FlowOSUser`, whose `TenantId` is null for a platform-scoped user and non-null for a studio one, and which extends `IdentityUser<Guid>` so it cannot implement `ITenantOwned` as-is) — and `INullableTenantOwned` for one that can: `ScheduleSlot` (DEC-109 — the venue, not the owner, is what's optional; `SlotOwner` stays the entitlement authority regardless of whether `TenantId` is set) implements it directly, which is also how `DomainEventOutboxInterceptor` knows to stamp a tenant-owned slot's events with their real tenant rather than falling through to null. `ActionItem` (DEC-361) is the same shape, and so is `ActOccurrence` (DEC-364, #7393: an independent teacher's class has no studio, and its unique key over an empty tenant is `NULLS NOT DISTINCT`). So is `NotificationRequest` (DEC-366, chain of #7393: the reminder and closed-class emails of a class with no studio; a null tenant is legal only with an `actor:` recipient, and both its unique indexes are `NULLS NOT DISTINCT`). **Built: the nullable tenant, the migration and the indexes (#7955); the events and by-recipient readers (#7956); `Create` / `RequestNotificationCommand` / the delivery side accepting a null tenant for an `actor:` recipient (#7957); and the two producers, the unclosed-class reminder and the closed-class prompt, requesting one for a class with no studio, in the teacher's name (#7958).** Nothing creates such a request until a studio-less occurrence exists, which needs `Release.Attendance.StudioLessOccurrence` on. `NotificationRequest.TenantId` **throws** for one, so read DEC-366 before touching a reader of it. For `ActOccurrence`, **built: the aggregate, the migration and the key (slice b, #7930), the null-aware events and readers (c), and the sweeper opening an occurrence for a venue-less practitioner-owned slot (d, #7945) — behind the default-off release flag `Release.Attendance.StudioLessOccurrence` (#7947)**; `ActOccurrence.TenantId` answers for every tenant-owned occurrence and **throws** for a studio-less one; read DEC-364 and the notes on #7393 before touching a reader of it.
- Domain errors are signalled via `InvalidOperationException` with a dot-namespaced message key (e.g. `"booking.class_is_full"`). Never throw generic exceptions from domain logic. **One recorded exception (owner, 2026-12-15, #8701):** a guard against a programmer error — a null or blank argument the caller's own code must never pass (`ArgumentException.ThrowIfNullOrWhiteSpace`, `ArgumentNullException.ThrowIfNull`) — stays as it is: no user can reach it, so it gets no key and no translation. Anything a person's input can trigger is a domain error with a key.
- Never add business logic to infrastructure, application, or UI layers that belongs in the domain.
- Keep platform billing separate from studio client payments.
- Make small, vertical, bounded changes — each PR (a layer of a stack, when the task is large) reviewable on its own; the size of a change is a reason to stack its PRs, never to cut the issue into smaller issues. Do not add features, abstractions, or error handling beyond what the task requires.
- Unfinished user-visible behaviour merged before it is complete is gated behind a **default-off** release flag, so a release can promote `main` on any day without shipping it. Policy — what must be flagged, default-off, the introduce/enable/remove lifecycle: `docs/process/feature-flags.md` (the mechanism itself is tracked as #6980, not built yet).
- Never commit commented-out code. Delete it.
- Update documentation in the same change when behaviour, contracts, policies, or architecture change.
- Prefer constants over repeated literals; enums for bounded state sets. Prefer centralized dependency/build config via `.props` / `.targets`. Prefer PowerShell for automation scripts.
