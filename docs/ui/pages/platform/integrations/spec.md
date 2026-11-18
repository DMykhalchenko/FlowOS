# Integration failures & worker heartbeats (`/platform/integrations`) — page spec

> **D37 (DEC-321, owner 2026-10-13):** the state by provider without secrets; a platform flag «verified» gates the sign-in buttons.

| field | value |
|---|---|
| **Route** | `/platform/integrations` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Integrations/IntegrationsOperabilityPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page graded check — **`AuthorizationPolicies.PlatformSupport`** (`SupportAdmin`/`PlatformOperator`/`PlatformAdmin`/`PlatformOwner`, DEC-138), the same level `/platform/metrics` and `/platform/notifications` use. Read-only: neither section mutates anything, so there is no Admin-only sub-section here the way `/platform/outbox`'s requeue is. Not a route attribute — see *Required states*. |
| **Archetype** | Tenant-Desktop — a dashboard of aggregate counts and one process-liveness list, flat divided rows grouped by section (and, within the failures section, by studio). **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformIntegrations.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../notifications/spec.md`](../notifications/spec.md) — same archetype, same two-independent-sections discipline, same unknown-not-zero mechanism) |
| **Status** | spec-done |

## Purpose

Feature #5969 names two operator-visibility gaps this page closes: `IntegrationEventLog` failures are
visible only per studio, at that studio's own `/admin/integrations` (no cross-tenant view exists for an
operator triaging a provider-wide incident); and background-worker liveness exists only as `/health/*` and
`WorkerHeartbeatHealthCheck` — infrastructure surfaces, not a product-visible page an operator without
`ssh`/Grafana access can read. This page is the first cross-tenant reader of either. Deep telemetry (traces,
full error payloads) stays in Grafana (`AGENTS.md` → *Production*) — this page links out to it rather than
duplicating it, the same choice `/platform/outbox`'s spec states for the outbox drainer's own metrics.

## Two independent sections

Same discipline as `/platform/metrics` and `/platform/notifications`: each section is its own client call,
fetched and failing independently, so one section's outage never blanks the other (spec → *Required states*).

1. **Integration failures** — every `IntegrationEventLog` row with `ErrorCode != null` (a connect or
   token-refresh failure — see *Behaviour*) within the last 30 days, grouped by **studio, provider and error
   code**, each row a count and the most recent occurrence. No idempotency key, no `Detail` free-text field
   anywhere on this page — every row is a count, never a subject (ADR-0022 §2: "not audited: queue lists
   that carry no personal data" — this section writes no operator-audit entry for the same reason
   `/platform/notifications`'s failures section doesn't).
2. **Worker heartbeats** — every registered `PeriodicWorker`'s liveness in **this process**, from
   `IWorkerHeartbeatRegistry.Snapshot()`: name, last tick time (relative), last successful tick, and a stale
   marker (`WorkerHeartbeat.IsStale`, the same predicate `WorkerHeartbeatHealthCheck` already gates on). Not
   tenant data — this section carries no `TenantId` at all, so it is not a cross-tenant read in the
   ADR-0022 sense, unlike section 1.

The 30-day window for section 1 is fixed — no date picker, same reasoning `/platform/metrics` and
`/platform/notifications` both state in full: a window that can move invites "why did this number change"
without an obvious cause. Section 2 has no window — it is a live snapshot of process state, same reasoning
`/platform/outbox`'s freshness line gives for why a live queue has no window either.

## Worker heartbeats describe THIS process, not the fleet

`IWorkerHeartbeatRegistry` is a per-process singleton (`WorkerHeartbeatRegistry`, in-memory,
`TryAddSingleton`) — it has no cross-instance aggregation, and FlowOS deliberately runs **one `web`
container, no load balancer** (`AGENTS.md` → *Production*: a second replica would drop live Blazor Server
circuits, so there is exactly one process per environment today). That makes "this process" and "this
environment" the same claim for now, but the page states the environment by name (`IHostEnvironment.
EnvironmentName`, e.g. «Staging», «Production») rather than assuming the reader knows which one they opened
— staging and production are separate machines (`AGENTS.md` → *Production*), and a heartbeat page with no
environment label would silently answer the wrong one the moment a second environment is compared side by
side. If a second `web` replica is ever added behind a real backplane, this section's meaning changes (it
would report one arbitrarily-chosen replica's workers, not the fleet's) — out of scope for this page, flagged
here so that change doesn't ship silently.

## Component inventory

Canon vocabulary (`../../component-canon.md`), reusing `/platform/notifications`' vocabulary directly — same
section/row/unknown/retry shapes, `.ig-*` in place of `.nf-*`:

- **Environment line** (`.ig-env`) — «Оточення: Production» / «Оточення: Staging» under the page sub-title,
  same weight as the freshness line, always rendered (it does not depend on either section's own read
  succeeding — see *Behaviour*).
- **Section heading** (`.ig-group`) — same weight as `/platform/notifications`'s `.nf-group`.
- **Studio sub-heading** (`.ig-sub-group`) — the resolved studio name, or, when the name
  lookup failed, «Назва недоступна · 3f2a…» — a localized label (en/uk, `PlatformOperability.StudioNameUnavailable`) plus the first four hex characters of the tenant id, which the operator triages by (owner ruling 2026-11-18, #10735; decoration, never a dependency — same discipline
  `NotificationsOperabilityAdminClient.TryResolveStudiosAsync` already uses). Studios are ordered by name,
  then by failure count within a studio (highest first).
- **Failure count row** (`.ig-row`) — provider + error code on one line, the error code in `--sumi-3`
  beneath the provider name (`<small>`), the count in `--num`. No status colour — every row here is a
  neutral fact, matching `/platform/notifications`'s own rule that a fact row is not a status pill.
- **Worker row** (`.ig-row`) — worker name, last-tick age (relative, from `LastRunUtc` or, before a first
  tick, from `StartedAtUtc` — `WorkerHeartbeat.SilenceFor`), and a status dot + text: «Активний» (not stale)
  or «Застарілий» (stale, `IsStale` true) — status conveyed by icon **and** text, never colour alone, same
  rule every `/platform/*` status dot follows. A worker with `LastOutcome == Failed` also shows its
  `LastError`, truncated to one line, the same truncation `/platform/outbox`'s row gives `LastError`.
- **Freshness line** (`.ig-fresh`) — under the failures heading only, `--sumi-3`, the window («за 30 днів»).
  The worker section has no freshness line — it states its own «станом на зараз» nature via the environment
  line already present on the page, avoiding a second, redundant timestamp claim per row.
- **Empty line** (`.ig-empty`) — the failures section's own good state: «Немає помилок інтеграцій за останні
  30 днів», no icon. The worker section has no empty state — a process with zero registered workers is not
  a state this page renders specially (out of scope: no environment has ever run zero workers).

## Required states

`loading` · `ready` (each section independently `known` / `unknown`) · `permission-denied` — page-canon §8.

- **permission-denied** — a caller below `PlatformSupport`. Same shape as every sibling `/platform/*` page:
  an in-page message, never `/error/403`, evaluated before the first data call.
- **loading** — a skeleton per section, same shape as `/platform/notifications`'s `.sk`.
- **unknown** (per section) — «Невідомо», a Retry button that reloads only that section, no fabricated
  empty/zero. The worker section can go unknown too: `IWorkerHeartbeatRegistry.Snapshot()` itself never
  throws, but the client wraps the call the same way every section on this page does, for the same
  uniform-failure-handling reason `/platform/metrics` and `/platform/notifications` both give.
- **empty** — the failures section only, when no row exists in the window.

## What is rendered — and what is not

- **Rendered (failures):** studio (name or id), `Provider`, `ErrorCode`, a count, and the most recent
  occurrence. **Not rendered:** `IdempotencyKey`, `Detail` (free text — may describe a provider's own error
  response, which this page treats as untrusted for display the same way `/platform/outbox` treats
  `LastError`: a message, never a payload dump).
- **Rendered (workers):** worker `Name`, `Interval`, `StalenessThreshold`, last-tick age, last successful
  tick, stale marker, and `LastError` (already a message — `WorkerHeartbeatRegistry.RecordFailure` takes a
  caller-supplied string, never a raw exception or stack trace, by the same discipline `OutboxDrainer.
  MarkFailed` uses for `IntegrationEventLog.Detail`). **Not rendered:** `TotalTicks`/`FailedTicks` — a raw
  tick counter since process start is not itself actionable and would invite comparing numbers across two
  environments that started at different times; the stale marker is the actionable fact.
- **Not audited, either section:** same reasoning `/platform/notifications`' failures section states in
  full — a queue list of counts and process state carries no personal data (ADR-0022 §2).

## Behaviour

- **Data (failures)** — `IPlatformAdminIntegrationRepository.ListFailureGroupsAsync` (Integrations module,
  `Application/PlatformAdmin/`, `[CrossTenantRead]`), grouping `IntegrationEventLog` rows with
  `ErrorCode != null` and `OccurredAt` in the last 30 days by `(TenantId, Provider, ErrorCode)` — the same
  shape `IPlatformAdminNotificationRepository.ListFailureGroupsAsync` already established for
  `NotificationRequest`. Studio names resolved afterward, as decoration, via `ITenantRepository`, exactly as
  `NotificationsOperabilityAdminClient.TryResolveStudiosAsync` does — a third, best-effort call that never
  fails the section it decorates.
- **Data (workers)** — `IWorkerHeartbeatRegistry.Snapshot()` (BuildingBlocks.Infrastructure singleton),
  read directly by the Web client with no `IServiceScopeFactory` scope: it is in-memory process state, not a
  `DbContext`-bound read, so ADR-0014's scope-isolation reasoning (built for a shared, `Scoped` `DbContext`
  racing across components on one Blazor Server circuit, #2453) does not apply to it.
- **Environment label** — `IHostEnvironment.EnvironmentName`, read directly (no client indirection needed
  for a value that never fails or varies within a process's lifetime).
- **Responsive** — one column at every width, same rule `/platform/notifications` states: designed at 390px
  first, the row is the hit area, no hover-only affordance. From tablet width the content column stays
  ≤ 720px rather than stretching.

## What is NOT here

- No per-row action: nothing is retried, resolved, or requeued from this page. A stuck outbox message's
  requeue is `/platform/outbox` (#5987), a sibling page under the same feature (#5969), not folded in here.
- No delivery-failure or SMS view — that is `/platform/notifications` (#5988), also a sibling, also out of
  scope here.
- No raw trace, span, or log line — that is Grafana (`https://grafana.flowos.in.ua`, `AGENTS.md` →
  *Production*), linked out to, never duplicated (*Purpose*, above).
- No historical worker-liveness chart — this is a live snapshot, not a time series; a trend belongs in
  Grafana, which already has the `flowos.worker.silence`/`flowos.worker.stale` gauges this page's own
  numbers are computed from.
- No cross-environment or cross-replica aggregation — see *Worker heartbeats describe THIS process*.

## Discrepancies / backlog

- `/platform/home`'s «Розділи» list links to this page and to `/platform/notifications` since #6930. Before
  that both were reachable only by direct URL or `PlatformBackLink`'s reverse link, a gap this spec recorded
  and `/platform/notifications`' own spec did not.
- The failure section's studio-resolution best-effort fallback («Назва недоступна» + a short tenant id) is the same discrepancy class
  `/platform/notifications`' spec already documents for its own studio sub-heading — not duplicated here.
