# Contributing to FlowOS

**English** · [Українська](CONTRIBUTING.uk.md) — the English text governs; the Ukrainian one is a translation.

Thanks for your interest in FlowOS. This document covers the mechanics of getting a
change built, tested, and reviewed — for the rules governing the code itself
(architecture, domain modeling, testing, code style), see [`AGENTS.md`](AGENTS.md),
the canonical rule source for every contributor, human or AI.

## Prerequisites

- .NET 10 SDK (see [`global.json`](global.json) for the exact version)
- PostgreSQL (for integration tests — see below)
- Podman (for containerized local runs; see [`docs/architecture/deployment.md`](docs/architecture/deployment.md))

## Build and test

```powershell
./dev.ps1 fast   # restore + build, no tests
./dev.ps1 test   # build + the test suites
./dev.ps1 ci     # the local mirror of the `ci` check: lint, audit, strict build, tests, format, secret scan
```

Before opening a PR, run the tests — `./dev.ps1 test`, or directly, without the container-backed suites:

```powershell
dotnet test FlowOS.sln --filter "Category!=RequiresContainer&Category!=RequiresE2E&Category!=RequiresDocker"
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

The DCO is an interim bridge, not the final instrument: FlowOS's open-core plan
([Epic #1080](https://github.com/DMykhalchenko/FlowOS/issues/1080)) calls for a
lawyer-drafted constitutional CLA that additionally secures the right to transfer governance
of the kernel to a future community civic organisation. [`DCO.md`](DCO.md) explains what the
DCO does and does not cover, and how a DCO-signed contribution relates to that later CLA.

## Pull requests

Follow the current [PR template](.github/pull_request_template.md) — body sections
`Summary`, `Related Issues`, `Scope / Impact`, `Validation`, `Traceability`, `Notes`
are all required, along with a `Trace IDs:` line and a `Commands run / reason not
run:` line documenting what you actually verified.

A PR is done when it meets the [Definition of Done](docs/process/definition-of-done.md):
build passes (or the reason is stated), relevant tests are added/updated and run,
tenant and module boundaries are respected, documentation is updated when behavior
or architecture changes, and — for any change that alters runtime behavior — it was
verified against a live database with a real action taken, not only a screenshot.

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
