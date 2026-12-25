# Contributing to FlowOS

**English** · [Українська](CONTRIBUTING.uk.md) — the English text governs; the Ukrainian one is a translation.

Thanks for your interest in FlowOS. This document covers the mechanics of getting a
change built, tested, and reviewed — for the rules governing the code itself
(architecture, domain modeling, testing, code style), see [`AGENTS.md`](AGENTS.md),
the canonical rule source for every contributor, human or AI.

## Prerequisites

- .NET 11 SDK (see [`global.json`](global.json) for the exact version)
- PowerShell 7 (`pwsh`) — every `./dev.ps1` stage is a PowerShell script; CI runs the version pinned at the top of `dev.ps1`
- Node.js (stylelint and eslint; CI runs the version in `.nvmrc`) and Python with `pipx` or `uv` (yamllint and ruff; CI runs the version in `.python-version`); `./dev.ps1 setup` installs the tools themselves
- PostgreSQL (for integration tests — see below)
- Podman (for containerized local runs; see [`docs/architecture/deployment.md`](docs/architecture/deployment.md))

You do **not** need the `flowos` CLI. It is the maintainers' tool, and `AGENTS.md` mentions it often;
everything below works without it. If you work with an AI agent in your fork: open the pull request with
`gh pr create` and the template, not `flowos pr open`, and skip the steps about the team chat and access
grants. The repository's agent hooks that guard those commands have nothing to stop in a fork.

## Your first contribution

1. Fork the repository on GitHub and clone your fork.
2. Run `./dev.ps1 setup` once. It points git at the repository's hooks (`.githooks`: a secret scan and
   formatting of staged files before each commit) and installs the lint tools into `.flowos-tooling/bin`
   and your user profile — no `sudo`.
3. Create a branch (see *Branch naming* below), make the change, and run `./dev.ps1 fast` and the tests.
4. Commit with `git commit -s` (see *Contributor sign-off* below).
5. Push to your fork and open a pull request against `main`. The description starts from the template; fill
   in every section.

Three checks run on your pull request in GitHub: `ci` (lint, build and tests), `dco` (every commit signed
off) and `pr-body` (the description follows the template). A maintainer may need to approve the first run
for a new contributor.

## Build and test

```powershell
./dev.ps1 fast   # restore + build, no tests
./dev.ps1 test   # build + the test suites
./dev.ps1 ci     # the local mirror of the `ci` check: lint, audit, strict build, tests, format, secret scan
```

Before opening a PR, run the tests — `./dev.ps1 test`, or directly, without the container-backed suites:

```powershell
dotnet test --solution FlowOS.sln --filter "Category!=RequiresContainer&Category!=RequiresE2E&Category!=RequiresDocker" --ignore-exit-code 8
```

Tests requiring a running container (`Category=RequiresContainer`) run via
`./dev.ps1 integration`; `./dev.ps1 ci` includes them only when it finds a container runtime, and
prints which case it took. Tests requiring a live browser (`Category=RequiresE2E`) run via
`dotnet test --filter "Category=RequiresE2E"` and are in no gate.

Formatting is enforced by `.editorconfig` via `dotnet format` — the CI `format`
step blocks the build if violated. Run `dotnet format` locally before committing if
in doubt.

## Branch naming

`<prefix>/<slug>-<issue-number>`, where `prefix` is `task`, `feat`, `fix`, `chore`,
or `epic` depending on the change's nature. Reference the issue you're addressing
in the branch name and the PR description (`Closes #N` or `Related: #N`).

## Contributor sign-off (DCO)

Every commit must carry a `Signed-off-by` trailer — add `-s` to your commit:

```
git commit -s
```

This certifies the [Developer Certificate of Origin](DCO.md): that you wrote the contribution
or otherwise have the right to submit it under this project's license. It is enforced
mechanically — a PR with an unsigned commit fails the `dco` check and cannot merge.

DCO is the only thing you sign: FlowOS has no CLA and asks for no transfer of rights (DEC-437).
Your contribution to the kernel stays yours and stays Apache 2.0. [`DCO.md`](DCO.md) explains
what the sign-off does and does not cover.

## Pull requests

Follow the current [PR template](.github/pull_request_template.md) — body sections
`Summary`, `Related Issues`, `Scope / Impact`, `Validation`, `Traceability`, `Notes`
are all required, along with a `Trace IDs:` line and a `Commands run / reason not
run:` line documenting what you actually verified. The `pr-body` check reads the description on every edit and
names what is missing; `N/A` with a reason is a valid value.

A PR is done when it meets the [Definition of Done](docs/process/definition-of-done.md):
build passes (or the reason is stated), relevant tests are added/updated and run,
tenant and module boundaries are respected, documentation is updated when behavior
or architecture changes, and — for any change that alters runtime behavior — it was
verified against a live database with a real action taken, not only a screenshot.

## UI changes

A change to a `.razor`, `.css` or `.js` file under `src/Web/` starts from an approved board: find the route or
component in [`docs/ui/redesign/board-index.md`](docs/ui/redesign/board-index.md). If the board is missing, ask
in the issue before writing markup. The PR description then carries two lines, and the `pr-body` check asks for
them:

```
Board: Settings.html, DeskSettings.html
Table: #8226 · /settings · <state of that row in issue #8226>
```

`Table: none - <component>` when no route changes; `Board: N/A - <reason>` when no pixel changes. Attach
screenshots at 390 and 1440 px.

## Code conventions

File-scoped namespaces, one type per file, `is null`/`is not null` over `==
null`/`!= null`, pattern matching over `if`/`else if` chains, `nameof` instead of
string literals for member names. The full list is in [`AGENTS.md`](AGENTS.md) →
*Code Conventions*.

## Architecture

FlowOS is a modular monolith using practical DDD, CQRS, and domain events. Before
any non-trivial domain or module-boundary change, read
[`AGENTS.md`](AGENTS.md) → *Architecture Rules* — it covers bounded contexts,
aggregate design, tenant invariants, and the module dependency diagrams that
document (and test-enforce) the boundaries between `src/Modules/*`.

## Security

Do not open a public issue for a security vulnerability — see [`SECURITY.md`](SECURITY.md).

## Code of conduct

Participation in this project is governed by our [Code of Conduct](CODE_OF_CONDUCT.md).
