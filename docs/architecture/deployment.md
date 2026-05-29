# Deployment

## Stack

- Podman
- Podman Compose
- Cloudflare
- Traefik
- PostgreSQL

## Environments

- Local
- Staging
- Production

## Local Development

- Run services via Podman Compose.
- Use environment-specific configuration and local secrets.

## Staging

- Production-like topology and data safety controls.
- Mandatory smoke tests and migration validation.

## Production

- Cloudflare at edge (TLS/WAF/rate limits).
- Traefik for internal routing/termination patterns where applicable.
- PostgreSQL as primary transactional store.

## Migrations

- Migrations are explicit deployment step.
- Pre-check backups and rollback path before applying.

## Rollback

- Application rollback and DB rollback strategy must be documented per release.
- Prefer forward-fix for risky data migrations unless safe rollback exists.

## Health Checks

- `liveness`, `readiness`, dependency/deep checks.
- Deep diagnostics internal-only.

## Deployment Flow

1. Build artifacts
2. Run quality gates
3. Deploy to staging
4. Run smoke tests
5. Approve production rollout
6. Verify health and observability

## Constraint

- No Kubernetes in current architecture baseline.
