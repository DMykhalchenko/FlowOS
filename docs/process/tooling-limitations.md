# Tooling and Execution Limitations

## Purpose

Capture practical tooling/runtime limitations that affect delivery flow, and define expected fallback behavior.

## Scope

This document covers execution limitations in local automation, CI-adjacent automation, and GitHub project/issue operations.

## Current Known Limitations

1. Network-restricted execution contexts may block GitHub API/CLI operations by default.
2. Some tasks require explicit escalation/approval before `gh` or remote API calls succeed.
3. Long batched automation commands may time out and need smaller idempotent retries.
4. MCP/plugin capability for issue/project mutation may be unavailable in some sessions; CLI fallback is required.
5. CLI output schemas can differ between commands (`issue`, `project`, `item-list`) and require command-specific parsing.

## Required Fallback Behavior

When a preferred automation path is unavailable:

1. Use the best available supported path (`gh` CLI over manual UI work when possible).
2. Keep operations idempotent (safe to re-run).
3. Apply changes in small batches to reduce timeout risk.
4. Verify post-conditions explicitly (labels, milestones, links, project fields).
5. Record limitations and workaround in PR/issue notes when they affected execution.

Relation-specific fallback rules:

1. Preferred relation mutation paths are GitHub UI, `gh` CLI, or GitHub API.
2. If relation mutation is unavailable in the current MCP/plugin session, record the limitation and provide exact manual UI or CLI steps to execute later.
3. Do not treat issue body links as canonical hierarchy when relation mutation is blocked; defer relation mutation and track it explicitly.

## Required Automation Response

Rules:

1. Repeated GitHub operations must be wrapped in scripts/modules.
2. Scripts must support dry-run / `-WhatIf` where mutation is possible.
3. Scripts must verify post-conditions after mutation.
4. Scripts must not trust exit code alone for GraphQL / Project relation operations.
5. `.env.example` is the source for local defaults.
6. Codex must prefer wrapper scripts over one-off `gh` / GraphQL commands.
7. Backlog normalization must use repository scripts, not ad-hoc GitHub CLI or UI commands.
8. If Project v2 or relation mutation is unavailable, scripts must print manual steps.
8. Every planning phase must provide a read-only audit command and a manual fallback checklist.
9. Prefer repository scripts over ad-hoc GitHub manipulation.
10. Repeated planning operations must be implemented as script/module functions.
11. If automation cannot mutate Project fields, return exact manual steps and `manual-verification-required` status.

## Verification Expectations

For GitHub planning updates, verify at minimum:

- issue exists with expected title/type
- expected labels are present
- milestone is assigned
- parent/sub-issue relations are present
- project status/priority/size/domain/risk fields match plan

For relationship updates, additionally verify:

- sub-issue appears under expected parent issue
- project parent/sub-issue fields reflect intended hierarchy
- dependency indicators appear on blocked items (`blocked by` / `blocking`)

## Documentation Rule

If recurring tooling limitations materially affect flow, update this file in the same change as the affected automation/process updates.

## Container Runtime Baseline

1. FlowOS container baseline is Podman and Podman Compose.
2. Docker may be used only as a compatibility path when Podman is unavailable in a specific environment.
3. New automation/workflows must not require Docker-only behavior or Docker-specific assumptions.
4. When container tooling is unavailable locally, document the limitation and rely on CI/manual verification steps.

## Session Notes

### 2026-05-30 - GitHub Project normalization (FlowOS)

Observed limitations and mitigations from live Project normalization:

1. Sandbox/network restriction blocked some `gh` GraphQL calls with socket access errors.
   - Mitigation: rerun required commands with explicit escalation/approval.
2. Large batched `gh` reads timed out.
   - Mitigation: split execution into smaller idempotent batches and retry targeted subsets.
3. GitHub GraphQL connection limit rejected oversized `first` requests.
   - Mitigation: keep `first` within API limits and recompute aggregates from returned pages.
4. Assumed GraphQL issue dependency fields were incorrect for current schema (`blockingIssues`/`blockedByIssues` unavailable).
   - Mitigation: run schema introspection and use canonical fields (`blocking`, `blockedBy`) for this environment.
5. PowerShell here-string formatting errors can break inline GraphQL query execution.
   - Mitigation: enforce strict here-string formatting (`@'` and `'@` on dedicated lines).
6. PowerShell object interpolation mistakes produced invalid GraphQL IDs during relation mutation loops.
   - Mitigation: extract scalar values explicitly before mutation calls.
7. Some mutation scripts emitted stderr while command exit code remained `0`.
   - Mitigation: treat post-condition verification as mandatory; do not trust exit code alone for relation/field mutations.
8. GitHub Actions can validate PR body text but cannot fully prove GitHub Project v2 field correctness without GraphQL/API checks.
   - Mitigation: combine PR checks with explicit project metadata verification (automation where possible, manual fallback where needed).
9. Local git hooks are advisory and can be bypassed.
   - Mitigation: keep CI as the authoritative quality gate.
10. Codex/manual verification statements may lack objective evidence unless metadata and commands are explicit.
   - Mitigation: PR guard and review require concrete metadata values or explicit owner-approved manual verification notes.
11. Project/relations data may be temporarily unavailable in a given runtime session.
   - Mitigation: remain in Planning-Only mode unless owner explicitly waives the verification gap.
12. GitHub Project v2 field unavailability cannot always be resolved during small M0 tooling tasks.
   - Mitigation: when documented M0 fallback applies, do not auto-block execution solely on unavailable Project fields.
13. Missing Project v2 fields can represent warning-level risk rather than blocker-level risk for eligible M0 quality-gate tasks.
   - Mitigation: Codex must report missing fields as warnings (with rationale and fallback reference) instead of blockers when fallback conditions are satisfied.
14. Local quality-gate runs can fail due to inaccessible user-profile NuGet config/lock state.
   - Mitigation: bootstrap repo-local tooling environment (`.flowos-tooling`) and use repo-local NuGet config (`.nuget/NuGet.Config`) for restore/hook execution.
15. In sandboxed sessions, `gh` API calls may fail with socket permission errors even when a token is present.
   - Mitigation: rerun required read-only PM commands with escalation approval, then record both sandbox failure and escalated result as command evidence.
16. `Test-IssueReadiness.ps1` returns non-zero (`1`) for `WARN` states by design, which can look like a command failure in automation logs.
   - Mitigation: treat exit code `1` as warning-state evidence, not execution failure; use command output state (`PASS/WARN/BLOCKED`) as readiness source of truth.
