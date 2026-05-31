# GitHub Workflow Simplification Roadmap

**Date:** 2026-05-31
**Related:** #183, #180
**Based on:** `github-workflow-policy-audit.md`
**Status:** Wave 1 complete (2026-05-31). Wave 2 blocked on OD-4.

---

## Operating Model (reminder)

```text
Workflow  →  collects state / publishes report / artifact
Human/AI  →  reviews report / plans changes
flowos-github  →  applies explicitly approved changes only
```

Scheduled workflows: report-only.
Mutations: `workflow_dispatch` only, with explicit `--apply --confirm`.
Blocking checks: build / test / security / process guard only.

---

## Wave 1 — Low-Risk Improvements ✅ Complete (2026-05-31)

### W1-1: Pin `actions/github-script` SHA in `issue-process-guard.yml` ✅

- Pinned to `ed597411d8f924073f98dfc5c65a23a2325f34cd # v8`.
- Also pinned `issue-process-feedback.yml` (same action, same risk, same PR).

### W1-2: Pin `actions/checkout@v4` SHA in `podman-smoke.yml` ✅

- Pinned to `34e114876b0b11c390a56381ad16ebd13914f8d5 # v4`.

### W1-3: Fix `issue-process-feedback.yml` comment indentation ✅

- Replaced template literal with array join — eliminates leading whitespace in posted comments.

### W1-4: Add `dotnet test` step to `flowos-governance-audit.yml` ✅

- Added `dotnet test tools/FlowOS.Tools.GitHub.Tests/... --configuration Release --nologo -v minimal`.
- Step placed between Publish and Run governance audit.
- Fails fast if tool tests regress before audit runs.

---

## Wave 2 — Scope Adjustments (minor behavior change, low risk)

**Target:** After Wave 1 is merged. Requires owner decision on one item.

### W2-1: Scope `### Project` requirement in `issue-process-feedback.yml`

**Decision OD-4 required first.**

- Current: The workflow requires `### Project` section in all issue types, triggering `status:needs-info` on governance/epic issues that don't use the full process template.
- Options:
  - A: Exclude `[Epic]` issues from `### Project` requirement (narrowest change)
  - B: Require `### Project` only when issue was opened via an ISSUE_TEMPLATE with a `project` field
  - C: Keep current behavior and update all governance issue templates to include `### Project`
- Recommendation: **Option A** — minimum change, fixes false positives on existing governance issues.
- Risk: Low — reduces noise without weakening process enforcement.

### W2-2: Apply-only on `opened` in `issue-process-feedback.yml`

- Current: Adds `status:needs-info` on `opened`, `edited`, and `reopened`.
- Fix: Add `status:needs-info` only on `opened`; keep removal on any event.
- Why: Adding the label on every `edited` event creates noise when owners are actively improving an issue.
- Risk: Low — label is still removed when the issue becomes complete.

---

## Wave 3 — Optional: Apply Workflow Entry Points

**Target:** After policy is stable and `flowos-github` apply commands are tested locally.

### W3-1: Create `workflow_dispatch`-only apply workflow

A new workflow `flowos-apply.yml` with `workflow_dispatch` trigger and explicit inputs:

```yaml
on:
  workflow_dispatch:
    inputs:
      operation:
        description: 'Apply operation'
        required: true
        type: choice
        options:
          - relation-repair
          - label-sync
          - milestone-normalize
      confirm:
        description: 'Type CONFIRM to proceed'
        required: true
        type: string
```

The workflow validates `confirm == "CONFIRM"` before running the apply command.

- Why: Provides a safe, auditable entry point for mutation commands without requiring local CLI setup.
- Risk: Medium — adds mutation capability to GitHub Actions. Requires `issues: write` and careful permission scoping.
- **OD-5 required before implementation.**

---

## Wave 4 — Retirement (deferred)

These are not planned for the current pass. Document for future reference.

### W4-1: Retire `issue-process-guard.yml` when feedback workflow is sufficient

- The guard (`issue-process-guard.yml`) fails the check but never posts a comment; the feedback workflow (`issue-process-feedback.yml`) posts a comment but doesn't fail the check.
- These two workflows serve overlapping purposes with different output modes.
- Long-term: merge into a single workflow that both fails the check AND posts a comment.
- **Prerequisite:** Both workflows behave correctly and consistently after Wave 2 changes.

### W4-2: Retire PowerShell thin launchers when CLI is the default entry point

- Once `flowos-github` is available as a system-installed tool via `Install-FlowOSGitHubCli.ps1`, the thin launcher scripts (`Export-FlowOSGitHubState.ps1`, `Test-FlowOSBacklogDrift.ps1`, etc.) become redundant.
- Retire after all workflow and doc references are updated to use `flowos-github` directly.

---

## Implementation Order

| Wave | Items | Effort | Risk | Prerequisite |
| ---- | ----- | ------ | ---- | ------------ |
| 1 | W1-1, W1-2, W1-3, W1-4 | Low | None | None |
| 2 | W2-1 (OD-4), W2-2 | Low | Low | OD-4 decision |
| 3 | W3-1 | Medium | Medium | OD-5 decision + stable apply commands |
| 4 | W4-1, W4-2 | Low | Low | Wave 2 stable + script migration complete |

---

## No Workflow Deletions in This Pass

No workflows are deleted or disabled in this roadmap pass.
Wave 4 retirements require explicit owner review and a separate PR.
