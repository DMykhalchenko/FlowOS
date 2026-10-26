# Developer Workflow

## Purpose

Define the expected day-to-day FlowOS implementation workflow with testing and quality-gate expectations.

## Standard Flow

1. Confirm issue readiness and process metadata.
2. Implement small, vertical, bounded changes.
3. Run local quality gates.
4. Update docs when behavior/contracts/policy change.
5. Open PR with required metadata, testing evidence, and traceability.

## Pre-Implementation Checks

- Issue has milestone, type/priority/domain labels, and required body fields.
- Parent relation is set for Feature/Task issues.
- Scope aligns with module boundaries and tenant/security constraints.

## Implementation and Testing Expectations

- Follow `docs/architecture/testing-strategy.md`.
- Add/update tests in owning layer.
- Explicitly include tenant isolation tests for critical tenant-owned flows.
- Include invariant/event/command-query-oriented tests when relevant.

## Local Quality Gate

**Gates are non-blocking by default** (see `AGENTS.md` → *Implementation Lifecycle*): the pre-push
hook skips local CI, and build + tests run on push via the daemon pipeline, which reports the
`flowos/ci` check on the PR. Opt in to a synchronous local run with `FLOWOS_HOOK_CI=1` (pre-push
`pwsh ./dev.ps1 ci`) or run it by hand before pushing:

- build succeeds;
- relevant tests pass;
- coverage collection runs for non-trivial changes (`pwsh ./dev.ps1 coverage`);
- warnings/errors are reviewed;
- no documentation drift for changed behavior/policy.

For container-related changes, run Podman smoke checks when Podman is available:

- `podman build --file Containerfile --tag flowos-web:local-smoke .`
- `podman-compose -f compose.yaml config`

## Secret Scanning (pre-commit + CI)

**Pre-commit is the fast feedback loop; the `secrets` CI step is the enforcement.** The pre-commit
hook's **first** step scans staged changes for sensitive data with
[`gitleaks`](https://github.com/gitleaks/gitleaks) (`gitleaks protect --staged`). A commit is
**blocked** when a secret is matched; the finding prints the file, line, and rule. This is a
fail-closed gate: if gitleaks is missing, the hook stops and tells you to run `./dev.ps1 setup`. But a
client-side hook is a courtesy, not a gate — a fresh clone that never ran `./dev.ps1 setup` has no
`core.hooksPath` configured and no scan at all, and any path that never runs a local commit (a direct
push, a merge from another tool) skips the hook entirely. The repo forbids `--no-verify` absolutely,
which only makes sense if the rule is actually unbypassable — and that requires a server-side gate
(FlowOS#4208).

The `secrets` CI step (flowos-ops#1277-adjacent pipeline infrastructure, `SecretScanTool`) runs
`gitleaks detect --no-git --source . -c .gitleaks.toml` against the checked-out tree and blocks the
merge on a match, using the **same** `.gitleaks.toml` as the pre-commit hook so the two surfaces cannot
disagree. `--no-git` scopes the CI scan to the tree at HEAD — the same content the pre-commit hook
already covers — not the full commit history; scanning history is a separate, unmade decision.

- **Dependency:** `gitleaks` (pinned version, matching the CI step's pinned image tag).
  `./dev.ps1 setup` downloads the local binary into `.flowos-tooling/bin/` for the current OS/arch — no
  system package manager or admin rights needed.
- **Rules:** the gitleaks default ruleset (PEM private keys, cloud-provider keys, bearer/API tokens)
  plus a FlowOS connection-string-password rule. Configured in `.gitleaks.toml` at the repo root.
- **Placeholders pass:** empty values, `***`, `<…>`, `REPLACE_ME`/`CHANGEME`, `your_*_here`, the local
  dev credential (`flowos_dev`), `.env.example`, and `*.example` files are allowlisted and never block.
- **False positive?** Add a scoped `paths`/`regexes` entry to the allowlist in `.gitleaks.toml` rather
  than bypassing the hook. **Never** use `--no-verify`. Rotate any credential that was real and staged.

## Pull Request Expectations

Use `.github/pull_request_template.md` and include:

- exact closing issue link;
- commands run and results;
- traceability block (`Trace IDs`, invariants, events, tests updated);
- risk/rollback notes.

## Coverage and Governance Notes

- Coverage thresholds may be advisory or blocking depending on rollout stage.
- Even during advisory stage, missing test evidence is not acceptable for non-trivial changes.

## References

- `docs/architecture/testing-strategy.md`
- `docs/process/quality-gates.md`
- `docs/process/local-tooling-environment.md`
- `docs/process/cloud-agents.md` — running Claude Code in a cloud VM: what works, what is forbidden
- `docs/process/definition-of-done.md`
- `docs/process/project-management/pm-operating-instructions.md`
