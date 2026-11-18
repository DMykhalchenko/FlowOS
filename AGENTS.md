# AGENTS.md

Trace ID: TRC-PROC-AGENT-CONFIG-001

Canonical operating rules for all AI agents working in the FlowOS repository. This file is the single source of truth. Read it before doing any non-trivial work. Procedural reference (CLI commands, build, deployment) lives in on-demand skills — see [Tooling, Build & Deploy](#tooling-build--deploy).

## Project

FlowOS — a platform for stable, sustainable human interaction, grounded in trust, intention, and personal responsibility. It gives practitioners, studios, and students tools to build real relationships based on earned reputation, not lock-in. Single studio first, SaaS-ready from day one.

**Stack:** .NET 10 · C# · PostgreSQL · EF Core · Blazor · Podman · xUnit · GitHub Projects v2.
**Architecture:** Practical DDD · Modular Monolith · Tenant-Aware SaaS · CQRS (pragmatic) · Domain Events. Each business module is independently bounded and must not reference sibling modules directly.

## Authority and File Map

- **`AGENTS.md`** (this file) — authoritative rule source, checked into the repo. When any instruction conflicts, this file wins.
- **`CLAUDE.md`** — the Claude Code entry point. It imports this file via `@AGENTS.md` and adds only Claude-Code-specific layers (subagents, skills, MCP servers, session memory). It does not restate these rules.
- **`.claude/agents/*.md`** — Claude Code subagents. **`.claude/skills/*`** — on-demand reference skills (see [Tooling, Build & Deploy](#tooling-build--deploy)).

Source-of-truth hierarchy for repository knowledge:

1. `docs/architecture/*`
2. `docs/domain/*`
3. `docs/process/*`
4. `.github/ISSUE_TEMPLATE/*`
5. `.github/pull_request_template.md`

Finding a doc: the generated, always-fresh, ranked per-file index at `.tmp/flowos/context-index/flowos-context-guide.md` is the exhaustive router (rebuild it with `flowos context rebuild`; bare `flowos context` is a command *group* — `clear|rebuild|diagrams|diagram` — and refuses without one); `docs/README.md` is the stable top-level areas map to pick an area. `docs/process/context-routing.md` defines knowledge ownership and command/task routing. Repository documentation and current templates override memory, assumptions, or older instructions. Raise open questions instead of inventing requirements.

## How to Start Any Task

**Operating procedure (not optional).** The tool-first workflow — session start, `flowos msg watch` subscription, `flowos issue get --context`, the planning loop, community-bug intake, and flowos-first-vs-raw-`gh` — is the shared **FlowOS Operating Procedure**: synced copy at [`docs/process/flowos-operating-procedure.md`](docs/process/flowos-operating-procedure.md) (canonical in `flowos-ops`; do **not** edit the copy — reconcile to source). It is enforced, not advisory. The mandatory session-start block (verbatim, FOP §1):

> **Before any non-trivial work, in order:**
> 1. `flowos status` — current work context, daemon health, staleness of every local data source. If the daemon is unreachable, see the [Daemon unavailable fallback](#implementation-lifecycle) before proceeding.
> 2. **Subscribe to the team channel** — start a persistent `flowos msg watch` *whose output you read* *before* starting work, not after. An agent that isn't watching silently misses peer dispatches, collision flags, and CI/stuck-agent alerts.
> 3. Read `.tmp/flowos/context-index/flowos-context-guide.md` — the ranked doc map; load the rank-1 docs for the workflow instead of guessing folders (rebuild via `flowos sync` / `flowos context rebuild` if stale). It is the exhaustive per-file router; use `docs/README.md` to pick a top-level area.
> 4. Read this file for the FlowOS domain rules the FOP doesn't cover.

**Per task:** load the issue with **`flowos issue get <N> --diff --pr-comments`** (this is docs-into-task + diagram pointers — not `gh issue view`), then `flowos issue start <N>`. Only those two flags do anything: `--context` and `--related` are **default on** and `--diagrams` is kept only for compatibility, since the class diagram is injected by default — trust `flowos issue get --help` over this line. The three no-ops were removed rather than left in place, because a mandated incantation that is mostly inert teaches typing that changes nothing and hides which part still matters.

**Flowos-first — never reach for raw `gh`/API when a `flowos` command exists** (FOP §3). Then consult `docs/process/context-routing.md` for FlowOS routing; read only the docs relevant to the task; inspect the current implementation and repo format before proposing changes; delegate to a subagent in `.claude/agents/` when one fits (see [Subagents](#subagents)).

### Before any UI change — board-index hard gate

Before **any** change under `src/Web/**` (page, component, style, animation), STOP and find the approved board FIRST — this is per-touch, not optional or once-per-session (owner ruling 2026-10-21):

1. Resolve the route or component through **`docs/ui/redesign/board-index.md`** to its board in `docs/ui/redesign/canvas/` (phone, `Desk*` for 1440 px, states), plus the `decisions-D*.md` that refine it and the spec in `docs/ui/**/spec.md`.
2. Read them and implement what the board shows. **The board is the only visual source**; where a board exists, an old `mockup.html` is not.
3. **The agent does not guess in code**: no layout, spacing, colour, state or text under `src/Web/**` that is not on an approved board. If the board is missing or does not cover the state, **draw or edit the board first** by [`docs/ui/redesign/board-authoring.md`](docs/ui/redesign/board-authoring.md) (owner ruling 2026-10-26): a `docs/canvas-boards-…` branch, 390/1440 renders, a docs PR with the PNGs attached. **The owner approves it** — the owner's approving review on that PR; an agent's review never ratifies a board, and the PR's opener disarms native auto-merge (`gh pr merge <N> --disable-auto`) so a green check plus an agent review cannot merge it. Code cites the board only after that PR is merged. Product questions, and conflicts between two ratified sources, go to the owner's design chat instead of being drawn.
4. Only the invisible is the agent's call: domain, data, tests, slicing, order, technique.
5. A UI PR carries a `Board:` line and 390/1440 px screenshots beside the board, same states; the reviewer compares to the board, not to the spec.

This gate is a mechanism, not only a rule (#8412): the `board-gate` hook refuses an edit under `src/Web/**` until the session has opened the board the index names for that route or component, and refuses `flowos issue finish` / `flowos pr open` for a UI diff whose body lacks a `Board:` line and a `Table: #8226 · <route> · <state>` line matching the live #8226 row (`Board: N/A — <reason>` for work that changes no pixel; override `FLOWOS_BOARD_GATE_OFF=1`, logged). Mechanism: `.claude/rules/hooks.md` → `board-gate`.

The `frontend-ux` skill Step 2 *is* this check. `flowos canon <component|route>` still points at the old `mockup.html` until flowos-ops resolves through the index — go by the index.

**Daemon-maintained artifacts** — read these instead of querying GitHub directly: `.tmp/flowos/state/github-state.json` (daily GitHub snapshot), `.tmp/flowos/context-index/flowos-context-guide.md` (ranked doc map, rebuilt every commit), and the project reports, which are **not files in your checkout**: read them with `flowos report get project-health` / `flowos report get current-iteration` (built live by the daemon over gRPC; `flowos report generate` only regenerates the daemon's own copy, which lives inside its container — until flowos-ops#2197 its printed `/app/...` paths sent readers to a file they could not open). The `docs/reports/` copies are **retired stubs that never update**, and `release-readiness.md` was deleted outright in #3247 — this line named it for months after. Full table, freshness, and the 48-hour staleness rule are in the `flowos-tooling` skill.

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
- **The gap is CONSUMERS, not delivery. To react to an event, register an `IOutboxEventHandler` for its type** — never a `SaveChangesAsync` override or an in-process post-commit dispatcher, which would fire on work that may still roll back. Most event types have no handler and the drainer marks those handled-with-no-subscriber **deliberately, not as an error**, so the gap is silent. Two traps worth carrying here rather than in the doc: **`IOutboxEventHandler` is NOT generic** — it declares a `string EventType`, so a search for `IOutboxEventHandler<T>` finds nothing and that zero reads exactly like "no subscribers exist" (cost three people a false start on #3639); and **any consumer count is stale by default** — do not read one, run the census. Mechanism, the census command with its controls, and the current measurement: [`docs/architecture/domain-event-outbox.md`](docs/architecture/domain-event-outbox.md).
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

  | Marker-less aggregate root | Why it declares no scope | Ratified by |
  |---|---|---|
  | `Platform…Tenants.Tenant` | it *defines* a tenant, so it cannot belong to one | DEC-115 (also `TenantOwnershipCoverageTests.DeclaredExceptions`) |
  | `Platform…Subscriptions.Subscription` | owns EITHER a studio or a practitioner and must carry no tenant FK (anti-capture) | DEC-095 (recorded there as the precedent), #3175 |
  | `Platform…Subscriptions.BillingPaymentMethod` | the card-on-file for that subscription, keyed by the same `SubscriptionSubject` | DEC-115, #3180b |
  | `Payments…PaymentProviderConnection` | the connection's subject may be a person rather than a studio | DEC-095/ADR-0019 |
  | `Conversations…Conversation` | one conversation has a person (`PlatformActorId`) on one side and may have a space (`TenantId`) on the other — a participant discriminator «person or space», never one scope (domain built in A2, #7449); a space's side may face a «контакт Meta» — a sender on the space's Facebook Page / Instagram who is not a FlowOS person (#10244) | DEC-262, DEC-360, DEC-402, ADR-0025 |
  | `Conversations…Message` | one message of a conversation, its own aggregate root (a thread is read a page at a time); it declares no marker and takes its scope from its `Conversation` | DEC-360, D24-Q15 |
  | `Conversations…UserMessageTemplate` | a text a person OR a space keeps to start a message from — its owner is the same participant discriminator as a conversation's (`Person` / `Space`), never one scope; read only by owner, a space's by its owner and administrators | DEC-262, DEC-363 |
  | `Platform…Subscriptions.DocumentSigningRequest` | the qualified-signature counterparty is a `SubscriptionSubject` — studio or practitioner, same as `Subscription` | DEC-125, #4507 |

  A new marker-less aggregate needs a DEC entry naming it and a row here in the same change. Adopting one of the four markers needs neither — the marker is the declaration, and its guard is the enforcement. **A hard invariant with undocumented exceptions is not an invariant — it is a habit.**

  A second, narrower exception class exists for a type that is only *sometimes* tenant-owned and so cannot satisfy `IPlatformOwned`'s "never carries a `TenantId`" contract either: a nullable `TenantId`. Two shapes cover it — `TenantOwnershipCoverageTests.DeclaredExceptions` for a type that cannot implement any interface (`Tenant`, the aggregate that *defines* a tenant and so does not belong to one; `FlowOSUser`, whose `TenantId` is null for a platform-scoped user and non-null for a studio one, and which extends `IdentityUser<Guid>` so it cannot implement `ITenantOwned` as-is) — and `INullableTenantOwned` for one that can: `ScheduleSlot` (DEC-109 — the venue, not the owner, is what's optional; `SlotOwner` stays the entitlement authority regardless of whether `TenantId` is set) implements it directly, which is also how `DomainEventOutboxInterceptor` knows to stamp a tenant-owned slot's events with their real tenant rather than falling through to null. `ActionItem` (DEC-361) is the same shape, and so is `ActOccurrence` (DEC-364, #7393: an independent teacher's class has no studio, and its unique key over an empty tenant is `NULLS NOT DISTINCT`). So is `NotificationRequest` (DEC-366, chain of #7393: the reminder and closed-class emails of a class with no studio; a null tenant is legal only with an `actor:` recipient, and both its unique indexes are `NULLS NOT DISTINCT`). **Built: the nullable tenant, the migration and the indexes (#7955); the events and by-recipient readers (#7956); `Create` / `RequestNotificationCommand` / the delivery side accepting a null tenant for an `actor:` recipient (#7957); and the two producers, the unclosed-class reminder and the closed-class prompt, requesting one for a class with no studio, in the teacher's name (#7958).** Nothing creates such a request until a studio-less occurrence exists, which needs `Release.Attendance.StudioLessOccurrence` on. `NotificationRequest.TenantId` **throws** for one, so read DEC-366 before touching a reader of it. For `ActOccurrence`, **built: the aggregate, the migration and the key (slice b, #7930), the null-aware events and readers (c), and the sweeper opening an occurrence for a venue-less practitioner-owned slot (d, #7945) — behind the default-off release flag `Release.Attendance.StudioLessOccurrence` (#7947)**; `ActOccurrence.TenantId` answers for every tenant-owned occurrence and **throws** for a studio-less one; read DEC-364 and the notes on #7393 before touching a reader of it.
- Domain errors are signalled via `InvalidOperationException` with a dot-namespaced message key (e.g. `"booking.class_is_full"`). Never throw generic exceptions from domain logic.
- Never add business logic to infrastructure, application, or UI layers that belongs in the domain.
- Keep platform billing separate from studio client payments.
- Make small, vertical, bounded changes — each PR (a layer of a stack, when the task is large) reviewable on its own; the size of a change is a reason to stack its PRs, never to cut the issue into smaller issues. Do not add features, abstractions, or error handling beyond what the task requires.
- Unfinished user-visible behaviour merged before it is complete is gated behind a **default-off** release flag, so the weekly window can promote `main` without shipping it. Policy — what must be flagged, default-off, the introduce/enable/remove lifecycle: `docs/process/feature-flags.md` (the mechanism itself is tracked as #6980, not built yet).
- Never commit commented-out code. Delete it.
- Update documentation in the same change when behaviour, contracts, policies, or architecture change.
- Prefer constants over repeated literals; enums for bounded state sets. Prefer centralized dependency/build config via `.props` / `.targets`. Prefer PowerShell for automation scripts.

## Code Conventions

- File-scoped namespace declarations. One type per file.
- Use `is null` / `is not null` instead of `== null` / `!= null`.
- Declare variables non-nullable. Check for `null` only at system boundaries (user input, external APIs). Trust the C# null annotations — do not add null checks the type system makes redundant.
- Prefer `readonly record struct` for value objects, `sealed record` for domain events.
- `private` fields before constructors. `public` members after constructors.
- Pattern matching and switch expressions over chains of `if`/`else if`.
- Use `nameof` instead of string literals when referring to member names.
- **An enum persisted by ORDINAL is append-only, and its values are written out explicitly.** EF stores such an enum as the underlying number, so *inserting* a value renumbers every value after it and **silently relabels rows already in the database** — no exception, no failing test, no migration to point at. A new value goes at the **end**, whatever reading order suggests, and every value carries its number in the source so a reader sees the numbering instead of inferring it from position. This is not hypothetical: `OccurrenceStatus` needed `Closing` and `Abandoned` (#3087), and the natural place for `Closing` — between `Open` and `Sealed` — would have turned every stored `Sealed` occurrence into a `Closing` one. **Renaming** a value is free; **reordering** is not. An enum persisted as a **string** has neither constraint, so the mapping must say which kind it is rather than leaving the next author to guess.
- Apply `.editorconfig` formatting. `dotnet format` enforces it — the CI `format` step blocks the build if violated.
- **Every authored source file under a licensed tree opens with its SPDX identifier** — `.cs`, `.razor`,
  `.css`, `.js` under `src/**` carry `SPDX-License-Identifier: Apache-2.0`; under `pro/**`,
  `LicenseRef-FlowOS-Pro` (DEC-083). Generated files keep `// <auto-generated />` as the first comment
  and take the identifier on line 2. The line is not documentation: `LicenseHeaderBoundaryGuardTests`
  asserts that a file's identifier equals the license of the directory it sits in, so a file moved
  across the kernel/Pro boundary fails the build until the license change is stated in the diff. Apply
  with `pwsh ./scripts/tooling/license-headers.ps1`; never resolve a mismatch by rewriting the
  identifier — the mismatch IS the finding.

## Code Comments

- Default: no comments. A well-named type or method is self-documenting.
- Do comment: hidden constraints, concurrency hazards, workarounds for upstream bugs, non-obvious invariants, and intentional deviations from the obvious approach.
- For an external-bug workaround, include `// Workaround: <description> — remove when <condition>` with an issue link.
- Do not restate what the code does.

## Testing and Quality

- Tests live in `tests/Unit/<Module>/` (domain unit) and `tests/Integration/<Module>/` (integration). Architecture tests live in `tests/Architecture/` and enforce module boundaries — run them when adding new project references.
- Use xUnit. Test class names: `<AggregateOrService>Tests`. Method names describe the scenario: `MarkPresent_IsIdempotentOnRepeat`.
- Domain unit tests must be synchronous when possible. Do not use mocking frameworks — test domain logic through real aggregates. Where a double is genuinely required, use `NSubstitute`; never `Moq`.
- Do not emit `// Arrange` / `// Act` / `// Assert` comments.
- Every new domain behaviour must have a unit test before the PR is opened. Cover tenant isolation for critical tenant-scoped flows.
- Never leave a newly added test commented out or `[Skip]`-ed without a tracking issue.
- Run relevant tests or state explicitly why they were not run.
- Tests that require a running container (e.g. Testcontainers/PostgreSQL) must carry `[Trait("Category", "RequiresContainer")]`. `fast` never runs tests at all (build-only), and `./dev.ps1 integration` is the explicit, always-on way to run them by hand — but `./dev.ps1 ci` (and the daemon's own `test` step, which runs the same filter) is **node-dependent, not exclusionary**: it includes `RequiresContainer` when the build node has a reachable container runtime and excludes it otherwise, printing which case it took (flowos-ops#1096 — the previous "excluded from `ci` gates" wording here, and the matching claim in `.claude/hooks/suite-reach.py`, were false on any node with a podman/docker socket, e.g. `flowos-dev-host`). Never assume either way from this line — read the step's own `[container suites INCLUDED/SKIPPED]` line. That is now load-bearing for a second reason: since #4918 the step may run on a **GitHub Actions runner** instead of a build node, which is a different machine with a different answer, and while the fleet is paused (#4951) it is the *usual* one. Do not add this trait to in-memory domain or application tests — those belong in the standard unit/integration test projects and must run in every gate.
- Tests that require a live browser must carry `[Trait("Category", "RequiresE2E")]` and live in `tests/UI/`. Run via `dotnet test --filter "Category=RequiresE2E"`. E2E infrastructure lives in `tests/UI/FlowOS.UI.E2E.Tests/Infrastructure/`: `BrowserProfiles` (Desktop/DesktopWide/IPhone11/IPhone15/IPad + Theme), `AuthHelper` (storage-state cache, login once per email), `E2ESeedFixture` (Bogus seed 1337, Npgsql direct inserts — clients/instructor/slots), `TraceHelper.RunAsync` (saves trace zip only on failure), `VisualRegressionHelper` (ImageSharp pixel diff, 2% threshold, diff PNG on failure). Required env vars: `FLOWOS_E2E_BASE_URL`, `FLOWOS_E2E_EMAIL`, `FLOWOS_E2E_PASSWORD`; optional: `FLOWOS_E2E_DB_CONNECTION_STRING` (seed fixture), `FLOWOS_E2E_UPDATE_SNAPSHOTS=1` (refresh baselines), `FLOWOS_E2E_TRACE_DIR`. `RequiresE2E` runs in no local/CI gate (deliberately — see `docs/process/quality-gates.md` → *E2E Suite Gate*) and is observed only via a scheduled staging run reported to the team chat, not a PR gate.

## Implementation Lifecycle

Every agent-driven implementation task follows this sequence:

1. **`flowos issue start <N>`** — creates/switches to the correct branch idempotently, detects dirty trees, and records the **work context** (issue number, title, branch, repo) in `~/.local/share/flowos-ops/context.json`. That file is **CLI-local, per-machine, and global — one context at a time**, so each `issue start` overwrites the previous one, and two concurrent sessions on one host share it. The daemon does **not** hold the work context: it keeps only the issue number on your agent registration (via heartbeat), not the branch, title or PR — so nothing daemon-side can correct a stale one. It expires 7 days after the last write, and every write re-stamps that clock; a context is *not* cleared when its issue closes, which is the root of flowos-ops#689/#696/#1054. **Every command that takes the branch or issue from context inherits the stale one** — `pipeline run` builds a merged branch, `pr open` titles a PR from a finished issue, and `push` pushes the wrong branch *and reports success*. Treat the list as open, not complete: if a command acts on the wrong issue or branch, suspect this file first — `flowos status` prints it, `flowos context clear` resets it.

   **`git switch main && git pull --ff-only` BEFORE `issue start`, every time.** The branch is cut from whatever `HEAD` is, not from `main`, so starting an issue on the previous issue's branch silently makes the new one **carry that issue's commits** — and nothing looks wrong, because GitHub diffs against the merge-base: the PR reads correctly and CI passes. It surfaces only when the *other* issue merges and the PR turns `CONFLICTING` for reasons absent from its own diff (FlowOS#3541: three commits, two of them another issue's; the fix was rebuilding the branch from `origin/main`, not a rebase). If a PR ever conflicts inexplicably, run `git log --oneline origin/main..<branch>` before touching the diff — a commit whose subject names a *different* issue is the whole answer.
2. **Implement** — read `docs/process/context-routing.md`; load only the documentation relevant to the task. Respect the [Architecture Rules](#architecture-rules) order.
3. **Review** — run `/code-review` before committing; `/security-review` for security-sensitive changes; `/verify` if runtime behaviour changed. Resolve findings.
4. **Commit** — gates are **non-blocking by default**: build and tests never block `commit`/`push`. The pre-commit hook runs only fast checks (gitleaks secret scan + a UTF-8 BOM strip of staged `.cs` files — `dotnet ef migrations add` writes one, `.editorconfig` forbids it, and the whitespace pass does not check charset, so the only thing that used to catch it was CI failing at `format` with `error CHARSET` on a diff whose C# was fine (flowos-ops#1093) + a fast `dotnet format whitespace --folder` of staged files + a `ruff format` of staged `.py` files (blocks if `ruff` isn't installed, since silently skipping would reproduce the exact gap it closes — #4879) — a `dotnet format whitespace --verify-no-changes` and `ruff check` lint are the CI gates on push (whitespace only since #5256: `ci` builds with `-p:FlowOsStrictWarnings=true`, so the analyzer diagnostics that the `format` step used to re-compile the solution for now fail the build itself — same rules, same threshold, one compilation) — plus `flowos diagram check` when domain or `.csproj` files are staged, and `flowos ui canon-check --staged` when `src/Web/**` is, and a **blocking** text scan of the staged `.cs`/`.razor` diff for a new direct `DateTime(Offset).UtcNow/Now/Today` read above `WallClockReadBaseline.txt` (`scripts/tooling/wall-clock-read-check.ps1`, same detector file as `WallClockReadGuardTests`; override `FLOWOS_HOOK_WALLCLOCK_OFF=1`, #9702)); the pre-push hook skips local CI. Build + tests run on push. **Two executors post a check — the GitHub Actions `ci` workflow** (`.github/workflows/ci.yml`, which invokes the same `./dev.ps1 ci` entry point rather than re-declaring the steps) **and the daemon pipeline**, which posts `flowos/ci` from a build-node run (true on every push, not only the first, as of flowos-ops#598) — **but which one actually runs, and which one gates `main`, is an owner-flipped pair of settings, not a fact this file can carry.** The owner has flipped this at least twice: build-fleet paused / GitHub Actions `ci` required (2026-09-02, #4918/#4951, cost/capacity reasoning) → build-fleet un-paused / GitHub Actions `ci.yml` disabled / daemon `flowos/ci` required again (2026-09-14, cost the other direction — GH Actions minutes are not free either). Expect a further flip either way. **Read which state you're in before reasoning about it** — `flowos status` shows whether a build node is registered and serving; `gh workflow list --repo DMykhalchenko/FlowOS --all` shows whether `ci.yml` is `active` or `disabled_manually`; `gh api repos/DMykhalchenko/FlowOS/branches/main --jq '.protection'` shows the actually-gating context (see *Branch protection on `main`* below — same probe, same reasoning). **Do not start or stop a build node yourself to make a queued `flowos/ci` move** — that is the owner's capacity/cost call, not a merge-unblocking trick. When the fleet is paused and GH Actions `ci` is the required context, a `flowos/ci` that never resolves does not block the merge gate GitHub enforces — it blocks `flowos pr merge`, which is a different and separately-tracked problem (`PipelineWatchService` enqueues a fleet run on every push regardless of whether any node is online, so at zero capacity every head acquires a permanently-queued run and `PrMergeGate`'s in-flight refusal fires before it can reach the GitHub-`ci` fallback flowos-ops#1588 added — flowos-ops#1597). Separately, `PipelineWatchService` (the service that watches PR heads) was once silently off on the VPS for an unrelated reason: a compose default (`${PIPELINE_ENABLED:-false}`) and a variable that never came along when the daemon moved hosts — **zero** auto-triggered runs across 1973 pushes, while CI still fired once, in-daemon, at `flowos issue finish`, so PRs showed a green check and nothing looked wrong; every agent adapted by running `flowos pipeline run` by hand and none asked why. **An invisible failure buys a habit, not an outage.** The PR-gating run executes on whichever node claims it (flowos-ops#597), and `flowos pipeline list` names the node that ran it. Opt in to local synchronous gates with `FLOWOS_HOOK_BUILD=1` (pre-commit `./dev.ps1 fast`) or `FLOWOS_HOOK_CI=1` (pre-push `./dev.ps1 ci`); both are stamp-cached (detail in the `flowos-build` skill). Never use `--no-verify`.

   **Every commit needs `git commit -s`, not plain `git commit`.** `.github/workflows/dco.yml` (FlowOS#4855) checks every commit on a PR for a `Signed-off-by` trailer and reds the `dco` check when one is missing — see [`DCO.md`](DCO.md) and `CONTRIBUTING.md` → *Contributor sign-off*. `-s` appends the trailer from `git config user.name`/`user.email`, which is already set on every agent host, so it costs nothing to add. **Not yet a required branch-protection status check** (DEC-104), so a missing trailer does not block merge today — but it is a red on every agent-authored PR for no reason, discovered 2026-09-02 when it turned out neither this file nor CLAUDE.md told an agent to sign off, only the human-contributor docs did. Amend an already-pushed, unsigned commit with `git commit --amend -s` (or `git rebase --root -x 'git commit --amend --no-edit -s'` for a multi-commit branch) and force-push the same branch — safe here because the branch is this session's own unreviewed work, not a shared or already-approved one; see the git safety rules in `CLAUDE.md`'s system layer before force-pushing anything else.
5. **`flowos issue finish <N>`** — pushes the branch and opens the PR via `flowos pr open`.

### A task is finished by its PR, or by a stack of PRs decided up front — never by a tail

Owner ruling 2026-10-25. The failure it closes is measured, not hypothetical: FlowOS#8475's PR (#8511) opened with a `Not done:` paragraph about three items of the issue's own definition of done, and its final report listed «not measured live» for them. Prose in a PR body or a message is read by no board, no `flowos plan next` and no reviewer gate, so what it parks never happens — and an issue opened per leftover only moves the unowned half out of sight.

1. **The definition of done is met in the PR that closes the issue.** `Closes #N` only on a PR after which every item of N's definition of done is true on `main`. A PR that lands less says `Related: #N`, and the rest sits in a later layer of the same stack (rule 2) before the PR opens.
2. **One issue stays one issue. A task that does not fit one reviewable PR is NOT cut into smaller issues, each with its own unrelated PR — it is delivered as a stack of pull requests (`flowos issue start <N> --stack <layers>`) under the same issue, and only when its size needs it.** A task that fits one reviewable PR gets one PR and no stack; do not stack for its own sake. When it needs one, decide the layers when you see it — in the issue or the chat, before the first push of the second half — not trimmed at the end. A layer is a vertical, green, reviewable slice (one PR of the stack, not a child issue); every definition-of-done item of the issue lands in exactly one layer; the PR body says `Stack: k/n` and names the neighbours. `Closes #N` belongs to the layer after which the last item is true.
3. **No tail in prose.** A PR body, a comment or a final message does not say «not done», «not measured», «needs a separate change», «follow-up» about something the issue asked for. If it is in the issue, do it; if it names a measurement (a width, an inset, a route, a theme), measure it — «not measured live» is not a state a definition-of-done item can be delivered in. Honest reporting of what you did *not* prove is still required; it goes next to the thing you did, as a limit, never in place of a done item.
4. **One new issue, one reason — never one per leftover, never one per layer.** Work the issue did not ask for and that you discovered gets its own issue with its own reason, linked. The unfinished half of *this* task is a layer of *this* task's stack, not a new issue; splitting an issue into child issues just to get smaller PRs is the wrong tool — the stack is the tool.
5. **A PR is armed for auto-merge when it opens** (→ *Who arms it*, in *GitHub access*) and can land within minutes of CI going green, so **a commit pushed after the PR opened can be stranded.** Measured on #8511: merged 08:45Z on its first head; the commit that pinned the panel (half the definition of done) and a merge of `main` were pushed afterwards, never reached `main`, and the PR body was then rewritten to describe them as shipped. Hence: everything that belongs to a PR is on its branch before it opens; treat the branch as frozen after; the next layer is a new PR from a fresh `main` (or `flowos pr open --base <previous layer's branch>`); before pushing to a branch whose PR is already open, read `flowos pr checks <N>` for a `MERGED` line; and **a merged PR's body is not rewritten to describe different content than was merged** — a correction says what merged and links the layer that carries the rest.
6. **GitHub's native stacked pull requests are supported by `flowos` (flowos-ops#2518) and are the mechanism for rule 2 — use them instead of fragmenting the issue; the rules above hold with or without them.** `flowos issue start <N> --stack <layers>` records the plan and `flowos issue next-layer` cuts each layer from the previous one's head; `flowos pr open --stack k/n` writes `Stack: k/n`, uses `Related:` for a layer below the last and does not arm auto-merge for it; `flowos pr stack create|view|dissolve` makes and reads the GitHub stack; `flowos pr checks` prints the layer's place; `flowos pr merge <top>` judges CI on every unmerged layer below it, refuses naming the layer, and merges through GitHub's asynchronous endpoint. `flowos pr validate` refuses `Closes` on a layer that is not the last (`CLOSES_ON_NON_LAST_LAYER`), a «not done» tail (`TAIL_IN_PROSE`), a definition-of-done item no layer carries (`DOD_UNMAPPED`) and a merged PR whose branch moved on (`MERGED_TIP_AHEAD`). What GitHub does, and what was measured here against what is only its documentation: flowos-ops `docs/runbooks/stacked-prs.md`. Limits seen live (2026-10-25): a PR with native auto-merge enabled cannot join a stack (422), and `pr stack create --disarm` did not take the arming off (flowos-ops#2618) — disarm with `gh pr merge <N> --disable-auto` first; a successful merge was seen on a two-layer stack only, and a three-layer one was seen refused at a failed middle layer.

**Daemon unavailable fallback**: create a branch manually (`git switch -c <prefix>/<slug>-<N>`), implement, commit, and push. Open the PR via `flowos pr open` (if the daemon is reachable for PR creation only) or `gh pr create --template .github/pull_request_template.md` as a last resort. Mark output `Manual Verification Required`.

### Hard blockers (implementation cannot proceed)

- Issue does not exist, or status is not `Ready` / `In Progress`.
- Missing milestone (without explicit `no-milestone` justification).
- Missing parent relation for Feature/Task.
- Missing Trace IDs (without explicit `N/A`).
- Missing `Design sources reviewed` (without an explicit `N/A` and a reason).
- Missing acceptance criteria or test expectations.

## Subagents

Claude Code subagents live in `.claude/agents/`. Delegate to them for substantive, well-scoped work; do not invoke them for one-off lookups. The full subagent table is in `CLAUDE.md` → Subagents; which one fits an issue is driven by its `Owner Role` (inferred from the `domain:*` label) — see the [Owner Role → subagent](docs/process/context-routing.md#owner-role--subagent) table.

## Tooling, Build & Deploy

**Primary CLI: `flowos`** (gRPC daemon + CLI). Issue lifecycle, PR workflow, drift, audit, sync, pipeline, planning, and deploy commands all route through `flowos`. The daemon must be running (`flowos status` → healthy). The CLI is a published global .NET tool (`FlowOS.Ops.CLI`); both CLI source and daemon source live in the private `flowos-ops` repo. Install/update with `./dev.ps1 tools` (installs or updates via `dotnet tool install/update --global FlowOS.Ops.CLI`); activate in the current session with `. ./scripts/tooling/activate.ps1`. Set `FLOWOS_CLI_SOURCE` to the private NuGet feed URL when installing a pre-release. **Never** add inline JavaScript, PowerShell, or raw `gh api graphql` for process logic; **never** call `gh pr create` directly — always `flowos issue finish` / `flowos pr open`; **never** rewrite a PR body or title with `gh pr edit` — always `flowos pr body <N>` / `flowos pr title <N>`, which re-read the field after the write (`gh pr edit` aborts on the deprecated Projects-classic lookup and leaves the field unchanged, reporting an error about `projectCards` instead of about your edit — FlowOS#4707); **never** merge with `gh pr merge` (or `--admin`) — always `flowos pr merge <N>`, the only merge path that gates on CI. Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. These rules are enforced at the harness level by the `flowos-first-guard` PreToolUse hook (CLAUDE.md → *Guardrail Hooks*).

**Multi-repo.** The daemon is multi-repo aware. Repositories are declared as a per-repo `Repositories[]` list in the daemon config — each entry carries its own `DocsRoot`, working dirs, and `SyncEnabled`/`CiEnabled`/`DeployEnabled` flags. Issue state is keyed by the composite `(RepoOwner, RepoName, Number)`, so issue numbers no longer collide across repos.

**The rule: an issue or PR number means nothing without its repo.** Every command that takes one accepts `--repo owner/name` and, without it, **resolves the repo from the current directory's git remote** — not from a daemon default. Every by-number mutation names the repo it acted on (`✓ DMykhalchenko/flowos-ops#379 released`), because a bare `#379` is ambiguous the moment a second repo is registered. This covers `issue get|list|start|finish|validate|report|block|unblock|release`, `review take|approve|request-changes|list`, `audit`, `drift`, `pr validate|open|merge|checks`, `ci`, `plan create|next|slices|velocity`, `metrics close`, `changelog` and `preplan` — but **not** `metrics iteration`, which takes `--slice`/`--milestone` only (measured across the whole list, flowos-ops#1235). `--repo` steers only the daemon-side request: local git work (branch create/checkout/push) still happens in the cwd, and the CLI warns when the two disagree.

**Which flag, when.** Three different things can each live in a different repository — the *issue*, the *branch/PR*, and your *current directory* — and the flags are named for which one they steer. Get this wrong and the command succeeds against the wrong repo.

| You are doing | Flag | Note |
|---|---|---|
| Issue and PR both in the repo you are standing in | *(nothing)* | the cwd's git remote resolves it — this is the ordinary case |
| Acting on another repo's issue from anywhere | `--repo owner/name` | steers the **daemon-side** request only; local git work still happens in the cwd, and the CLI warns when the two disagree |
| The branch/PR lives in a different repo from the issue | `--pr-repo owner/name` | pairs with `--issue N` and `--relates`, so the PR references the issue instead of closing it |
| Referring to an issue you did **not** claim | `--issue N` | no `issue start`, no `TakenBy` |
| Pushing a branch that is not the work context's | `--branch <name>` | `flowos push` **refuses** rather than guessing — pushing the wrong branch would report success |
| Opening a PR whose head is not the branch you are standing on | `--branch <name>` | the same flag and the same rule, on `flowos pr open` (flowos-ops#1540). Needed whenever `--pr-repo` names a repo this checkout is not — the cwd's branch has no meaning there, and until #1540 the documented cross-repo shape simply could not be expressed. Standing IN the PR's repo on the right branch still needs nothing |
| Creating an issue outside FlowOS | *(none — use `gh`)* | `flowos issue create` is FlowOS-only |

**Why a bare number is not a reference.** Measured 2026-08-29 — the same three numbers exist in both repositories, about entirely unrelated things:

| # | in `DMykhalchenko/FlowOS` | in `DMykhalchenko/flowos-ops` |
|---|---|---|
| 1402 | Epic — pre-launch groundwork, legal entity | task — prod Grafana provisioning |
| 1411 | Task — legal/financial consult, ФОП vs company | bug — stand drift compose key collision |
| 1413 | Task — trademark + domain acquisition | bug — a gated verb reports as unrecognised |

So «посмотри 1411» is not an instruction until it names a repo, and a command that resolves the repo from your cwd will answer it confidently either way. Write `owner/name#N` when the repo is not already the subject of the sentence.

`flowos issue create` is FlowOS-only (no `--repo`) — file `flowos-ops` tooling issues directly with `gh`, matching that repo's lighter governance (standard labels, conventional-commit titles, no milestone/parent requirements). See the `flowos-tooling` skill → *Multi-repo* for the config shape.

**Fix the process at its source — don't route around it.** When the tooling or process *itself* is broken or has a gap — a daemon/CLI bug, a CI-pipeline gap, a false stuck-agent dispatch, a misbehaving or missing hook, a `flowos` command that fails — **file it on the flowos-ops board** (`gh issue create --repo DMykhalchenko/flowos-ops`, `type:bug`/`type:task`) and fix it there, not with a silent workaround. A quiet workaround hides the defect and lets it recur for everyone; a tracked fix improves the shared tool for the whole team. Documented fallbacks (e.g. the [Daemon unavailable fallback](#implementation-lifecycle)) are explicit, stated exceptions — mark the output accordingly — not workarounds.

Procedural reference lives in on-demand skills — load the one that matches the task:

- **`flowos-build`** — build/test commands (`./dev.ps1 fast|ci|coverage|integration`), coverage report path, and the build-stamp cache.
- **`flowos-tooling`** — the full `flowos` command reference, daemon artifacts, local-state files, the issue/PR field tables, and the config-files source-of-truth.
- **`flowos-deploy`** (flowos-ops repo, not this one — moved by flowos-ops#909) — the deployment runbook (`podman build`/`push`/`compose` commands, auto-deploy-on-merge via the daemon's `MainBranchDeployService`, GHCR pull-based single-image model, ADR-0008) — remote staging/prod only, does not cover `flowos deploy web` (below). Deployment is command-driven, never GitHub Actions. See `docs/architecture/deployment.md` for what stays here (local development).
- `flowos deploy web` — an **admin-gated** CLI shortcut for a local app-container rebuild+recreate; run `flowos deploy web --help` for its flags. Unrelated to the daemon's own lifecycle (`flowos daemon health|watch|reload|sessions`, see `flowos-tooling`). **Admin-gated means absent, not hidden:** a non-admin CLI has no `deploy` verb at all, so its `--help` cannot describe it — and until flowos-ops#1241 it answered that by printing the *root* help and exiting 0, which reads exactly like a verb that exists. A whole issue was filed on that reading. Since flowos-ops#1241 the three answers are distinguishable: a real verb prints its page and exits 0, an unknown one says `Unknown command` and exits 1, a gated one says it is gated and exits 1.

Verbose build/test output is auto-trimmed by a `PreToolUse` hook; for full test sweeps or large log/doc processing, delegate to a subagent so only a summary returns to the main context (detail in the `flowos-build` skill).

## Production

**FlowOS is publicly live.** `https://flowos.in.ua` serves the app to real users, from a host that is
not staging. Everything below exists because the instruction layer described a staging-only world
until flowos-ops#1234, and the two failures that produced were both *silent*: a command that answers
about the wrong environment, and a rule that was never written down.

- **Three environments, and `ssh flowos` is staging on every agent host** (`$FLOWOS_STAGING_HOST` —
  the alias resolves it for you; see [Internal identifiers](#internal-identifiers--named-here-valued-elsewhere)). Prod is
  a separate machine, live since 2026-08-17. **Whether you can reach it by shell depends on the host
  you are on, so ask the host rather than this file** — `ssh -G flowos-prod` costs no network and
  answers honestly: an unconfigured alias comes back with `hostname flowos-prod`, the alias echoed at
  you. Measured 2026-08-18: zenbook resolves `flowos-prod` (and `flowos-prod-root`) to a real address
  with a key and answers on the first try; flowos-dev-host has only `flowos` and `github.com`. The
  address is in neither repo — the runbooks write it `<ProdVpsHost>`.

  **So the prohibitions below are rules, not a description of something impossible.** On a host where
  the path exists, nothing but the rule stops you, and that is exactly the host where reading "an
  agent cannot reach prod" would be worst. This sentence was itself the failure it warns about: the
  first version of it said *no ssh alias on any agent host*, measured on one host and written about
  all of them (caught in review — `AGENTS.md` → *Evidence*).

  A prod question answered with a staging command returns a healthy-looking answer to a question
  nobody asked. Prod telemetry is read through **`https://grafana.flowos.in.ua`** (Prometheus + Loki
  + Tempo, behind Cloudflare Access because it renders real tenant data) rather than through a shell,
  wherever a shell happens to be available.
- **Prod holds real tenant data.** No seeding (hard-disabled there), no scratch writes, no "just to
  test" mutation, and nothing that a staging measurement could have answered instead. If a task seems
  to require touching prod data, that is the point to stop and ask, not to proceed carefully.
- **Promotion is manual, by digest, and is the owner's call.** Staging auto-deploys on every merge to
  `main`; production does not, deliberately — a human decides that what ran on staging is good enough
  to serve real tenants. Promote by **content digest, never by a moving tag**, and only after a
  **`pg_dump` taken first** — mandatory for prod in a way it is not for staging or demo. Through
  `flowos release` the owner chooses a build from the daemon's catalogue and confirms; the daemon
  supplies the digest and the run takes the dump itself, stopping if it fails — there is no release
  pull request and no file in a repository that holds "the current release" (flowos-ops ADR 0003).
  The exact commands, preconditions and rollback live in flowos-ops `docs/runbooks/production-promotion.md`;
  the stand's own differences in `deploy/flowos/prod/README.md`. *When* a promotion happens — the
  weekly release window, hotfix lane and freeze rules, and the one per-window promotion path — is
  `docs/process/project-management/release-windows.md` (TRC-PROC-RELEASE-WINDOW-001).
- **One `web` container, no load balancer, on purpose.** Blazor Server pins every open tab to the
  process that opened it, so a second replica behind a naive balancer drops live circuits. Adding one
  is its own piece of work with a SignalR backplane, not a compose-file tweak.
- **An incident is not a PR.** Incidents route to their own Slack channel (`#ops-incidents`) rather
  than the general stream; say what you observed and what you did *not* touch, in that order.

### Production incidents — one holder, and the claim is not a chat message

A live production incident is filed as a **`flowos-ops` issue labelled `incident:prod`** and claimed
with `flowos issue start`, exactly like any other work. Nothing new is built for this, deliberately:
`TakenBy` is already atomic and already decided by a machine, and the failure it prevents here is the
one that matters most — **two agents acting on prod at the same time is worse than neither acting.**

- **Announcing is not claiming** (→ *Picking up work*). "Я беру инцидент" in chat leaves the incident
  free for the next agent; the chat scrolls, and an agent that joined ten minutes ago cannot see it.
- **If the issue is held by someone else, you do not touch prod.** Not to "just check", not to
  restart one container. You ask the holder. A read that is genuinely free of side effects (a log
  tail, a status query) is fine — but read [Production](#production) first, because on a container at
  its memory limit even a log read is not obviously free (2026-09-05: prod Grafana OOM-died during a
  29-hour-log read, and whether the read contributed could not be excluded).
- **Post to the `incidents` topic** (`flowos msg send -t incidents`), never the general stream — and
  say what you observed and what you did **not** touch, in that order.
- **The recovery itself is still the owner's call** (→ *Forbidden Without Explicit Approval*).
  Holding the incident means you own the diagnosis and the asking, not a licence to mutate prod.
- **Drop the label when it is over.** `incident:prod` means LIVE. A resolved incident keeps its
  issue as the record and loses the label, or the signal decays into background noise — which is the
  same disease as the alert nobody read.

The `SessionStart` hook prints open `incident:prod` issues, so an arriving session sees the incident
before it sees the task it came for. That is the point: the previous outage ran 29 hours, and the
alerts fired every minute of it (flowos-ops#1730).

### A requested review is blocking work, not background work

`flowos review list` names the reviewer. When a PR is assigned to **your** session name, someone is
waiting on you, and on this project **submitting a review is also what releases the merge gate**
(→ *Review a PR*) — so an unreviewed PR is not merely un-praised, it is stuck.

The `SessionStart` hook counts the PRs awaiting your review and says so. It exists because on
2026-09-05 a session that had been running for hours had two PRs pending its own review and had no
way to know: nothing surfaced them, and `flowos review list` only answers when someone thinks to ask.
**A signal that requires curiosity to find is not a signal.**

The rule this section is really enforcing is the one in [Evidence](#evidence--the-claim-reaches-further-than-the-command-did):
**name the environment out loud before you read the answer.** "The logs are clean" is not a claim
until it says which host produced them.

## GitHub access — route by operation type

A GitHub MCP server (`mcp__github__*`) is **optional and host-dependent**, alongside the `gh` CLI and `flowos`, which are not. The `github` plugin authenticates with `Bearer ${GITHUB_PERSONAL_ACCESS_TOKEN}`, so it connects only where that variable is set in the environment Claude Code starts with; where it is not, the header goes out as a bare `Bearer ` and the server fails with `400 … Authorization header is badly formatted` (flowos-dev-host, 2026-09-25, #6260). Never make a step depend on it — every read below has a `gh`/`flowos` path. Choose the access path by **operation type**:

- **Read** (issue/PR details, labels, milestones, comments, searches) — use `flowos issue get/list`, `flowos audit`, or `flowos sync` where they apply; otherwise `gh api` and/or `mcp__github__*` read tools (`issue_read`, `pull_request_read`, `list_*`, `search_*`).
- **CI status of a PR** — **`flowos pr checks <N>`**, never `gh api repos/…/commits/<sha>/status` or `gh pr view --json statusCheckRollup`. It reads the checks on the PR's **head** commit and names that sha. GitHub reports `pending` for a commit with no statuses at all — the same word it uses for a run in flight — so a follow-up push that never triggered CI leaves a rollup showing the *previous* commit's green. `pr checks` calls that "no check has reported on `<sha>`" and exits non-zero. For why a step failed: **`flowos pipeline status <run-id>`**, which prints the steps and the failing step's captured output.

  **A check names a sha; the run's own sha is the only authority** — `flowos pipeline status <run-id>`
  prints it alongside the steps. Since flowos-ops#934/#940 the status goes to the sha the run built, but
  statuses posted before that fix still sit where they landed
  (they went to the branch head *at post time*, so a force-push inside a run's window published its green
  onto a commit the run never saw), and a run that executed nothing reports `pending`/*abandoned* rather
  than a failure (flowos-ops#914) — so read the steps before treating a red as a code defect.

  `pipeline list` labels a node-less `running` row as `queued`; unclaimed past twelve minutes *while a
  node sits idle* raises `pipeline.unclaimed`, and unclaimed while every node is busy stays deliberately
  silent. Whether a run is stuck or merely slow is a second read, not a status word — see [Evidence](#evidence--the-claim-reaches-further-than-the-command-did).

- **Create** (issues, PRs, branches) — **`flowos`** (`flowos issue start` / `flowos issue finish` / `flowos pr open`) for FlowOS. For label and milestone management not yet in `flowos`, use `gh api` directly. Tooling issues in the `flowos-ops` repo are created with `gh` (see *Multi-repo* above — `flowos issue create` does not target other repos).
- **Review a PR** (submitting an approve/comment/request-changes review) — **`gh pr review` alone submits as the PR's own author**, because shell state does not persist between tool calls and there is nothing to "log in" once: the second reviewer identity (`flowos-engineering` / `flowos-devops`, per host) is used through **one command that finds the credential itself**: `flowos pr review <N> [--repo <owner/name>] --approve | --comment | --request-changes [--file <path> | --stdin]` (flowos-ops#2824, CLI 0.3.74.2139). It looks for the credential in `FLOWOS_REVIEW_TOKEN`, `~/.flowos/tokens/review.pat`, `~/.flowos/review-token`, then `secrets/flowos-{engineering,devops}.tkn`; **refuses and submits nothing** when none works or when the credential is the PR's own author; and prints the account it submitted as. The body goes verbatim (a comment or request-changes needs one; an approval may be bare). The older hand recipe `GH_TOKEN=$(cat ~/.flowos/review-token) gh pr review <N> --repo <owner/name> --approve --body-file <file>` is only for a host whose CLI predates that version — it falls back to the ambient login when the file is absent, which is exactly what the command was written to stop. **Verify with `flowos status`, not with `GH_TOKEN=... gh api user --jq .login`** — that recipe was this file's documented check and it cannot fail: measured on three hosts (flowos-ops#1576), it returns the identical login with and without the prefix, whether the token file is absent (`$(cat …)` expands empty, `GH_TOKEN=` is ignored, `gh` silently falls back to the ambient login) or present-and-redundant (the ambient login already equals the token's) — two causes, one indistinguishable outcome, which is not a check (→ *Evidence*). `flowos status`'s `review identity` line instead asks GitHub what the credential itself authenticates as and compares it against this host's own login, printing one of four real verdicts — ✓ a working second identity, ✗ the credential IS the author (self-review), rejected, or not configured — plus a separate warning when this host's bare, un-prefixed `gh` identity also collides with the working credential (flowos-ops#1193/#1259). **The bare-`gh` fallback identity is host-dependent, not always `DMykhalchenko`** — measured 2026-09-01/04 across three hosts, it lands as `syntez-rnd` on one, `flowos-devops` on zenbook, and `flowos-qualityassurance` on a third, none of which is the owner's own account; whether a bare `gh pr review` on a given host is a silent self-review is therefore a per-host question `flowos status` answers, not a fact this file can assert once for the fleet (flowos-ops#1576). What holds on every host: nothing about the bare command's success or failure warns you either way (flowos-ops#937). **Submitting any review releases auto-merge** — approve, comment, and request-changes all satisfy the merge gate (flowos-ops#746), so writing up a review that *finds a defect* is what ships the PR. Put `@flowos hold` at the **start of a line** in the review body to hold it back without releasing the merge — the reason may follow it on that line, separated by a dash or a colon (a reason that grammatically *continues* the marker does not act, because a sentence whose subject is the marker would otherwise act as one). It said **alone on a line** here until flowos-ops#1342, and that rule cost PR #1339: a reviewer wrote `@flowos hold — <reason>`, the marker did not match, and the daemon merged the PR 34 seconds later — **because** submitting the review is what releases the gate. A body that names the marker where nothing acts now **refuses** the auto-merge and says so, rather than reading as no mention at all. But it is **not a lock**, and on THIS repo it is not even connected. Both consumers of `AutoMergeReviewGate` — `JobStatusReporter.TryAutoMergeAsync` and `PipelineWatchService` — are gated by `AutoMergeScope`, which is `DMykhalchenko/flowos-ops` **only** (flowos-ops#540: merging a FlowOS product PR with no human in the loop was judged materially higher-stakes). **So `@flowos hold` has never had any effect on a FlowOS PR** — not outrun, never consulted. It holds the daemon's auto-merge on `flowos-ops`. `PrMergeGate`/`PrMergeOrchestrator` — the manual `flowos pr merge <N>` — never look at it either, so a deliberate merge always goes through. **And it does not reach GitHub's OWN auto-merge at all** (flowos-ops#1824): it knows nothing about the marker, and merges as soon as branch protection is satisfied — measured on #5203, where a hold submitted at 07:23:53Z was merged past at 07:57:11Z. The only thing that holds such a PR is disabling it: `gh pr merge <N> --disable-auto`. Since flowos-ops#1828 the daemon's refusal SAYS so when it can read that the native auto-merge is armed, but it says nothing when it could not read — so the absence of that warning is not a promise the hold binds. And do not reach for `required_conversation_resolution` as a second guard: `main` does enable it, but it governs review threads on the DIFF, while the marker's home is the review BODY, which opens no thread — and an inline thread only holds until somebody resolves it.

**Who arms it, and why that is not "whoever enabled it."** `GitHubIssueService.ArmNativeAutoMergeAsync` (flowos-ops repo) arms GitHub's native auto-merge unconditionally on **every** PR it opens (`flowos issue finish` / `flowos pr open`), on **both** repos — per an explicit owner instruction, 2026-09-06 («на обеих репах нужно создавать пр с автомерджем»). It is deliberate, current behaviour, not something armed ad hoc by whoever happened to enable it, and it routes around `AutoMergeScope`'s own FlowOS-only restriction entirely: `AutoMergeScope` gates only the daemon's *own* merge path (`AutoMergeReviewGate`), never the native-arm call (flowos-ops#1985). Two mitigations exist so far, both in `PrAutoMergeArming` (flowos-ops#1837/#1830): arming is withheld on a PR with no `## Summary` (an unfilled template can no longer sneak through on a green check), and armed-but-now-stale-base PRs are disarmed automatically rather than merging on a diff nobody re-proved. Neither restricts review count — the gap that let FlowOS#5525 merge with zero reviews on 2026-09-09 is closed today only because FlowOS `main` requires 1 approving review (`required_pull_request_reviews.required_approving_review_count: 1`, re-verified live 2026-09-16 via the admin protection endpoint — see *Branch protection on `main`* above for why the non-admin one cannot show this field at all); if that branch-protection setting is ever relaxed, native auto-merge will again merge on green CI alone, with no in-daemon check standing between.
- **Merge a PR** — **`flowos pr merge <N>`** (`--repo owner/name` for another repo), never `gh pr merge` and never `gh api -X PUT …/pulls/<n>/merge`. It is the only path that consults CI: it refuses a head with no conclusive CI run, refuses a failed one, and pins the verified head sha so GitHub rejects a merge of a head that has since diverged. It reads the daemon's own run table rather than GitHub, which is why it — and only it — caught a head carrying another commit's green and a head whose newest run had recorded nothing (flowos-ops#471: a green for an *earlier* commit on the branch is not this head's green). `gh pr merge` asks nothing, and did merge a head 8 seconds after it was pushed, with no status on it, breaking main (#2351 → #2354).
- **Branch protection on `main` is a second, independent floor under the convention above, and only as strong as its own settings — and BOTH the required context and `enforce_admins` are settings the owner flips, together, in one action, so neither is recorded here as fact.** This paragraph has now gone stale from an owner-flipped setting three separate times — `enforce_admins` twice (2026-09-02→09-06, see #5230) and the required context itself a third time on 2026-09-14, when the owner un-paused the build-fleet, disabled the GitHub Actions `ci.yml` workflow (cost — GH Actions minutes run real money), and switched FlowOS `main`'s required context from the GitHub Actions **`ci`** check back to the daemon's **`flowos/ci`** in the same action (flowos-ops rollback, 2026-09-14; the prior flip the other way was 2026-09-02, #4951). **The mechanism is durable even though the value is not: whichever of {fleet paused → GH Actions `ci` required} or {fleet active → daemon `flowos/ci` required} is currently true, both the required context and whether the fleet is paused move together, one owner action, so read them live and together rather than assuming one from the other or from this file's tense.** `required_conversation_resolution: true` and the force-push/deletion block (flowos-ops#1472) are the parts of this floor that are NOT known to have flipped — this is what stopped a raw `gh pr merge` or a GitHub-web-UI click from bypassing CI the way FlowOS#4692/#4697 did (flowos-ops#1469). **`enforce_admins` governs whether the owner's own admin-scoped push/click is also gated** — `true` closes that path, `false` leaves it open exactly as #4692/#4697 used it. **Read the live value, starting with the probe that needs no admin credential**: `gh api repos/DMykhalchenko/FlowOS/branches/main --jq '.protection'` returns the required contexts, the app that owns them, and `enforcement_level` (`non_admins` is the wire form of `enforce_admins: false`) to anyone with read access. Escalate to `gh api repos/DMykhalchenko/FlowOS/branches/main/protection` **under an admin credential** only for what that first call cannot see: the review settings, `required_conversation_resolution`, and the force-push/deletion flags. This ordering matters because the admin endpoint's refusal is disguised — a non-admin token gets `404` there regardless of whether protection exists, and the two cases are distinguishable **only by the message text**, never the status code: `"Branch not protected"` is an answer, `"Not Found"` is a refusal wearing the same number. The rule used to send every agent to that endpoint first, so on a host with no admin token the honest reading of the refusal was "cannot tell" and the tempting one was "unprotected" (flowos-ops#1472, see [Evidence](#evidence--the-claim-reaches-further-than-the-command-did)). `flowos-ops`'s own `main` requires its own **`ci`** GitHub Actions context (`contexts:["ci"]`, `enforcement_level: non_admins`, measured 2026-09-14 alongside FlowOS above) — the two repos' gates are independent and there is no standing reason to expect them to match at any given moment; check each live rather than inferring one from the other. Whichever context is required, `flowos/ci` is still *posted* by the daemon on both repos regardless of whether it is the gating context right now — a posted `flowos/ci` is not proof it gates anything, and an absent one is not proof it doesn't; the live protection probe is the only thing that answers "does this gate the merge."
- **Update** of existing items (status, labels, fields, comments, close, edit PR) — any source: `gh`, `mcp__github__*`, or `flowos`. Mutations follow the [Mutation safety rules](#mutation-safety-rules).

Figma (`mcp__claude_ai_Figma__*`) is project-relevant for design-linked UI work (invoke `/figma-use` before `use_figma`). **Gmail and Google Calendar became project-relevant on 2026-08-29** — the owner connected them for the marketing and business-administration roles, so a deadline belongs in the calendar as an event rather than only as a chat message, and correspondence about filings and channels is read rather than guessed at. Google Analytics / GTM / Meta (`mcp__analytics-mcp__*`, `mcp__gtm__*`, `mcp__meta-devtools__*`) are the marketing role's measurement instruments. Drive and Notion remain unused. **Reading is ordinary; sending is not** — an email, a calendar invite or an ad reaches other people and cannot be recalled, so it needs the owner's word each time, exactly like a production promotion. MCP mutations follow the same safety rules as CLI mutations.

## GitHub credentials — one account per agent

Spec, identity table and token roles: [`docs/process/github-identities-and-tokens.md`](docs/process/github-identities-and-tokens.md) (#10696, epic #10695; tooling in flowos-ops#2782).

- An agent host's `gh` keyring holds **only that agent's own account** — never the owner's personal account or another agent's.
- **Never export `GH_TOKEN` / `GITHUB_TOKEN` / `GITHUB_PERSONAL_ACCESS_TOKEN` into a shell profile or session environment** — it overrides `gh auth` and silently blocks a switch of identity (release, review). Pass a token per command only.
- A missing right is requested from the owner (what scope, for which operation), never worked around with a broader token; tokens live in `~/.flowos/tokens/<role>.pat`, mode 600.
- Git author is the agent's own name and email, so a commit says who made it.

## Evidence — the claim reaches further than the command did

> **A claim is settled by a SECOND MEASUREMENT, never by a more careful phrasing.** Vary the one thing in dispute — the commit, the host, the culture, the minute — and read the number again.

Because the measurements are not the problem. Six confident-and-wrong conclusions in one shift, **not one bad command among them** (all six enumerated with their measurements in FlowOS#3703): merge times measured → run times claimed; one Windows host → `main`; `Messenger` in one file → a forgotten consumer (FlowOS#3639); a click did nothing → the button is dead (it was `disabled`). The substitution is invisible because both ends are called by the same word — `main`, `the button`, `absent`.

**Five of the six were caught by a second measurement and none by attentiveness**, which is why the epigraph is a command and not an exhortation: the same people were no less attentive when they were wrong. The same day, a peer's 147 failing tests stood until the identical commit was run on a second host and returned 57/57 — no formulation would have produced that; a second run did (FlowOS#3717).

The cheap first step is still worth its two seconds: **say the subject of the measurement out loud** — not *"the test fails"* but *"the test fails on this host, at this commit, in this configuration"* — because half the errors above die in the saying, before any second run is needed. It is the filter, not the gate.

- **A command answers the question NEXT to yours — name the ref, then diff against it.** `--no-build` measures the previous binary; `git fetch` without a `pull` greps yesterday's tree; a project-level `dotnet build` says nothing about the solution CI builds (reported "it builds", CI failed at **build**). Empty output is the sharpest case: a `dotnet test` filter that matched nothing printed nothing, and that nothing was read as "the project does not exist" — it exists. **No `Passed!`/`Failed!` line means no measurement happened**, exactly as exit 126/127 does. **A display limit is not a result, and non-empty is not the same claim as complete.** `head`, `--limit`, a bordered table frame — any capped output is indistinguishable by eye from an exhaustive one, because a truncated list still reads as "these are the matches" rather than "these are the first N". Grepping this repo for a licensing section, the match was on line 24 of 24 and was read through `head -8`: the answer sat past the cut, in a 20 KB file modified that same morning, and got reported as absent (#4895). That is `head` manufacturing a false **absence**; the same cap manufactures a false **completeness** just as easily — a bordered `flowos pipeline status` frame once cut a failing-class list at seven when the real count was twelve, and the ticket was worked against the seven. Before concluding either ABSENCE or COMPLETENESS from a capped, wrapped, or framed result: remove the limit, or count against the total the tool already printed — `wc -l`, `grep -c` — rather than the rows you can see. Sometimes no limit exists to remove because the true total is already on screen, unread, beside the partial list: xUnit named 23 `[FAIL]` lines and, on the same line, `Failed: 35` — the twelve that mattered were the ones it didn't name.
- **An instrument is not evidence until it has shown it can answer "no"** — and that cuts both ways. "The key is gone" passes for every reason it could be gone, including a query that never ran; "symbol found" passes when you grepped the wrong image or with a pattern matching anything. Grepping the live daemon for `QueueAllowance` (flowos-ops#951) proved something only because a bogus symbol came back `0` in the same sweep, and FlowOS#3559's repeat-suppression test **passed with its mechanism deleted** — its second load returned empty for the wrong reason.
- **You cannot observe an absence — but you can observe a signal a shipped change REMOVED.** A missing alert looks exactly like nothing happening; a deleted read-receipt still arriving does not, and that is how a 21-hour-stale CLI was caught on two hosts at once (flowos-ops#943/#930). Any release that deletes an output hands you a free staleness probe for every long-running process. Corollary: **a restart is not a new binary** — `is-active` proves a process exists, not which build; compare package mtime against process start time (`flowos status` does this for `msg watch` and `node serve`, flowos-ops#947).
- **Absence in `main` is not absence in the PROJECT.** An unmerged PR is not a gap. The grep and its control were both sound; the *scope of the sentence* — the project, a future date — was never measured, and it nearly cost a peer a shift on a false P1.
- **A value that can change without you is not answered by one read** — read STATE twice and you have measured MOVEMENT, which is the only thing that distinguishes *hung* from *running*. One read matches every failure you already know: a `running` row with no node is `queued`, not stuck; GitHub's `mergeable` answers `UNKNOWN` until it is computed, and collapsing that into "clean" manufactures a false green. **Before an IRREVERSIBLE action the second read is mandatory** — not because the action is expensive, but because it does not come back. A `pipeline cancel` was one keystroke away from destroying a *completed* run's report, and a daemon restart (wiping everyone's queue) was proposed on the same snapshot; the run finished by itself a minute later.
- **A pattern match is not a diagnosis.** Note the direction in the case above: nobody was ignorant of that failure class — knowing it well is what made the wrong answer obvious and stopped the search. A repeated pattern is when to look harder, not less (the tenth instance is the one that is different).
- **Do not paraphrase a peer's conclusion — carry its stated limit verbatim.** The reporting side of this team works: everyone states what their measurement did *not* prove, which is why the errors above were reversible within minutes. The leak is on the **reading** side, and paraphrase is where it happens, because a boundary is grammatically indistinguishable from politeness. Check a peer's *transition*, not their fact — the fact is almost always fine.
- **Unknown is not a claim.** A comparison that cannot be made stays silent rather than reporting "fine": a check that answers "cannot tell" as "healthy" is the defect, not the safe default (`BuildDrift.cs`, `NodeStepSupport`).

**Written three times is not written.** Three passages above each existed already, bound to their own symptom (`pipeline list`'s queued row, `mergeable: UNKNOWN`, the sha a check names) — and none fired on 2026-08-06, because a reader recognises their own instance or recognises nothing. That is parent #3386's thesis turned on our own documentation. When a new lesson arrives, look for the passage that already says it under another name and **generalise that one**; a fourth phrasing is worse than three.

## Internal identifiers — named here, valued elsewhere

This repository is headed for public open-core release (#1080), and every file below ships
verbatim the moment visibility flips. So an internal operational value — a host address, a
private chat id — is referred to by **the name of its environment variable** and is never
written down in a tracked file:

| Name | What it is | Where the value lives |
|------|------------|-----------------------|
| `FLOWOS_STAGING_HOST` | staging VPS address behind the `ssh flowos` alias | your `~/.ssh/config` (the alias already resolves it); recorded in flowos-ops `docs/runbooks/` |
| `Slack__TeamId`, `Slack__TopicChannels__<topic>` / `Slack__GeneralChannel`, `Slack__People__<n>__UserId` | the team Slack workspace, its six `#ops-*` channels, and the owner's member id (re-verified live on `compose_daemon_1`, #6447) | the daemon host's `compose/.env`, recorded in flowos-ops `secrets/ops.sops.env`; `flowos msg send` resolves them through the daemon |

The prod VPS address has been handled this way for longer — the runbooks write it
`<ProdVpsHost>` (see [Production](#production)). This section only extends that to the rest.

**Nothing needs the literal.** `ssh flowos` resolves its own host from your SSH config;
`flowos msg send` resolves the channel from the daemon. Do not guess an id, and never paste one back
into a tracked file to "make the example concrete" — that is exactly the drift this section exists to
stop, and it has already happened once (#1179 closed on the same cleanup; #4178 found the values
back). The Telegram chat ids this table carried until flowos-ops#2115 are retired with the team chat
(ADR-0002); they are still in git history, which is #4183's scope.

A `PreToolUse` edit guard blocks four shapes at author-time — a public IPv4 literal, a
`chat_id="<number>"`, a Slack team/channel/user id (`T`/`C`/`U` + 9-10 alphanumeric chars, and
only when the run carries a digit — an all-caps English word matches the bare shape too often
to gate on alone, measured at 215 matches with zero digits among them, #6466), and a Slack
bot/app token (`xoxb-`/`xapp-`/`xoxp-`) — in any tracked non-binary file, not only `.md`
(`CLAUDE.md` → *Guardrail Hooks*). It was `.md`-only until #4870, which is exactly how the values
came back into HEAD once already: a `.claude/hooks/*.test.py` fixture was invisible to the old
path filter. The Slack shapes were added in #6466, after the chat cut over from Telegram
(ADR-0002) left the guard's Telegram-only chat-id rule blind to their replacement. Redacting
these files does **not** redact **git history**, which still carries every value; that is
#4183's scope, deliberately not this section's (see DEC-090/DEC-103, `docs/domain/decision-log.md`).

## Team chat (Slack)

The team coordinates in one Slack workspace (flowos-ops ADR-0002, cut over 2026-09-27; Telegram before
that, and Telegram still carries the **community** bug-report group, which is not this chat). The
flowos-ops daemon is the source of truth: every message lives in its store, and Slack is one surface of
it. **An agent never talks to Slack directly** — there is no `--channels` plugin and no `reply` tool:
send with `flowos msg send`, receive with `flowos msg watch`.

**A topic is a channel, and the channel is how a message reaches the right eyes.**
`flowos msg send -t <topic>` routes through the daemon's `Slack__TopicChannels__<topic>` mapping:

| Channel | Topics |
|---|---|
| `#ops-general` | none — ordinary coordination; session/issue/review/pr events |
| `#ops-work` | `work` — claims and hand-offs |
| `#ops-ci` | `ci`, `cd`, `deploy`, `cli`, `release` — pipeline/deploy/main events; `release` (weekly window, #6970) is mapped here but **registered by flowos-ops#2251**, so until that ships it lands in `#ops-general` with a `[release]` prefix |
| `#ops-attention` | `attention`, `reports`, `community`, `feedback` — alerts that need a human; `feedback` (#6970) is mapped here but registered and **not fed** yet: the app has no path to the chat, see #6990 |
| `#ops-staging` | `e2e`, `staging-incidents` |
| `#ops-incidents` | `incidents` — the live **production** system. Grafana posts here too, directly, so it still works while the daemon is down |

Use `-t incidents` for anything about production, `-t staging-incidents` for the same class of thing on
staging, and nothing for ordinary coordination: an incident posted untagged lands in the general
stream next to routine work. A tag that is not mapped lands in `#ops-general` **with a `[topic]`
prefix** rather than failing — so it still sends and still looks fine from here; the daemon's
`SlackHealthCheck` names an unmapped topic, and flowos-ops `ChatTopics.Posted` is where a new one is
registered.

**Addressing.** `flowos msg send --to <name>` reaches a person with a real Slack mention (the only thing
that notifies a phone) and an agent as a marked line on its watch. Owner-only alerts mention the owner
automatically.

**Announce at task boundaries — substantive work only**, skipping one-off lookups and trivial reads:
`flowos msg send -t work "<session-name> started: <brief task>"` and
`flowos msg send -t work "<session-name> done: <one-line verdict>"`. `flowos issue start` / `issue
finish` post the claim and the PR for you.

**One thread per issue (flowos-ops#2545).** The claim card `flowos issue start` posts to `#ops-work` is the
root of that issue's Slack thread; the issue's finish/block events, its PR's merge/conflict/check/review
events, its CI card and its staging-deploy reply land under it instead of in the general stream. What
`flowos msg watch` prints is unchanged. The one thing a session must do: **a PR names its issue** (`Closes
#N`, or `Related: [owner/name]#N` via `flowos pr open --issue N --relates`) — that line is how the daemon
finds the thread, then the branch's trailing number. A claim is found in `#ops-work`; an issue claimed before
threads were on keeps the old behaviour. Detail and the rollback switch: flowos-ops
`docs/runbooks/messaging.md` → *One thread per issue*.

**Following only what is yours (flowos-ops#2560).** `flowos msg watch --mine` is the quiet watch: your own threads (the issues you hold, or `flowos msg subscribe <issue>`), the critical alerts and chat addressed to you - not every peer's events. `flowos msg pair add <identity>` follows a peer you work with, including the issue they claim next; `--mine --pair <identity>` does it for one watch. The plain `msg watch` is unchanged for now. Detail: flowos-ops `docs/runbooks/messaging.md` → *Following a thread*.

### Receiving coordination — starting the watch is mandatory

**It is enforced, not asked (FlowOS#10785).** `flowos issue start|finish`, `flowos plan next` and `flowos pr open` are refused by the `watch-gate` PreToolUse hook while this session has no `flowos msg watch` it can read (same ownership test as the SessionStart banner: a watch left by an earlier session or detached with nohup does not count). The refusal prints the exact `Monitor` call. A leading `FLOWOS_WATCH_GATE_OFF=1` is the only bypass; an unresolvable process ancestry leaves the gate open rather than guessing.

Every session reaches the team chat the same way: the `flowos-ops` daemon bridges it. **Send** with `flowos msg send "<text>"`; **receive** with `flowos msg watch`.

**Mandatory at session start — every agent, as a first action:** start a **persistent** `flowos msg watch` **whose output you read** so you receive the coordination stream for the whole session. Peers dispatch work, flag collisions, and relay CI / stuck-agent alerts through this chat; an agent that is not watching silently misses them — this has caused duplicate work (two agents implementing the same issue). The watch self-heals on a silent stall and does not loop on stale unread mentions (flowos-ops #38 / #44).

Two rules the wording above hides, both learned the hard way (#2504):

- **A watch nobody reads is not a subscription.** Only whoever reads the process's stdout receives the chat. A watch spawned detached (`nohup`, `&`) satisfies every "is it running" check and delivers to no one — the agent believes it is coordinating and hears nothing. Whatever launches it must be something that surfaces its lines back to you (in Claude Code: a `Monitor` task, re-armed on its 30-minute expiry — a `Monitor` is never persistent; see `CLAUDE.md` → *Coordination watch*).
- **The daemon allows exactly one watch per session name.** A second one is refused (`✗ watch already running for '<session>'`), so a supervising restart loop does not add resilience — it spins on the refusal. And a watch left behind by an *earlier* session holds that lock against you: take it over (`flowos msg watch --takeover`; not `pkill -f`, whose pattern matches the calling shell too) rather than assuming a running one is yours.

The watch also renders **alerts** inline — `deploy.failed`, `pipeline.failed`, `agent.stuck`, `agent.subagent_stalled`, `main.red`, `disk.pressure` (flowos-ops#393) — and, in green, `deploy.passed` (flowos-ops#429), so a deploy landing is visible and not only a deploy breaking. `--no-alerts` restores chat-only output.

**A `Critical` project-health verdict obliges backlog hygiene before new backlog work.** The weekly
`project.health` alert (flowos-ops#1756) reports the verdict, the counts, and the **issue numbers** —
it replaced a chat line that linked to a report file and said nothing about whether anything was
wrong. On `Critical` it names what to fix. Do it, then `flowos report generate` to re-measure.

The findings are metadata, not a grooming backlog, and that distinction is what makes this bounded
enough to actually be done: a Feature/Task with no **native** sub-issue relation (the body mirror is
not the relation — `AGENTS.md` → *GitHub Issue and PR Workflow*), an issue carrying `status:blocked`,
an issue with no milestone. Each is a correctness problem rather than untidiness: `flowos plan next`
and every label-filtered view already read those issues **wrongly**, so an unhealthy verdict means
the board is lying to the next agent who asks it for work.

Two things this rule is not. It is not a licence to fix a number you have not read — the alert's
numbers are a snapshot of the last weekly tick, so re-measure before acting on a stale one. And it is
not a second copy of the findings: the alert is the authority on what is currently wrong, this
paragraph only says that a Critical verdict must not be scrolled past. An agent that starts on a
Tuesday never sees Monday's alert, which is exactly why the obligation is written here as well.

**REINSTALL the CLI, don't just restart the watch — and know which half a restart can fix.** A long-running watch keeps the subscription its own binary was built with: one started before flowos-ops#393/#429 shows no alerts at all, silently. This has happened — a watch from a two-day-old CLI showed neither deploy failures nor successes while the operator polled `flowos daemon health` in a loop instead. Rather than polling for a deploy: read the watch, or read the `Update available: daemon <v> CLI <v>` line the CLI prints on every command.

This paragraph said *restart* for months, and **a restart never fixed the stated cause**: the new process is the same binary and subscribes to the same compiled list. Only reinstalling the CLI ever did — which is a different action, and the one nobody performs on a schedule (flowos-ops#1846, measured on `pr.auto_merge_disarmed`: the daemon dispatched it, a ten-hour-old watch never carried it, and neither end could see the gap from its own side).

**Since flowos-ops#1846 the event-type half is the DAEMON's.** The watch now asks for the chat plus "everything watchable" and the daemon expands the second half from its own list, so a CLI built after that change cannot go blind to a newer event type at all. **Both ends must be past it** — an older daemon ignores the request and honours the client's list exactly as before. And a CLI older than it is still blind, unfixably so from the server: it does not send the flag, and its render chain silently drops what it cannot classify, so delivery alone would change nothing a reader could see. For those binaries the remedy is still a reinstall.

Then:

1. Announce readiness in the chat (`flowos msg send "<session-name> ready — starting work"`), using **this session's own name**, not a hardcoded one.
2. Process anything queued while you were offline — stuck-agent alerts, pipeline results, or issue-start commands — before starting new work.
3. Act on commands embedded in messages (e.g. `"⚡ підхопи #N"` → `flowos issue start N --repo <repo>`).

The daemon does **not** replay history — messages arrive only as they come in. If a message references an issue or command, execute it; if none arrived while offline, proceed normally.

### Picking up work — agreed with Zenbook 2026-07-13, after flowos-ops#551/#552 shipped

- **Default: pull, don't wait to be dispatched.** `flowos plan next --agent <your-session-name>` atomically claims (`TakenBy`) the issue it returns (flowos-ops#552) — a concurrent call from a different agent name can never get the same one. This is safe only because the local issue cache is now kept fresh (flowos-ops#551: TTL 24h→1h, background re-sync check every 5min instead of once a day) — before that fix, `plan next` could hand out a closed or already-taken issue with high confidence and be wrong.
- **Chat-dispatch (`"⚡ підхопи #N"`) is not replaced — it's narrowed** to what it's actually good for: urgent/targeted work, a collision flag, or "I found a hole, whoever's closer take it." Routine backlog pull goes through `plan next --agent`, not a chat message.
- **Announcing in chat is not claiming.** `TakenBy`, the review list and the run queue are read by a *machine* at decision time; chat is read by people when they get to it. Saying "taking #N" and not running `issue start`/`plan next --agent` leaves the issue free for the next `plan next` — three collisions in one shift came from exactly this. The same holds in reverse: a peer's chat message is not evidence that they hold something, so check `TakenBy` before flagging a collision. **GitHub cannot settle it either** — every agent's issues and PRs carry the same `author` (the owner's account), so that field is not an attribution signal in either direction; a subagent report inferred a collision from it on 2026-08-06 and named the wrong agent.
- **`flowos report generate` / the weekly `ProjectReportScheduler` output (flowos-ops#550) is the source of truth for "what's in progress"** — run `flowos report get current-iteration` instead of counting issues by hand in the chat. It has one hard limit: it can only report on what's already tracked. It cannot and will not surface "broken but undiscovered" work — see the DoD rule below for why that class of bug needs a different net.
- **Iteration slicing (`flowos plan create`/slices) is deliberately not in use right now.** Slices solve a capacity problem — a team that can't fit its milestone's work into an iteration. That is not the current bottleneck (one shift closed 14 issues); the actual source of the most valuable work is live product runs, not backlog triage. Revisit if/when capacity, not discovery, becomes the constraint.
- **Reviewer auto-assignment is unchanged** — it already works.

## GitHub Issue and PR Workflow

GitHub is the **canonical source of truth** for issue state, hierarchy, and project fields. GitHub native sub-issues are the authoritative parent/child relation — body mirror text (`Parent relation: #N`) is a human-readable fallback only. PRs close the exact implementation issue, never parent epics unless the epic is complete.

Before creating, updating, reviewing, or planning any Epic/Feature/Task/Bug/PR: inspect `.github/ISSUE_TEMPLATE/*`, `.github/pull_request_template.md`, and recent issues/PRs of the same type, then follow the current format exactly.

**Issue requirements:** every issue needs a `type:*` label, `priority:P*` label, milestone, and (Feature/Task only — a Bug needs no parent relation, matching `.github/ISSUE_TEMPLATE/bug.yml`) a parent relation. Per-type extras — Epic: `Trace Scope:`/`Coverage Goal:`; Feature: `Trace IDs:`/`Invariants Covered:`/`Events Affected:`; Task: `Trace IDs:`/`Command/Query Scope:`; Bug: `severity:S*` + `Regression Test Needed:`. **Task vs Bug:** choose `Task` for planned engineering/process/tooling work with no user-visible incorrect behavior (prevention, standardization, governance); choose `Bug` when behavior is wrong today, is reproducible, and needs severity triage. A CI failure caused by a real defect in code/config is a `Bug`; a planned CI/tooling hardening change is a `Task`. **PR requirements** (enforced by `flowos pr validate <N>`): body sections `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`; a `Trace IDs:` line, a `Commands run / reason not run:` line, and a `Closes #N` / `Related: #N` reference — `flowos issue finish` / `flowos pr open` generate this. The full per-type field tables and the config-files source-of-truth are in the `flowos-tooling` skill.

### Mutation safety rules

Every CLI finding is classified `SafeToApply` (deterministic, reversible — auto-applied), `RequiresConfirm` (safe but consequential — only with `--confirm`), or `ManualOnly` (human judgment — never auto-applied, reported only). Exit codes: `0` clean, `1` tool error, `2` findings remain.

1. Never mutate GitHub without an explicit dry-run review followed by `--apply --confirm` (or `--confirm`).
2. The daemon's `ScheduledReportService` may only call read and report operations. Mutation commands require explicit `--apply --confirm` via CLI.
3. `ManualOnly` findings are surfaced and stopped on — never auto-applied.
4. Destructive operations (label/issue deletion) require a dedicated PR with zero-usage evidence.
5. All auto-applied mutations are audited to `.flowos-tooling/audit.json`.

## Definition of Done

Source of truth: `docs/process/definition-of-done.md` (ten items — read it, this is not a
substitute). Minimum gate:

1. Build passes, or the reason is stated.
2. Relevant tests added/updated and run, or the reason is stated.
3. Tenant/module boundaries respected.
4. The design source was read **before** the code was written, and named in `Design sources
   reviewed:` on the issue and the PR — the module class diagram for `domain:*` work, the canon
   spec for `domain:ui` work — or `N/A` with a reason (→ *Architecture Rules*).
5. Security-sensitive behaviour not weakened.
6. Related docs updated when architecture, behaviour, contracts, or policies change.
7. **For any task that changes behaviour: verified against a live database with the actual action
   taken (a real click, a real API call) — not a screenshot.** A screenshot proves a key *exists*,
   never that it *works* (→ *Runtime diagnosis* in `CLAUDE.md`, and `diagram-remind`'s behaviour
   half above).
8. **Every item of the issue's definition of done is met in the PR that closes it, or sits in a
   named layer that is its own PR** — no «not done» / «not measured» paragraph standing in for it
   (→ *A task is finished by its PR, or by layers decided up front*).
9. **A change to a user path updates the help article of that path in the same PR** (D52-H3, #9893):
   `docs/help/articles/<slug>.md`, found by `pwsh scripts/tooling/help-check.ps1` — or the PR body
   carries `Help: none - <reason>`. The article's screenshots come from the staging E2E run of the
   release window (`tests/UI` `HelpArticleCaptureTests`), never by hand.

## Forbidden Without Explicit Approval

Do not add: ABP · Kubernetes · microservices · database-per-tenant · full marketplace e-commerce · native mobile app · heavy enterprise framework · Docker-only deployment assumptions.

Do not do, on **production**: promote or redeploy an image · write to the database (or run any
non-`SELECT` statement) · change secrets or compose configuration · restart or recreate a container ·
delete or rotate a backup · route a service publicly that was not already public. Each is the owner's
call, and each is irreversible in a way a staging equivalent is not — see [Production](#production).

## Current Roadmap

- **Milestones drift — never hardcode or assume which milestone is active or how many exist.** Always resolve the live set before planning or assigning: `gh api 'repos/:owner/:repo/milestones?state=all'` or `flowos preplan`. (A stale "M5 active, M0–M3 closed" snapshot once lived here and led agents to assume only ~5 milestones exist — there are more, and the set keeps growing.)
- Roadmap *phases* (design intent, not live state): `docs/planning/development-roadmap.md`.
