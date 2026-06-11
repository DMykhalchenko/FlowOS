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

