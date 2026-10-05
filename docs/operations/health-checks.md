# Health Checks Baseline

Trace ID: TRC-OPS-HEALTH-001

## Purpose

Define a standard health-check model for FlowOS services.

## Health Endpoint Model

- `/health/live` - process liveness only
- `/health/ready` - readiness for traffic
- `/health/deep` - dependency checks for internal diagnostics
- `/health/migrations` - whether this image has EF migrations its database has not applied

## Container probe (#6972)

Every compose file declares a `web` `healthcheck:` that probes `/health/ready` with `curl` every 10s,
with a 60s `start_period` so cold .NET+EF startup and apply-at-boot migrations do not count early 503s
as unhealthy. `curl` is installed in the runtime image for exactly this (`Containerfile`).

It is declared in compose rather than as a Containerfile `HEALTHCHECK`, because these images build in
**OCI format** (ADR-0008) and `podman build` silently drops a `HEALTHCHECK` instruction from an OCI
image (`podman image inspect` shows `Healthcheck=<nil>`); a compose `healthcheck:` is honoured regardless
of image format. The local `compose.yaml` declares it here; the three `deploy/flowos/*/compose.yaml` in
flowos-ops get the same block in flowos-ops#2256 (gated on the curl image shipping first). An unhealthy status is **observed, not acted on** — nothing auto-restarts the container on it (a
restart would re-run startup and is the wrong response, same reasoning as *Why `deep` only* below). The
signal exists so a recreate-only-web deploy and the deferred blue/green (#6973) can gate cut-over on
readiness instead of the deploy's external URL poll.

## Status Policy

- `Healthy` - service is operational and dependencies are available
- `Degraded` - service can operate with reduced capability
- `Unhealthy` - service should not receive traffic

## Dependency Coverage

Deep checks should validate enabled critical dependencies:

- PostgreSQL
- cache (if enabled)
- messaging transport (if enabled)
- payment/integration endpoints where safe and non-invasive

## Background Worker Liveness (#3948)

Every periodic background worker derives from `PeriodicWorker`
(`FlowOS.BuildingBlocks.Infrastructure.Workers`) and is registered with
`services.AddHeartbeatWorker<TWorker>(name, interval)` rather than `AddHostedService<TWorker>()`. That one
call adds three things at once: the hosted service, a heartbeat entry, and a `worker:<name>` health check.

- **The base class stamps the heartbeat, not the worker body.** A worker that catches its own exceptions
  and keeps looping is indistinguishable from outside from one that stopped, so the tick outcome is
  recorded by the loop that owns it — success and failure alike.
- **The staleness threshold derives from that worker's own interval** (`interval × 3 + 1 min`), never from
  a shared constant: intervals here range from 5 seconds (`outbox-drain`) to 6 hours
  (`telegram-processed-update-cleanup`), and one constant would be useless at the short end or blind at the
  long one.
- **A worker that has never ticked is judged against host start**, so "never ran once" is reported rather
  than hidden behind a missing timestamp. A worker whose `StartAsync` never ran has no entry at all, and
  that reads `Unhealthy` — not silence.
- **Statuses**: `Unhealthy` when silent past the threshold or never started; `Degraded` while ticking with
  a failing last tick; `Healthy` otherwise.

### Why `deep` only — not `ready`, not `live`

A stalled sweeper does not stop the app serving requests. Failing `ready` would pull the instance out of
rotation for a problem rotation cannot fix. Failing `live` would restart the container, which is the worst
available response: a freshly started worker sweeps immediately and thereby erases the evidence that the
long-running one was inert.

### Metrics

The same registry publishes the `FlowOS.Workers` meter (subscribed in `ObservabilityExtensions`, so it
reaches the Aspire dashboard with no further wiring):

| Instrument | Kind | Tags |
|---|---|---|
| `flowos.worker.silence` | observable gauge, seconds | `worker` |
| `flowos.worker.stale` | observable gauge, 0/1 | `worker` |
| `flowos.worker.ticks` | counter | `worker`, `outcome` |

`WorkerHeartbeatCoverageGuardTests` (tests/Architecture) fails the build when a hosted service exists
without a heartbeat — checked twice over, once from the real composition root and once from the types,
because a conditionally-registered hosted service is absent from the first population.

## A `deep` check needs an active reader, not just a route (#5430)

A `deep`-tagged check is computed only when something calls `/health/deep`. Prod deliberately never
scrapes it (see *Exposure and Security* above), so a check registered there and nowhere else is
computed by nobody: `PlatformTelegramWebhookHealthCheck` (#5419) reported a real, ongoing Telegram
delivery stall correctly for months, and nothing in prod ever read the answer.

Tagging such a check `ready` is not automatically the fix — a degraded third-party integration
should not usually fail the whole readiness probe and pull the instance out of rotation. Where that
tradeoff is wrong, give the check its own clock instead: a small `PeriodicWorker` (see *Background
Worker Liveness* above) that calls `HealthCheckService.CheckHealthAsync` for that one check by name
and **throws** when it is not `Healthy`. `PeriodicWorker.TickAsync` already logs a failing tick at
`Error`, which the prod Loki rule matching a literal `"@l":"Error"` substring already reads — so the
signal reaches an active consumer with no new alerting infrastructure.
`PlatformTelegramWebhookMonitorWorker` is the first instance of this shape.

One DI trap this pattern runs into: `AddCheck<T>()` does **not** make `T` resolvable via a plain
`GetService<T>()` — only the health-check pipeline can construct it. A worker that wants to reuse an
existing check must go through `HealthCheckService.CheckHealthAsync(predicate, ct)` and read the named
entry out of the `HealthReport`, not inject the check type into its own constructor.

## Migration State (#4975)

`/health/migrations` answers one question: **does the running image carry migrations the database has
not applied?** It reports `Unhealthy` and names each pending migration, `Degraded` when a context
could not be read (unknown is not "current"), and `Healthy` only when every registered context is
current.

The contexts are **discovered** from the service collection, not listed. A hand-written list is a
second place to remember, and a new module's context missing from it would leave the check reporting
`Healthy` while saying nothing about that module — the same silent-coverage shape `AddHeartbeatWorker`
exists to prevent for workers. `PendingMigrationsHealthCheckGuardTests` fails the build when a
registered `DbContext` is absent from the check.

### Why it exists

On 2026-09-02 a prod image carrying `20260902090848_ScheduleSlotVenueOptional` started against a
database one migration behind. Every public studio page hitting `ScheduleSlotRepository` threw
`42703: column s.geo_location does not exist` for **30 minutes**. Nothing detected it — a person did.

`/health/ready` could not have. It is `AddDbContextCheck<T>` per context, which by default only calls
`CanConnectAsync()`: the connection was healthy throughout, and only queries touching the absent
column failed. Any deploy verification built on `ready` is blind to this class by construction — which
is exactly what flowos-ops' `prod-verify` was, while its failure message said "startup or migration
failure" (corrected in flowos-ops#1622). The deploy step that consumes this endpoint is
flowos-ops#1636.

### Why `deep` and its own endpoint — not `ready`, not `live`

The same argument as the worker checks above, with one addition specific to this check. Failing `ready`
would pull the instance out of rotation for something rotation cannot fix. Failing `live` restarts the
container — and a restart **re-runs startup, which may apply the missing migration and erase the
evidence that it was ever missing**, leaving a green stand and an unexplained outage window.

It gets its own endpoint as well as a `deep` tag because a machine reading `deep` cannot tell which of
twenty checks made it red, and the deploy step needs this one specifically.

## Timeout and Retry Policy

- use short timeouts for checks to avoid thread/resource starvation
- avoid long blocking probes
- prefer bounded retries for transient errors
- degrade when non-critical checks fail; fail readiness when critical checks fail

## Exposure and Security

- expose `live` and `ready` publicly only if required by infrastructure
- keep `deep` and `migrations` endpoints internal only
- do not expose sensitive exception details in response payloads

## Suggested Response Shape

```json
{
  "status": "Degraded",
  "checks": [
    { "name": "postgres", "status": "Healthy", "durationMs": 12 },
    { "name": "messaging", "status": "Degraded", "durationMs": 220, "code": "timeout" }
  ],
  "timestampUtc": "2026-05-29T10:00:00Z"
}
```

