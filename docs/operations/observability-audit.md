# Observability and Audit Baseline

Trace ID: TRC-OPS-OBSERVABILITY-001

## Observability Stack

- .NET Aspire
- OpenTelemetry
- Grafana
- Loki
- Prometheus

## Advanced Health Checks

Use multi-level health checks from the beginning:

- `liveness` for process-alive checks
- `readiness` for traffic acceptance checks
- `deep` (or dependency) checks for critical integrations

Dependency checks should include:

- PostgreSQL connectivity
- Redis/cache connectivity (if enabled)
- message broker/queue transport connectivity (if enabled)
- external payment provider reachability where safe to probe

Rules:

- do not expose deep check details publicly
- separate internal and external health endpoints
- return degraded state when non-critical dependencies fail
- include timeout and retry policy to avoid cascading failures

## Logging Rules

- structured logs only
- include correlation id
- include tenant context where applicable
- never log secrets or payment credentials

## Mandatory Auditable Events

- booking changes
- payment state changes
- membership changes
- role/permission changes
- integration configuration changes

## Audit Record Fields

- who
- what
- when
- before
- after
- tenant context
