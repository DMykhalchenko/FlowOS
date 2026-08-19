# FlowOS

[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![C#](https://img.shields.io/badge/C%23-language-239120?logo=csharp&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Blazor](https://img.shields.io/badge/Blazor-UI-512BD4?logo=blazor&logoColor=white)](https://blazor.net)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-DB-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org)
[![License](https://img.shields.io/badge/License-Apache%202.0-blue)](LICENSE)

FlowOS is a platform for stable, sustainable human interaction — grounded in trust,
intention, and personal responsibility. It gives practitioners, studios, and students
tools to build real relationships based on earned reputation, not lock-in.

See [Product Constitution](docs/product/product-constitution.md) for the platform's
public commitments and [Mission](docs/product/mission.md) for the philosophical foundation.

## Repository Status

Implementation is underway — 17 bounded-context modules are live under `src/Modules/`
(Attendance, Booking, ContentHub, CRM, Gamification, Integrations, LearningPaths,
Memberships, Messenger, Notifications, Payments, Platform, Practitioner, Relationships,
Scheduling, Shop, Telegram), with 70+ UI page specs under `docs/ui/pages/`. Staging is
deployed. Current milestone and active work are tracked live on the
[GitHub Milestones](https://github.com/DMykhalchenko/FlowOS/milestones) and
[Issues](https://github.com/DMykhalchenko/FlowOS/issues) — there is no static status
snapshot here, since it would go stale immediately (milestones are added continuously —
see AGENTS.md → *Current Roadmap*). Roadmap *phases* (design intent, not live state):
[Development Roadmap](docs/planning/development-roadmap.md).

## Start Here

| What you need | Where to look |
|---|---|
| Why this exists | [Mission](docs/product/mission.md) · [Vision](docs/product/vision.md) · [Constitution](docs/product/product-constitution.md) |
| Trust economy mechanics | [Довіра](docs/product/trust-economy.md) |
| Domain design rules | [Domain Design Process](docs/architecture/domain-design-process.md) |
| Practitioner context (current focus) | [Practitioner-First Blueprint](docs/architecture/domain/practitioner-first-blueprint.md) |
| All decisions | [Decision Log](docs/domain/decision-log.md) |
| A doc by area | [Documentation map](docs/README.md) — top-level areas; run `flowos context` for the full ranked per-file index |

## Core References

- [Architecture overview](docs/architecture/architecture.md)
- [Canonical stack](docs/architecture/stack.md)
- [Solution structure](docs/architecture/solution-structure.md)
- [Module boundaries](docs/architecture/module-boundaries.md)
- [Security model](docs/architecture/security.md)
- [Tenant strategy](docs/architecture/tenant-strategy.md)
- [Testing strategy](docs/architecture/testing-strategy.md)

## Working Rules

- Read and follow [AGENTS.md](AGENTS.md) before making changes — the canonical operating rules
  (architecture order, module boundaries, testing, GitHub workflow). Claude Code sessions also
  read [CLAUDE.md](CLAUDE.md), which layers on subagents/skills/session-memory guidance.
- Issue, PR, and CI/CD lifecycle are driven by the `flowos` CLI (the `flowos-ops` daemon tool),
  not raw `gh`/GitHub Actions — see AGENTS.md → *Tooling, Build & Deploy* and the `flowos-tooling`
  skill for the full command reference.
- Keep module boundaries explicit and tenant-aware by default.
- Prefer event-driven module interaction over direct coupling.

## Local Quality Gates

Stage-based local entrypoint (`./dev.ps1 <stage>`; PowerShell — install `pwsh` if needed):

- `fast` — restore + build only (**no tests**).
- `build` — explicit build stage.
- `test` — build + unit tests, no coverage.
- `coverage` — unit tests + Coverlet XML/HTML report.
- `ci` — build + unit tests + coverage + format check (the full local gate).
- `integration` — `ci` plus container tests (`RequiresContainer`); needs Podman/Docker.
- `e2e` — build + `RequiresE2E` browser tests.
- `setup` — configures `core.hooksPath` to `.githooks`.

**Gates are non-blocking by default.** Pre-commit runs only fast, non-build checks (secret scan,
staged-file formatting, plus warn-only canon/diagram-drift checks); pre-push skips local CI
entirely. The real build+test gate runs on push via the `flowos-ops` daemon pipeline, which
reports a `flowos/ci` status check on the PR — there is no GitHub Actions build/CI workflow in
this repo (deployment and CI are both daemon/CLI-driven, see
`docs/adr/0008-cloud-hosting-and-cloudflare-edge.md`).
Opt in to synchronous local gates with `FLOWOS_HOOK_BUILD=1` (pre-commit runs `fast`) or
`FLOWOS_HOOK_CI=1` (pre-push runs `ci`). Full detail: the `flowos-build` skill.

## License

Licensed under the Apache License, Version 2.0. See [LICENSE](LICENSE).
