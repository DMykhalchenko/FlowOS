# Upgrade Strategy

Trace ID: TRC-UPGRADE-001

## Covered Components

- .NET
- PostgreSQL
- EF Core
- OpenIddict
- Hangfire
- Podman
- Cloudflare configuration
- frontend dependencies

> **Wolverine was listed here until #4747** and never had a version to review: it is absent from
> `src/` entirely (ADR-0003, superseded by ADR-0015). A component on this list that ships nothing
> makes the monthly review look complete while covering one thing fewer than it names.

## Cadence

- monthly dependency review
- immediate review for critical security advisories
- quarterly platform/framework health review

## Breaking Change Handling

- assess impact in dedicated upgrade issue/epic
- validate against critical workflows and tests
- document migration/rollback path before production rollout

## Migration Testing

- run migration validation in staging
- include rollback rehearsal for high-risk changes

## Rollback Planning

- app rollback path
- DB migration rollback/forward-fix decision criteria
- operational runbook updates required

## Cloudflare/Infra Config Upgrades

- treat edge config changes as versioned ops changes
- validate WAF/rate/TLS behavior in staging-like checks
