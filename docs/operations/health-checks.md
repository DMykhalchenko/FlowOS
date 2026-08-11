# Health Checks Baseline

Trace ID: TRC-OPS-HEALTH-001

## Purpose

Define a standard health-check model for FlowOS services.

## Health Endpoint Model

- `/health/live` - process liveness only
- `/health/ready` - readiness for traffic
- `/health/deep` - dependency checks for internal diagnostics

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

## Timeout and Retry Policy

- use short timeouts for checks to avoid thread/resource starvation
- avoid long blocking probes
- prefer bounded retries for transient errors
- degrade when non-critical checks fail; fail readiness when critical checks fail

## Exposure and Security

- expose `live` and `ready` publicly only if required by infrastructure
- keep `deep` endpoint internal only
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

