# Observability and Audit Baseline

Trace ID: TRC-OPS-OBSERVABILITY-001

## Observability Stack

- .NET Aspire
- OpenTelemetry
- Grafana
- Loki
- Prometheus

### Implemented telemetry (OpenTelemetry export)

`AddFlowOsObservability` (`src/Web/FlowOS.Web/Observability/ObservabilityExtensions.cs`) wires the
OpenTelemetry pipeline; all OTLP export is gated on the `Observability:OtlpEndpoint` config key
(env `Observability__OtlpEndpoint`) and is a no-op when unset:

- **Traces** — ASP.NET Core, HttpClient, Npgsql (`"Npgsql"` ActivitySource), and the
  `"FlowOS.Telegram"` source; exported via OTLP (gRPC).
- **Metrics** — ASP.NET Core, HttpClient, .NET Runtime, and the `"Npgsql"` Meter; exported via OTLP.
- **Logs** — Serilog (console JSON stays) with an OTLP sink (`Serilog.Sinks.OpenTelemetry`, gRPC).
  `CorrelationId` and `TenantId` are pushed to `LogContext` by `CorrelationIdMiddleware` /
  `TenantIdEnricherMiddleware`, so they ride along as OTLP log attributes (satisfies the logging
  rules below). No secrets are logged.
- **Resource** — `service.name=FlowOS.Web` plus the assembly informational version.

Locally/demo, a standalone **.NET Aspire dashboard** receives this OTLP stream — see
[deployment.md → Observability dashboard](../architecture/deployment.md#observability-dashboard-local--demo-only).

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
