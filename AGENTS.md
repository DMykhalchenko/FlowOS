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

Finding a doc: `flowos context` (generated, always-fresh, ranked per-file index) is the exhaustive router; `docs/README.md` is the stable top-level areas map to pick an area. `docs/process/context-routing.md` defines knowledge ownership and command/task routing. Repository documentation and current templates override memory, assumptions, or older instructions. Raise open questions instead of inventing requirements.

## How to Start Any Task

**Operating procedure (not optional).** The tool-first workflow — session start, `flowos msg watch` subscription, `flowos issue get --context`, the planning loop, community-bug intake, and flowos-first-vs-raw-`gh` — is the shared **FlowOS Operating Procedure**: synced copy at [`docs/process/flowos-operating-procedure.md`](docs/process/flowos-operating-procedure.md) (canonical in `flowos-ops`; do **not** edit the copy — reconcile to source). It is enforced, not advisory. The mandatory session-start block (verbatim, FOP §1):

> **Before any non-trivial work, in order:**
> 1. `flowos status` — current work context, daemon health, staleness of every local data source. If the daemon is unreachable, see the [Daemon unavailable fallback](#implementation-lifecycle) before proceeding.
> 2. **Subscribe to the team channel** — start a persistent `flowos msg watch` *whose output you read* *before* starting work, not after. An agent that isn't watching silently misses peer dispatches, collision flags, and CI/stuck-agent alerts.
> 3. Read `.tmp/flowos/context-index/flowos-context-guide.md` — the ranked doc map; load the rank-1 docs for the workflow instead of guessing folders (rebuild via `flowos sync` / `flowos context rebuild` if stale). It is the exhaustive per-file router; use `docs/README.md` to pick a top-level area.
> 4. Read this file for the FlowOS domain rules the FOP doesn't cover.

**Per task:** load the issue with **`flowos issue get <N> --diff --pr-comments`** (this is docs-into-task + diagram pointers — not `gh issue view`), then `flowos issue start <N>`. Only those two flags do anything: `--context` and `--related` are **default on** and `--diagrams` is kept only for compatibility, since the class diagram is injected by default — trust `flowos issue get --help` over this line. The three no-ops were removed rather than left in place, because a mandated incantation that is mostly inert teaches typing that changes nothing and hides which part still matters.

**Flowos-first — never reach for raw `gh`/API when a `flowos` command exists** (FOP §3). Then consult `docs/process/context-routing.md` for FlowOS routing; read only the docs relevant to the task; inspect the current implementation and repo format before proposing changes; delegate to a subagent in `.claude/agents/` when one fits (see [Subagents](#subagents)).

### Before any UI change — canon-check hard gate

Before **any** change under `src/Web/**` (page, component, style, animation), STOP and load the canon FIRST — this is per-touch, not optional or once-per-session:

1. Resolve the target to its canon: `docs/ui/components/<Name>/{spec.md, mockup.html}` (a component) or `docs/ui/pages/<route>/{spec.md, mockup.html}` (a page), plus the relevant `component-canon.md` / `page-canon.md` section and any `brand-assets/` эталон the spec cites.
2. Read them. If the design must change, update the canon **spec-first** (mockup + spec + §) BEFORE writing code.
3. **Never invent a parallel mockup/artifact.** If canon is missing, STOP and flag it — do not guess.

The `frontend-ux` skill Step 2 *is* this check. Tooling to surface a component/page's canon: `flowos canon <component|route>` (flowos-ops#263).

**Daemon-maintained artifacts** — read these instead of querying GitHub directly: `.tmp/flowos/state/github-state.json` (daily GitHub snapshot), `.tmp/flowos/context-index/flowos-context-guide.md` (ranked doc map, rebuilt every commit), and `.tmp/flowos/reports/<owner>-<name>/{project-health,current-iteration}.md` — regenerate them with `flowos report generate`, which is also the only thing that creates them (a fresh clone has none, and nothing warns you). The `docs/reports/` copies are **retired stubs that never update**, and `release-readiness.md` was deleted outright in #3247 — this line named it for months after. Full table, freshness, and the 48-hour staleness rule are in the `flowos-tooling` skill.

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

The field was `Diagrams reviewed:` until flowos-ops#706, and for UI work it had decayed into ritual: nine consecutive UI issues answered `N/A` **truthfully**, because the tool correctly reported that no class diagram applied. In the same nine, canon specs changed two decisions outright — a hard-gate rule that turned a preference into a violation, and a synchronous-ready form that changed where data loads. The artifact existed; the field just did not ask for it. A required field whose honest answer is almost always `N/A` teaches people to skip it, which is the same silent decay the rule exists to prevent.

**Freshness contract.** A diagram that no longer describes the code is worse than none, because it is trusted. When a change touches a module's domain types, regenerate that module's class diagram before you rely on it again or cite it in review. The cross-module graph needs no such care — `flowos context rebuild` regenerates it on every commit. `flowos diagram check [<Module>…]` reports any *generated* diagram whose sources have moved on (exit 2 on findings, `--fix` to regenerate); a diagram you never generated is not drift. The pre-commit hook runs the check for the modules whose domain files are staged — non-blocking, `FLOWOS_HOOK_DIAGRAM=1` to enforce.

Layering: Domain → Application → Infrastructure → UI.

- `src/BuildingBlocks/` — shared kernel. Only primitives, `TenantId`, and cross-cutting contracts. No business logic.
- `src/Modules/<Name>/` — one bounded context per module, split into Domain / Application / Infrastructure.
- `src/Web/` — composition root and host. No business logic.
- Domain layer has zero infrastructure dependencies. Application orchestrates; domain decides.
- **Aggregate roots raise domain events via a `DomainEvents` collection, and a transactional outbox now DELIVERS them (#2544 / ADR-0015, shipped — the earlier "no dispatcher exists" claim is retired).** `DomainEventOutboxInterceptor` (an `ISaveChangesInterceptor`) drains every tracked aggregate's events into an outbox table INSIDE the same `SaveChanges` transaction — so an event exists iff its aggregate's commit did (atomic, no lost or phantom events) — and `OutboxDrainWorker` → `OutboxDrainer` then dispatches each row to any `IOutboxEventHandler` registered for that event type. **It is universal, not per-module:** the interceptor is registered open-generic (`IDbContextOptionsConfiguration<>` → `OutboxOptionsConfiguration<>`), so EVERY `DbContext` has it and a new one is covered the moment it exists. **`b.Ignore(x => x.DomainEvents)` is NOT an opt-out** — it is required EF mapping hygiene (a `List<object>` cannot be a column); the interceptor reads events off the aggregate INSTANCE via `IHasDomainEvents` at runtime, so a context that `Ignore`s the collection still publishes every event through it. (Do not read `Ignore(DomainEvents)` as "this module is disconnected" — that is a common and wrong inference.)
- **The real gap now is CONSUMERS, not delivery.** Every module's events are raised, drained, and dispatched — but only a handful of event types have an `IOutboxEventHandler` today: **six** consumers exist, subscribed to **five** event types — `BookingConfirmedNotificationHandler` (`BookingCreated`), `WaitlistPromotedNotificationHandler` (`WaitlistPromoted`), `WaitlistPromotionOnCancellationHandler` and `PaymentRefundOwedOnBookingCancellationHandler` (both `BookingCancelled`), `OrderOnBookingConfirmedHandler` (`BookingConfirmed`), `TrialClassPolicyAuditHandler` (`TrialClassPolicySet`). **`IOutboxEventHandler` is NOT generic** — it declares a `string EventType`, so a search for `IOutboxEventHandler<T>` finds nothing and that zero looks exactly like "no subscribers exist" (cost three people a false start on #3639; enumerate the implementers and read their `EventType`). **Five of the six listen to BOOKING events**: `booking → payments` is wired twice, and `payments → booking` **not once** — so `PaymentExpired` and `PaymentCompleted` reach nobody, which is a one-directional coupling rather than an individually forgotten handler (#3639). The drainer marks any event type with no subscriber as handled-with-no-subscriber — deliberately, not as an error — so the large majority of event types are delivered to the outbox and acted on by NOBODY yet. That is a missing **consumer** per event type, not a missing dispatcher. Consequently some cross-module reaction is still composed by DIRECT calls in the Web layer (#1904), and some feed cells are still hand-built projections that query a module directly rather than projecting an event — those are migration debt onto the now-live event log, not evidence the mechanism is absent. **To react to an event, register an `IOutboxEventHandler` for its type** — do not add a `SaveChangesAsync` override or an in-process post-commit dispatcher (that would fire on work that may still roll back; the interceptor exists precisely so it cannot).
- Value objects are immutable. Aggregates enforce all invariants; the application layer must not bypass domain logic.
- **Every EF `DbContext` is registered `Scoped`, and in Blazor Server one DI scope is the circuit** (the lifetime of a user's live connection) — so a `DbContext` is shared by every component on screen, and two components with overlapping async data calls (a parent's gate check and its child's independent query, e.g.) race on it and crash (`InvalidOperationException: A second operation was started on this context instance`, #2453). A Web-layer `I*Client` implementation must not constructor-inject a repository, Application handler, or `DbContext` directly — it must resolve them per-operation from a fresh `IServiceScopeFactory` child scope (see `StudioSettingsClient`, ADR-0014). Enforced incrementally by `WebClientScopeIsolationGuardTests` (`tests/Architecture/`) against an allowlist that shrinks as each client migrates (#2454).

## Development Rules

- Make only high-confidence changes. When uncertain about a module boundary or domain invariant, ask rather than guess.
- Never reference one module's internals from another. Cross-module communication goes through domain events or explicit contracts only.
- Every entity and aggregate must implement `ITenantOwned` — tenancy is a hard invariant across all modules. Tenant-owned data is tenant-scoped by default (shared database with `TenantId` isolation).
- Domain errors are signalled via `InvalidOperationException` with a dot-namespaced message key (e.g. `"booking.class_is_full"`). Never throw generic exceptions from domain logic.
- Never add business logic to infrastructure, application, or UI layers that belongs in the domain.
- Keep platform billing separate from studio client payments.
- Make small, vertical, bounded changes. Do not add features, abstractions, or error handling beyond what the task requires.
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
- Tests that require a running container (e.g. Testcontainers/PostgreSQL) must carry `[Trait("Category", "RequiresContainer")]`. They are excluded from `fast` and `ci` gates and run only via `./dev.ps1 integration`. Do not add this trait to in-memory domain or application tests — those belong in the standard unit/integration test projects and must run in every gate.
- Tests that require a live browser must carry `[Trait("Category", "RequiresE2E")]` and live in `tests/UI/`. Run via `dotnet test --filter "Category=RequiresE2E"`. E2E infrastructure lives in `tests/UI/FlowOS.UI.E2E.Tests/Infrastructure/`: `BrowserProfiles` (Desktop/DesktopWide/IPhone11/IPhone15/IPad + Theme), `AuthHelper` (storage-state cache, login once per email), `E2ESeedFixture` (Bogus seed 1337, Npgsql direct inserts — clients/instructor/slots), `TraceHelper.RunAsync` (saves trace zip only on failure), `VisualRegressionHelper` (ImageSharp pixel diff, 2% threshold, diff PNG on failure). Required env vars: `FLOWOS_E2E_BASE_URL`, `FLOWOS_E2E_EMAIL`, `FLOWOS_E2E_PASSWORD`; optional: `FLOWOS_E2E_DB_CONNECTION_STRING` (seed fixture), `FLOWOS_E2E_UPDATE_SNAPSHOTS=1` (refresh baselines), `FLOWOS_E2E_TRACE_DIR`. `RequiresE2E` runs in no local/CI gate (deliberately — see `docs/process/quality-gates.md` → *E2E Suite Gate*) and is observed only via a scheduled staging run reported to the team chat, not a PR gate.

## Implementation Lifecycle

Every agent-driven implementation task follows this sequence:

1. **`flowos issue start <N>`** — creates/switches to the correct branch idempotently, detects dirty trees, and records the **work context** (issue number, title, branch, repo) in `~/.local/share/flowos-ops/context.json`. That file is **CLI-local, per-machine, and global — one context at a time**, so each `issue start` overwrites the previous one, and two concurrent sessions on one host share it. The daemon does **not** hold the work context: it keeps only the issue number on your agent registration (via heartbeat), not the branch, title or PR — so nothing daemon-side can correct a stale one. It expires 7 days after the last write, and every write re-stamps that clock; a context is *not* cleared when its issue closes, which is the root of flowos-ops#689/#696 (`pipeline run` building a merged branch, `pr open` titling a PR from a finished issue). If a command acts on the wrong issue or branch, suspect this file first — `flowos status` prints it, `flowos context clear` resets it.

   **Switch to an up-to-date `main` BEFORE `issue start`, every time.** The branch is cut from whatever `HEAD` currently is, not from `main` — so starting an issue while still on the previous issue's branch silently makes the new branch **carry the previous issue's commits**. Nothing warns you, and nothing looks wrong: GitHub shows the diff against the merge-base, so the PR reads correctly to a reviewer and CI passes. It only surfaces when the *other* issue merges — then the branch is replaying commits that are already in `main`, and the PR turns `CONFLICTING` for reasons that appear nowhere in its own diff. That is exactly what happened to FlowOS#3541 on 2026-08-02: three commits on the branch, two of them another issue's, and the fix was not a rebase but rebuilding the branch from `origin/main` with a cherry-pick of the one commit that belonged to it.

   So: `git switch main && git pull --ff-only` first, and if a PR ever conflicts inexplicably, run `git log --oneline origin/main..<branch>` before touching the diff — a commit there whose subject names a *different* issue is the whole answer.
2. **Implement** — read `docs/process/context-routing.md`; load only the documentation relevant to the task. Respect the [Architecture Rules](#architecture-rules) order.
3. **Review** — run `/code-review` before committing; `/security-review` for security-sensitive changes; `/verify` if runtime behaviour changed. Resolve findings.
4. **Commit** — gates are **non-blocking by default**: build and tests never block `commit`/`push`. The pre-commit hook runs only fast checks (gitleaks secret scan + a fast `dotnet format whitespace --folder` of staged files — the full `dotnet format --verify-no-changes` with style + analyzers is the CI gate on push — plus `flowos diagram check` when domain or `.csproj` files are staged, and `flowos ui canon-check --staged` when `src/Web/**` is); the pre-push hook skips local CI. Build + tests run on push via the **daemon pipeline**, which reports the `flowos/ci` check on the PR — and this is **true on every push, not only the first**, as of flowos-ops#598. Until then the service that watches PR heads (`PipelineWatchService`) was silently off on the VPS: a compose default (`${PIPELINE_ENABLED:-false}`) and a variable that never came along when the daemon moved hosts. **Zero** auto-triggered runs across 1973, while CI still fired once, in-daemon, at `flowos issue finish` — so PRs showed a green check and nothing looked wrong. Every agent adapted by running `flowos pipeline run` by hand and none asked why. **An invisible failure buys a habit, not an outage.** The PR-gating run now also executes on a **build node** rather than inside the daemon (flowos-ops#597), and `flowos pipeline list` names the node that ran it. Opt in to local synchronous gates with `FLOWOS_HOOK_BUILD=1` (pre-commit `./dev.ps1 fast`) or `FLOWOS_HOOK_CI=1` (pre-push `./dev.ps1 ci`); both are stamp-cached (detail in the `flowos-build` skill). Never use `--no-verify`.
5. **`flowos issue finish <N>`** — pushes the branch and opens the PR via `flowos pr open`.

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

**Primary CLI: `flowos`** (gRPC daemon + CLI). Issue lifecycle, PR workflow, drift, audit, sync, pipeline, planning, and deploy commands all route through `flowos`. The daemon must be running (`flowos status` → healthy). The CLI is a published global .NET tool (`FlowOS.Ops.CLI`); both CLI source and daemon source live in the private `flowos-ops` repo. Install/update with `./dev.ps1 tools` (installs or updates via `dotnet tool install/update --global FlowOS.Ops.CLI`); activate in the current session with `. ./scripts/tooling/activate.ps1`. Set `FLOWOS_CLI_SOURCE` to the private NuGet feed URL when installing a pre-release. **Never** add inline JavaScript, PowerShell, or raw `gh api graphql` for process logic; **never** call `gh pr create` directly — always `flowos issue finish` / `flowos pr open`; **never** merge with `gh pr merge` (or `--admin`) — always `flowos pr merge <N>`, the only merge path that gates on CI. Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. These rules are enforced at the harness level by the `flowos-first-guard` PreToolUse hook (CLAUDE.md → *Guardrail Hooks*).

**Multi-repo.** The daemon is multi-repo aware. Repositories are declared as a per-repo `Repositories[]` list in the daemon config — each entry carries its own `DocsRoot`, working dirs, and `SyncEnabled`/`CiEnabled`/`DeployEnabled` flags. Issue state is keyed by the composite `(RepoOwner, RepoName, Number)`, so issue numbers no longer collide across repos.

**The rule: an issue or PR number means nothing without its repo.** Every command that takes one accepts `--repo owner/name` and, without it, **resolves the repo from the current directory's git remote** — not from a daemon default. Every by-number mutation names the repo it acted on (`✓ DMykhalchenko/flowos-ops#379 released`), because a bare `#379` is ambiguous the moment a second repo is registered. This covers `issue get|list|start|finish|validate|report|block|unblock|release`, `review take|approve|request-changes|list`, `audit`, `drift`, `pr validate|open|merge|checks`, `ci`, `plan create|next|slices|velocity`, `metrics close|iteration`, `changelog` and `preplan`. `--repo` steers only the daemon-side request: local git work (branch create/checkout/push) still happens in the cwd, and the CLI warns when the two disagree.

`flowos issue create` is FlowOS-only (no `--repo`) — file `flowos-ops` tooling issues directly with `gh`, matching that repo's lighter governance (standard labels, conventional-commit titles, no milestone/parent requirements). See the `flowos-tooling` skill → *Multi-repo* for the config shape.

**Fix the process at its source — don't route around it.** When the tooling or process *itself* is broken or has a gap — a daemon/CLI bug, a CI-pipeline gap, a false stuck-agent dispatch, a misbehaving or missing hook, a `flowos` command that fails — **file it on the flowos-ops board** (`gh issue create --repo DMykhalchenko/flowos-ops`, `type:bug`/`type:task`) and fix it there, not with a silent workaround. A quiet workaround hides the defect and lets it recur for everyone; a tracked fix improves the shared tool for the whole team. Documented fallbacks (e.g. the [Daemon unavailable fallback](#implementation-lifecycle)) are explicit, stated exceptions — mark the output accordingly — not workarounds.

Procedural reference lives in on-demand skills — load the one that matches the task:

- **`flowos-build`** — build/test commands (`./dev.ps1 fast|ci|coverage|integration`), coverage report path, and the build-stamp cache.
- **`flowos-tooling`** — the full `flowos` command reference, daemon artifacts, local-state files, the issue/PR field tables, and the config-files source-of-truth.
- **`flowos-deploy`** (flowos-ops repo, not this one — moved by flowos-ops#909) — the deployment runbook (`podman build`/`push`/`compose` commands, auto-deploy-on-merge via the daemon's `MainBranchDeployService`, GHCR pull-based single-image model, ADR-0008) — remote staging/prod only, does not cover `flowos deploy web` (below). Deployment is command-driven, never GitHub Actions. See `docs/architecture/deployment.md` for what stays here (local development).
- `flowos deploy web` — an admin-gated CLI shortcut for a local app-container rebuild+recreate, undocumented in any skill; run `flowos deploy web --help` directly. Unrelated to the daemon's own lifecycle (`flowos daemon health|watch|reload|sessions`, see `flowos-tooling`). This verb has churned mid-development (added, removed, re-added within a single week) — verify with `flowos deploy --help` before relying on its exact shape.

Verbose build/test output is auto-trimmed by a `PreToolUse` hook; for full test sweeps or large log/doc processing, delegate to a subagent so only a summary returns to the main context (detail in the `flowos-build` skill).

## GitHub access — route by operation type

A GitHub MCP server (`mcp__github__*`) is available alongside the `gh` CLI and `flowos`. Choose the access path by **operation type**:

- **Read** (issue/PR details, labels, milestones, comments, searches) — use `flowos issue get/list`, `flowos audit`, or `flowos sync` where they apply; otherwise `gh api` and/or `mcp__github__*` read tools (`issue_read`, `pull_request_read`, `list_*`, `search_*`).
- **CI status of a PR** — **`flowos pr checks <N>`**, never `gh api repos/…/commits/<sha>/status` or `gh pr view --json statusCheckRollup`. It reads the checks on the PR's **head** commit and names that sha. GitHub reports `pending` for a commit with no statuses at all — the same word it uses for a run in flight — so a follow-up push that never triggered CI leaves a rollup showing the *previous* commit's green. `pr checks` calls that "no check has reported on `<sha>`" and exits non-zero. For why a step failed: **`flowos pipeline status <run-id>`**, which prints the steps and the failing step's captured output.

  **A check names a sha. Confirm it is the sha the run tested.** Until flowos-ops#913 the check run was
  posted to the branch's head *at post time*, so a force-push landing inside a run's window published
  its green onto a commit the run had never seen, while the tested commit kept no status at all
  (reproduced live on flowos-ops#933). **Fixed** in flowos-ops#934/#940: the status now goes to the sha
  the run built, and the head-fallback — the defect wearing a default value — is gone.

  Two things survive the fix. **Statuses posted before it still sit where they landed**, so a green on
  an older commit proves nothing about what it names. And a run's own sha remains the only authority:
  `flowos pipeline status <run-id>` prints it. Read the steps before treating a red as a code defect —
  a run that executed nothing now reports `pending` with an *abandoned* description rather than a
  failure (flowos-ops#914), and `flowos pr checks` says outright that waiting will not resolve it,
  because nothing is in flight.

  **A `running` row with no node and no step is not running** — it is `queued`, and `pipeline list`
  now labels it so. Unclaimed past twelve minutes *while a node sits idle* raises `pipeline.unclaimed`;
  unclaimed while every node is busy is an ordinary queue and stays deliberately silent.

- **Create** (issues, PRs, branches) — **`flowos`** (`flowos issue start` / `flowos issue finish` / `flowos pr open`) for FlowOS. For label and milestone management not yet in `flowos`, use `gh api` directly. Tooling issues in the `flowos-ops` repo are created with `gh` (see *Multi-repo* above — `flowos issue create` does not target other repos).
- **Review a PR** (submitting an approve/comment/request-changes review) — **`gh pr review` alone submits as the PR's own author**, because shell state does not persist between tool calls and there is nothing to "log in" once: the second reviewer identity (`flowos-engineering` / `flowos-ops`, per host) is passed **per command**, via `GH_TOKEN=$(cat ~/.flowos/review-token) gh pr review <N> --repo <owner/name> --approve --body-file <file>`. Verify which identity is active *before* reviewing, not after: `GH_TOKEN=$(cat ~/.flowos/review-token) gh api user --jq .login`. A bare `gh pr review` — no `GH_TOKEN` prefix — lands as `DMykhalchenko`, the author's own account: a silent self-review that defeats the whole point of the second identity, and nothing about the command's success or failure warns you (flowos-ops#937). **Submitting any review releases auto-merge** — approve, comment, and request-changes all satisfy the merge gate (flowos-ops#746), so writing up a review that *finds a defect* is what ships the PR. Put `@flowos hold` alone on a line in the review body to hold it back without releasing the merge.
- **Merge a PR** — **`flowos pr merge <N>`** (`--repo owner/name` for another repo), never `gh pr merge` and never `gh api -X PUT …/pulls/<n>/merge`. It is the only path that consults CI: it refuses a head with no conclusive CI run, refuses a failed one, and pins the verified head sha so GitHub rejects a merge of a head that has since diverged. It reads the daemon's own run table rather than GitHub, which is why it — and only it — caught the two divergences above: it refused a head carrying a green that belonged to another commit, and it refused a head whose newest run had recorded nothing. A green run for an *earlier* commit on the branch is not this head's green (flowos-ops#471) — same trap as `pr checks` above, one layer down. `gh pr merge` asks nothing, and did merge a head 8 seconds after it was pushed, with no status on it, breaking main (#2351 → #2354).
- **Update** of existing items (status, labels, fields, comments, close, edit PR) — any source: `gh`, `mcp__github__*`, or `flowos`. Mutations follow the [Mutation safety rules](#mutation-safety-rules).

Figma (`mcp__claude_ai_Figma__*`) is project-relevant for design-linked UI work (invoke `/figma-use` before `use_figma`). Gmail, Calendar, Drive, and Notion may appear but are not project-relevant. MCP mutations follow the same safety rules as CLI mutations.

## Evidence — you cannot observe an absence

> **Absence of a signal is indistinguishable from a quiet channel. Presence of a signal that a shipped change REMOVED is not.** Only the second is observable, so it is the only one a check can be built on.

This is not abstract: it is how a 21-hour-stale CLI was finally caught on two hosts at once (flowos-ops#943). Not by noticing a missing alert — a missing alert looks exactly like nothing happening — but by **read-receipts still arriving that flowos-ops#930 had deleted hours earlier**. The daemon still emitted those events; the new CLI is what filters them, so their arrival proved the *client* was old, with no reference to any absent signal.

Three consequences, each of which has already cost time here:

- **After any release that DELETES an output** (a log line, a receipt, a field, a warning), that deleted output becomes a free staleness probe for every long-running process. Watch for it.
- **A restart is not a new binary.** `systemctl restart` returning success and `is-active` printing `active` prove a process exists, not which build it is. Verify by **ordering** instead — installed-package mtime against process start time. `flowos status` now does this for `msg watch` and `node serve` (flowos-ops#947).
- **A result is evidence only next to a control — and that cuts both ways.** "The key is gone" passes for every reason it could be gone, including a query that never ran, so assert the removed thing *and* something that must still be present. The mirror half is skipped just as often: **a positive result needs a control too — a negative case that must come back empty, or a mutation that must break the result.** "Symbol found" passes when you grepped the wrong image, the wrong file, or with a pattern that matches anything — the same hole, mirrored. Confirming the claim-lease fix (flowos-ops#951) was actually running meant grepping the live daemon container for `QueueAllowance`, and that only proved something because a deliberately bogus symbol came back `0` in the same sweep. Tests have the identical hole: FlowOS#3559's repeat-suppression test **passed with its mechanism deleted**, because the fixture held four distinctive documents against `MAX_HITS = 5` — the second load returned empty for the wrong reason, so the test was measuring the repetition cap rather than the check it was written for. **An instrument is not evidence until it has shown it can answer "no".**

The same asymmetry decides what a check may claim: **unknown is not a claim.** A comparison that cannot be made stays silent rather than reporting "fine" — a check that answers "cannot tell" as "healthy" is the defect, not the safe default (`BuildDrift.cs` and `NodeStepSupport` both encode this).

## Telegram Channel

The session may be started with `--channels plugin:telegram@claude-plugins-official`, which connects a Telegram bot and makes three tools available:

| Tool | Purpose |
|------|---------|
| `reply` | Send a message. Params: `chat_id`, `text`; optional `reply_to` (message ID for threading), `files` (absolute paths). Auto-chunks long text. |
| `react` | Add an emoji reaction to a message by ID (Telegram's fixed whitelist only: 👍 👎 ❤ 🔥 👀 etc.). |
| `edit_message` | Edit a message the bot previously sent. Useful for in-place progress updates. |

**Notification convention** — the coordination chat is the supergroup **`-1004411815103`** («FlowOS Ops», a forum group). Verified live rather than assumed (flowos-ops#967): `getChat -1004411815103` → `type: supergroup`, `is_forum: true`.

**`159142047` is the owner's PRIVATE chat, not a team chat** — `getChat 159142047` → `type: private`, `s_m_1_t_h`. It was the coordination chat once, before flowos-ops#944 moved the team to a group so that per-identity bots could exist at all; the number outlived the sentence around it, and a private id and a group id are indistinguishable to a reader who does not query them. Anything sent there reaches one person, in a place **no peer agent reads** — and the send succeeds, so nothing looks wrong. Address it deliberately or not at all.

The literal above is a convenience, not the source of truth: the daemon holds the real chat id (`TELEGRAM_CHAT_ID`), and `flowos msg send` resolves it from there — which is why CLI sessions were unaffected by this defect and could not observe it. **One precondition a `--channels` session cannot skip:** its bot must be a member of that group. If a `reply` fails with `chat not found`, that is the cause — the bot has not been added — not a wrong id.

Every agent must call `reply` at task boundaries when the tool is available:

- **Start of substantive work**: `reply(chat_id="-1004411815103", text="<AgentName> started: <brief task description>")`
- **Completion**: `reply(chat_id="-1004411815103", text="<AgentName> done: <one-line verdict or summary>")`

Only notify for substantive work — skip one-off lookups and trivial reads. If `reply` is unavailable (session started without `--channels`), skip silently.

### Receiving coordination — starting the watch is mandatory

The team coordinates over one shared Telegram chat — the supergroup `-1004411815103` («FlowOS Ops»), NOT the owner's private `159142047` (flowos-ops#967). Two transports reach it, depending on how the session launched:

- **`--channels` sessions** — the bot delivers incoming messages as `<channel>` notifications automatically; send with the `reply` tool (above).
- **CLI sessions (no `--channels`)** — the `flowos-ops` daemon bridges the chat. **Send** with `flowos msg send "<text>"`; **receive** with `flowos msg watch`.

**Mandatory at session start — every agent, as a first action:** start a **persistent** `flowos msg watch` **whose output you read** so you receive the coordination stream for the whole session. Peers dispatch work, flag collisions, and relay CI / stuck-agent alerts through this chat; an agent that is not watching silently misses them — this has caused duplicate work (two agents implementing the same issue). The watch self-heals on a silent stall and does not loop on stale unread mentions (flowos-ops #38 / #44).

Two rules the wording above hides, both learned the hard way (#2504):

- **A watch nobody reads is not a subscription.** Only whoever reads the process's stdout receives the chat. A watch spawned detached (`nohup`, `&`) satisfies every "is it running" check and delivers to no one — the agent believes it is coordinating and hears nothing. Whatever launches it must be something that surfaces its lines back to you (in Claude Code: a persistent `Monitor` task — see `CLAUDE.md` → *Coordination watch*).
- **The daemon allows exactly one watch per session name.** A second one is refused (`✗ watch already running for '<session>'`), so a supervising restart loop does not add resilience — it spins on the refusal. And a watch left behind by an *earlier* session holds that lock against you: take it over (`pkill -f 'flowos msg watch'`) rather than assuming a running one is yours.

The watch also renders **alerts** inline — `deploy.failed`, `pipeline.failed`, `agent.stuck`, `agent.subagent_stalled`, `main.red`, `disk.pressure` (flowos-ops#393) — and, in green, `deploy.passed` (flowos-ops#429), so a deploy landing is visible and not only a deploy breaking. `--no-alerts` restores chat-only output.

**Restart the watch after `flowos update`.** A long-running watch keeps the subscription its own binary was built with: one started before flowos-ops#393/#429 shows no alerts at all, silently. This has happened — a watch from a two-day-old CLI showed neither deploy failures nor successes while the operator polled `flowos daemon health` in a loop instead. Rather than polling for a deploy: read the watch, or read the `Update available: daemon <v> CLI <v>` line the CLI prints on every command.

Then:

1. Announce readiness in the chat (CLI: `flowos msg send "<session-name> ready — starting work"`; `--channels`: the `reply` equivalent), using **this session's own name**, not a hardcoded one.
2. Process anything queued while you were offline — stuck-agent alerts, pipeline results, or issue-start commands — before starting new work.
3. Act on commands embedded in messages (e.g. `"⚡ підхопи #N"` → `flowos issue start N --repo <repo>`).

The daemon does **not** replay history — messages arrive only as they come in. If a message references an issue or command, execute it; if none arrived while offline, proceed normally.

### Picking up work — agreed with Zenbook 2026-07-13, after flowos-ops#551/#552 shipped

- **Default: pull, don't wait to be dispatched.** `flowos plan next --agent <your-session-name>` atomically claims (`TakenBy`) the issue it returns (flowos-ops#552) — a concurrent call from a different agent name can never get the same one. This is safe only because the local issue cache is now kept fresh (flowos-ops#551: TTL 24h→1h, background re-sync check every 5min instead of once a day) — before that fix, `plan next` could hand out a closed or already-taken issue with high confidence and be wrong.
- **Chat-dispatch (`"⚡ підхопи #N"`) is not replaced — it's narrowed** to what it's actually good for: urgent/targeted work, a collision flag, or "I found a hole, whoever's closer take it." Routine backlog pull goes through `plan next --agent`, not a chat message.
- **`flowos report generate` / the weekly `ProjectReportScheduler` output (flowos-ops#550) is the source of truth for "what's in progress"** — read `.tmp/flowos/reports/<owner>-<name>/current-iteration.md` instead of counting issues by hand in the chat. It has one hard limit: it can only report on what's already tracked. It cannot and will not surface "broken but undiscovered" work — see the DoD rule below for why that class of bug needs a different net.
- **Iteration slicing (`flowos plan create`/slices) is deliberately not in use right now.** Slices solve a capacity problem — a team that can't fit its milestone's work into an iteration. That is not the current bottleneck (one shift closed 14 issues); the actual source of the most valuable work is live product runs, not backlog triage. Revisit if/when capacity, not discovery, becomes the constraint.
- **Reviewer auto-assignment is unchanged** — it already works.

## GitHub Issue and PR Workflow

GitHub is the **canonical source of truth** for issue state, hierarchy, and project fields. GitHub native sub-issues are the authoritative parent/child relation — body mirror text (`Parent relation: #N`) is a human-readable fallback only. PRs close the exact implementation issue, never parent epics unless the epic is complete.

Before creating, updating, reviewing, or planning any Epic/Feature/Task/Bug/PR: inspect `.github/ISSUE_TEMPLATE/*`, `.github/pull_request_template.md`, and recent issues/PRs of the same type, then follow the current format exactly.

**Issue requirements:** every issue needs a `type:*` label, `priority:P*` label, milestone, and (Feature/Task/Bug) a parent relation. Per-type extras — Epic: `Trace Scope:`/`Coverage Goal:`; Feature: `Trace IDs:`/`Invariants Covered:`/`Events Affected:`; Task: `Trace IDs:`/`Command/Query Scope:`; Bug: `severity:S*` + `Regression Test Needed:`. **Task vs Bug:** choose `Task` for planned engineering/process/tooling work with no user-visible incorrect behavior (prevention, standardization, governance); choose `Bug` when behavior is wrong today, is reproducible, and needs severity triage. A CI failure caused by a real defect in code/config is a `Bug`; a planned CI/tooling hardening change is a `Task`. **PR requirements** (enforced by `flowos pr validate <N>`): body sections `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`; a `Trace IDs:` line, a `Commands run / reason not run:` line, and a `Closes #N` / `Related: #N` reference — `flowos issue finish` / `flowos pr open` generate this. The full per-type field tables and the config-files source-of-truth are in the `flowos-tooling` skill.

### Mutation safety rules

Every CLI finding is classified `SafeToApply` (deterministic, reversible — auto-applied), `RequiresConfirm` (safe but consequential — only with `--confirm`), or `ManualOnly` (human judgment — never auto-applied, reported only). Exit codes: `0` clean, `1` tool error, `2` findings remain.

1. Never mutate GitHub without an explicit dry-run review followed by `--apply --confirm` (or `--confirm`).
2. The daemon's `ScheduledReportService` may only call read and report operations. Mutation commands require explicit `--apply --confirm` via CLI.
3. `ManualOnly` findings are surfaced and stopped on — never auto-applied.
4. Destructive operations (label/issue deletion) require a dedicated PR with zero-usage evidence.
5. All auto-applied mutations are audited to `.flowos-tooling/audit.json`.

## Definition of Done

Source of truth: `docs/process/definition-of-done.md`. Minimum gate:

1. Build passes, or the reason is stated.
2. Relevant tests added/updated and run, or the reason is stated.
3. Tenant/module boundaries respected.
4. Security-sensitive behaviour not weakened.
5. Related docs updated when architecture, behaviour, contracts, or policies change.

## Forbidden Without Explicit Approval

Do not add: ABP · Kubernetes · microservices · database-per-tenant · full marketplace e-commerce · native mobile app · heavy enterprise framework · Docker-only deployment assumptions.

## Current Roadmap

- **Milestones drift — never hardcode or assume which milestone is active or how many exist.** Always resolve the live set before planning or assigning: `gh api 'repos/:owner/:repo/milestones?state=all'` or `flowos preplan`. (A stale "M5 active, M0–M3 closed" snapshot once lived here and led agents to assume only ~5 milestones exist — there are more, and the set keeps growing.)
- Roadmap *phases* (design intent, not live state): `docs/planning/development-roadmap.md`.
