# FlowOS — Agent Instructions

Instructions for Claude Code and other AI agents working with the FlowOS repository.

## Repository Overview

FlowOS is a modular .NET 10 SaaS platform for yoga and wellness studio management. The architecture uses DDD, vertical slices, and CQRS. Each business module is independently bounded and must not reference sibling modules directly.

**Technology stack:** .NET 10 · C# · PostgreSQL · Podman · xUnit · GitHub Projects v2

## General Rules

* Make only high-confidence changes. When uncertain about a module boundary or domain invariant, ask rather than guess.
* Never reference one module's internals from another. Cross-module communication goes through domain events or explicit contracts only.
* Every entity and aggregate must implement `ITenantOwned` — tenancy is a hard invariant across all modules.
* Domain errors are signalled via `InvalidOperationException` with a dot-namespaced message key (e.g. `"booking.class_is_full"`). Never throw generic exceptions from domain logic.
* Never add business logic to infrastructure or application layers that belongs in the domain.
* Never commit commented-out code. Delete it.
* Do not add features, abstractions, or error handling beyond what the current task requires.

## Build

```sh
# Fast check — build + unit tests (run before every commit; pre-commit hook does this automatically)
./dev.ps1 fast

# Full CI — build + all tests + coverage + format check
./dev.ps1 ci

# Build the GitHub automation tool only
dotnet build tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj -c Debug --nologo
dotnet test tools/FlowOS.Tools.GitHub.Tests/FlowOS.Tools.GitHub.Tests.csproj -c Debug --nologo
```

Always run `./dev.ps1 fast` before proposing a commit. If the pre-commit hook fails, fix the issue — never use `--no-verify`.

## Testing

* Tests live in `tests/Unit/<Module>/` (domain unit tests) and `tests/Integration/<Module>/` (integration tests).
* Use xUnit. Test class names are `<AggregateOrService>Tests`. Method names describe the scenario: `MarkPresent_IsIdempotentOnRepeat`.
* Domain unit tests must be synchronous when possible. Do not use mocking frameworks — test domain logic through real aggregates.
* Do not emit "Arrange", "Act", "Assert" comments.
* Every new domain behaviour must have a unit test before the PR is opened.
* Never leave a newly added test commented out or `[Skip]`-ed without a tracking issue.
* Architecture tests (`tests/Architecture/`) enforce module boundaries — run them when adding new project references.

## Code Conventions

* File-scoped namespace declarations. One type per file.
* Use `is null` / `is not null` instead of `== null` / `!= null`.
* Declare variables non-nullable. Check for `null` only at system boundaries (user input, external APIs).
* Trust the C# null annotations — do not add null checks when the type system says a value cannot be null.
* Prefer `readonly record struct` for value objects, `sealed record` for domain events.
* `private` fields before constructors. `public` members after constructors.
* Pattern matching and switch expressions over chains of `if`/`else if`.
* Use `nameof` instead of string literals when referring to member names.
* Apply formatting rules from `.editorconfig`. `dotnet format` enforces them — the CI `format` step blocks the build if violated.

## Code Comments

* Default: no comments. A well-named type or method is self-documenting.
* Do comment: hidden constraints, concurrency hazards, workarounds for upstream bugs, non-obvious invariants, and intentional deviations from the obvious approach.
* Include a `// Workaround: <description> — remove when <condition>` comment with an issue link when code works around an external bug.
* Do not restate what the code does. `// Set timeout` above a timeout assignment adds no value.

## Domain Architecture

* `src/BuildingBlocks/` — shared kernel. Only primitives, `TenantId`, and cross-cutting contracts live here. No business logic.
* `src/Modules/<Name>/` — one bounded context per module, split into Domain / Application / Infrastructure layers.
* `src/Web/` — composition root and host. No business logic.
* Domain layer has zero infrastructure dependencies. Application layer orchestrates; domain layer decides.
* Aggregate roots raise domain events via a `DomainEvents` collection. Infrastructure dispatches them after persistence.
* Value objects are immutable. Aggregates enforce all invariants; application layer must not bypass domain logic.

## GitHub Process Automation — CLI-First Rule

`FlowOS.Tools.GitHub` (`tools/`) is the single source of all GitHub and process automation. Workflows are thin runners that call CLI commands. Never add inline JavaScript, PowerShell scripts, or raw `gh api graphql` calls for process logic.

### Install the CLI tools

Publish both `flowos-github` and `flowos-context` to `.flowos-tooling/bin/` and activate them for the current shell session:

```powershell
# One-time publish (or re-publish after tool changes):
./dev.ps1 tools

# Activate in the current session — adds .flowos-tooling/bin/ to $PATH:
. ./scripts/tooling/activate.ps1
```

After activation, commands work without a full path:

```sh
flowos-github --help
flowos-context --help
```

Config defaults (owner, repo, project, file paths) are in `scripts/github/flowos-github.config.json`.

### Developer workflow commands

```sh
# Start work on an issue — creates branch <prefix>/slug-N and a git commit template
flowos-github work start --issue <N>         # canonical: branch + work context artifact
flowos-github dev start --issue <N>          # fallback: branch only

# Finish work and open PR — validates git state, pushes branch, opens PR
flowos-github work finish --issue <N>        # canonical path

# Open a PR with body pre-populated from issue context (scope, AC, trace IDs)
flowos-github pr open --issue <N>            # fallback when work finish cannot run
```

Branch naming: `<prefix>/<slug>-<issue-number>` where prefix = `task|feat|fix|chore|epic` based on issue type label.
Never call `gh pr create` directly — always use `work finish` or `pr open`.
Full PR automation rules: `docs/process/project-management/github-pr-automation.md`

