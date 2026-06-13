# FlowOS

[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![C#](https://img.shields.io/badge/C%23-language-239120?logo=csharp&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Blazor](https://img.shields.io/badge/Blazor-UI-512BD4?logo=blazor&logoColor=white)](https://blazor.net)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-DB-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org)
[![License](https://img.shields.io/github/license/DMykhalchenko/FlowOS)](LICENSE)
[![Last commit](https://img.shields.io/github/last-commit/DMykhalchenko/FlowOS)](https://github.com/DMykhalchenko/FlowOS/commits/main)
[![Open issues](https://img.shields.io/github/issues/DMykhalchenko/FlowOS)](https://github.com/DMykhalchenko/FlowOS/issues)
[![Code size](https://img.shields.io/github/languages/code-size/DMykhalchenko/FlowOS)](https://github.com/DMykhalchenko/FlowOS)

FlowOS is a platform for stable, sustainable human interaction — grounded in trust,
intention, and personal responsibility. It gives practitioners, studios, and students
tools to build real relationships based on earned reputation, not lock-in.

See [Product Constitution](docs/product/product-constitution.md) for the platform's
public commitments and [Mission](docs/product/mission.md) for the philosophical foundation.

## Repository Status

Design phase: practitioner-first pivot complete, domain blueprints in progress.
Implementation begins with Epic #452 (Practitioner context).

## Start Here

| What you need | Where to look |
|---|---|
| Why this exists | [Mission](docs/product/mission.md) · [Vision](docs/product/vision.md) · [Constitution](docs/product/product-constitution.md) |
| Trust economy mechanics | [Довіра](docs/product/trust-economy.md) |
| Domain design rules | [Domain Design Process](docs/architecture/domain-design-process.md) |
| Practitioner context (current focus) | [Practitioner-First Blueprint](docs/architecture/domain/practitioner-first-blueprint.md) |
| All decisions | [Decision Log](docs/domain/decision-log.md) |
| Full doc index | [docs/README.md](docs/README.md) |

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
