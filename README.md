# FlowOS

FlowOS is a modular .NET platform for yoga studios and wellness businesses.

## Repository Status

This repository is currently in pre-scaffold architecture phase: documentation-first, with implementation to follow.

## Core References

- [Architecture overview](docs/architecture/architecture.md)
- [Canonical stack](docs/architecture/stack.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Module boundaries](docs/architecture/module-boundaries.md)
- [Security model](docs/architecture/security.md)
- [Tenant strategy](docs/architecture/tenant-strategy.md)
- [Testing strategy](docs/architecture/testing-strategy.md)

## Working Rules

- Read and follow [AGENTS.md](AGENTS.md) before making changes.
- Keep module boundaries explicit and tenant-aware by default.
- Prefer event-driven module interaction over direct coupling.

## Local Quality Gates (M0 Baseline)

Use the stage-based local CI entrypoint:

- `./dev.ps1 fast` - restore + build for fast local validation before deep work.
- `./dev.ps1 build` - explicit build stage.
- `./dev.ps1 test` - build + test stage.
- `./dev.ps1 ci` - local pre-push style check (restore + build + test).
- `./dev.ps1 setup` - configures `core.hooksPath` to `.githooks`.

Notes:
- M0 integration tests may be optional in local fast loops.
- Hook scripts in `.githooks` run:
  - pre-commit -> `./dev.ps1 fast`
  - pre-push -> `./dev.ps1 ci`

GitHub CI baseline:
- `.github/workflows/ci-baseline.yml` runs restore/build/test/format checks.
- `.github/workflows/pr-process-guard.yml` validates required PR process metadata.

## License

Licensed under the Apache License, Version 2.0. See [LICENSE](LICENSE).