### CI commands (called from workflows — do not call manually unless debugging)

```sh
# Validate PR body — exit 0 (pass) or 2 (missing sections). Used in pr-ci.yml.
flowos-github pr validate --pr <N>

# Sync issue metadata — applies SafeToApply fixes, posts advisory comment. Used in issue-process.yml.
flowos-github issue sync --issue <N> --project "FlowOS Roadmap"
```

### Backlog governance commands

```sh
flowos-github state export                        # read-only GitHub snapshot
flowos-github drift detect                        # read-only report
flowos-github drift plan                          # classify findings
flowos-github relation repair                     # dry-run
flowos-github relation repair --apply --confirm   # apply
flowos-github backlog normalize                   # full report, no mutations
flowos-github process audit
flowos-github project sync --dry-run              # preview deterministic project sync
flowos-github project sync                        # apply supported project sync behavior
flowos-github backlog sync --dry-run              # preview bulk metadata sync
flowos-github backlog sync                        # apply bulk metadata sync (also via metadata-sync.yml workflow_dispatch)
flowos-github backlog sync --include-closed       # include closed issues in sync scope
```

Use `.tmp/flowos/state/github-state.json` when present as the local GitHub state snapshot before querying live GitHub. Respect snapshot warnings: Project item details, pull requests, or native sub-issue relations are incomplete only when the current snapshot reports that specific partial-export warning. Body-mirror parent relations are fallback evidence only; GitHub Relations/Sub-issues remain canonical.

### Safety classification — every CLI finding is one of

| Class | Meaning | Applied |
|-------|---------|---------|
| `SafeToApply` | Deterministic, non-destructive, reversible | Automatically in the same pass |
| `RequiresConfirm` | Safe but consequential | Only with `--confirm` flag |
| `ManualOnly` | Requires human judgment | Never auto-applied; reported only |

Exit codes: `0` = clean, `1` = tool error, `2` = findings remain.

### Extending the tool

1. New operation in `tools/FlowOS.Tools.GitHub/Operations/` using `ProcessPipeline` (`Pipeline/ProcessPipeline.cs`).
2. Classify each finding with `ProcessFindingClass`.
3. Add CLI command in `Cli/Commands/` and register in `Program.cs`.
4. Wire in the relevant workflow step.
5. Add unit tests covering classify and apply logic.
6. Never put process logic in workflow YAML.

## GitHub Issue and PR Workflow

### Issue requirements (enforced by `issue-process.yml`)

All issues need: `type:*` label, `priority:P*` label, milestone, parent relation (for Feature/Task/Bug).

| Type | Additional required fields |
|------|---------------------------|
| Epic | `Trace Scope:`, `Coverage Goal:` |
| Feature | `Parent relation: #N`, `Trace IDs:`, `Invariants Covered:`, `Events Affected:` |
| Task | `Parent relation: #N`, `Trace IDs:`, `Command/Query Scope:` |
| Bug | `severity:S*` label, `Regression Test Needed:` |

### PR requirements (enforced by `pr-ci.yml` via `flowos-github pr validate`)

Required PR body sections (from `.github/pull_request_template.md`):
- `## Summary`, `## Related Issues`, `## Scope / Impact`, `## Validation`, `## Traceability`, `## Notes`
- `Trace IDs:` line under Traceability
- `Commands run / reason not run:` line under Validation
- `Closes #N` or `Related: #N` linked issue reference

Use `flowos-github pr open --issue <N>` to generate a correctly-structured body.

## Config Files — Source of Truth for Automation

GitHub is a **projection** of these files. Never treat GitHub as the source of truth.

| Artifact | Owner | Purpose |
|----------|-------|---------|
| `tools/FlowOS.Tools.GitHub/Defaults/*.cs` | Tool code | **Canonical** label taxonomy, milestone roadmap, project field schema |
| `scripts/github/flowos-github.config.json` | Repo config | CLI defaults (owner, repo, project); override via `FLOWOS_REPO_OWNER`, `FLOWOS_REPO_NAME`, `FLOWOS_PROJECT_NODE_ID`, `FLOWOS_PROJECT_TITLE` env vars |
| `scripts/github/backlog-map.flowos.json` | Bootstrap seed only | One-time parent/child issue hierarchy seed; GitHub native relations are canonical after seeding |
| `.github/pull_request_template.md` | Repo config | PR body contract (source for `pr validate` and `pr open`) |
| `.github/ISSUE_TEMPLATE/*.yml` | Repo config | Required fields per issue type |

`scripts/github/label-taxonomy.flowos.json`, `milestones.flowos.json`, and `project-fields.flowos.json` are **optional override shims only** — the tool uses tool-embedded defaults when they are absent. Do not treat them as long-term sources of truth.

Use generated artifacts in `.tmp/flowos/` as evidence and routing inputs, not as replacement policy. For example, `github-state.json` can show current open issue/label/milestone state, while `Defaults/*.cs` and the process docs decide what state is correct.

## Mutation Safety Rules

1. Never mutate GitHub without an explicit `--apply --confirm` sequence preceded by a dry-run review.
2. No scheduled workflow may call mutation commands (except stale `status:needs-info` removal in `flowos-governance-audit.yml`).
3. `ManualOnly` findings are never auto-applied — surface them and stop.
4. Destructive operations (label deletion, issue deletion) require a dedicated PR with zero-usage evidence.
5. All auto-applied mutations are audited to `.flowos-tooling/audit.json`.

## Trust These Instructions

These instructions reflect the current repository state. Only search for additional context if:
1. You encounter an error not covered here.
2. The instructions appear inconsistent with code you can read directly.

For most development tasks — domain features, tests, GitHub automation — these instructions plus reading the relevant module code are sufficient.
