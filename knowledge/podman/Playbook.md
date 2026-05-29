# Podman Playbook (FlowOS)

## Why
- OCI-compatible, rootless-friendly runtime.

## Baseline
- Prefer Podman + Podman Compose for local/prod parity.
- Keep Docker compatibility but avoid Docker-only assumptions.

## Practical notes
- Use explicit image tags.
- Externalize config via env files/secrets.
- Keep volume strategy clear for PostgreSQL persistence.

## Ops
- Document start/stop/restart scripts in PowerShell.
- Health checks wired for service readiness.
