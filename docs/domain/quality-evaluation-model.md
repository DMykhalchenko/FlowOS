# Quality Evaluation Model

Trace ID: TRC-GOV-004
Related issues: #131 (Feature), #141 (this task), #119 (Epic)

---

## Purpose

Define the quality evaluation model used by `flowos-github quality evaluate` and `flowos-github release evaluate`: rule categories, gate structure, state machine, pass/fail thresholds, evidence requirements, and output schema.

This model is the specification that drives `EvaluateReleaseQualityOperation` and `EvaluateReleaseReadinessOperation` in `tools/FlowOS.Tools.GitHub/`.

---

## Quality Gate State Machine

Every gate and the overall verdict follows a five-state model:

| State | Symbol | Meaning |
|-------|--------|---------|
| `Passed` | ✅ | All rules in this gate passed with no findings |
| `Warning` | 🟡 | No blocking failures, but findings require acknowledgement |
| `Failed` | 🔴 | One or more blocking findings — gate blocks release or merge |
| `ManualVerificationRequired` | 🔵 | Input report not provided, or a finding requires human judgment before a verdict can be assigned |
| `SkippedWithJustification` | ⬜ | Gate explicitly skipped with a recorded human justification |

**Overall verdict derivation (precedence order):**

1. Any gate `Failed` → overall `Failed`
2. Any gate `ManualVerificationRequired` (and no `Failed`) → overall `ManualVerificationRequired`
3. Any gate `Warning` (and no `Failed` or `MVR`) → overall `Warning`
4. All gates `Passed` → overall `Passed`

---

## Quality Evaluation Dimensions

`flowos-github quality evaluate` evaluates three gates. Each gate consumes a pre-generated report as input.

### Gate 1 — Backlog Drift

**Input:** drift report from `flowos-github drift detect --json-out <path>`

**Rule categories:**

| Category | State | Threshold |
|----------|-------|-----------|
| `FlowOSDriftSeverity.Error` findings | `Failed` | Any error = gate fails |
| `FlowOSDriftSeverity.Warning` findings | `Warning` | Any warning = gate warns |
| No drift report provided | `ManualVerificationRequired` | — |
| No findings | `Passed` | — |

**Evidence requirement:** drift report JSON at `--drift <path>`. If omitted, gate is `ManualVerificationRequired`.

---

### Gate 2 — Release Readiness

**Input:** release readiness report from `flowos-github release evaluate --out <path>`

**Rule categories:**

| Category | State | Threshold |
|----------|-------|-----------|
| `ReleaseVerdict.NotReady` | `Failed` | Blocking items present |
| `ReleaseVerdict.NeedsReview` | `Warning` | Warning items present, no blockers |
| `ReleaseVerdict.Ready` | `Passed` | No findings |
| No report provided | `ManualVerificationRequired` | — |

**Blocking items (from `EvaluateReleaseReadinessOperation`):**

| Category | Rule |
|----------|------|
| `OpenIssue` | Issue in milestone is open and not `Done` |
| `TrcTbd` | Issue has unresolved `TRC-TBD` trace ID |
| `BlockedIssue` | Issue carries `status:blocked` label |

**Warning items:**

| Category | Rule |
|----------|------|
| `NoTraceId` | Issue has no `Trace IDs:` field at all |
| Drift warnings | Warnings from drift report (when `--drift` passed) |

**Evidence requirement:** release readiness report JSON at `--release-readiness <path>`. If omitted, gate is `ManualVerificationRequired`.

---

### Gate 3 — PR Evidence

**Input:** PR evidence report from `flowos-github pr evidence --pr <N> --out <path>`

**Rule categories:**

| Category | State | Threshold |
|----------|-------|-----------|
| `ManualOnly` findings in PR evidence | `ManualVerificationRequired` | Any manual-only finding |
| `PendingConfirm` findings in PR evidence | `Warning` | Any pending-confirm finding |
| No evidence report provided | `ManualVerificationRequired` | — |
| No findings | `Passed` | — |

**Evidence requirement:** PR evidence JSON at `--pr-evidence <path>`. If omitted, gate is `ManualVerificationRequired`.

---

## Release Readiness Gates (from `release evaluate`)

`flowos-github release evaluate` is a pre-condition for quality evaluation. It evaluates four blocking gates and one optional drift gate against a milestone snapshot.

| Gate | Category | Blocking |
|------|----------|---------|
| NoOpenIssues | All milestone issues closed or `Done` | Yes |
| NoTrcTbdTraceIds | No `TRC-TBD` in any milestone issue | Yes |
| NoBlockedIssues | No `status:blocked` in milestone | Yes |
| IssuesInClosedMilestones | No open issues in closed milestone | Yes |
| DriftErrors | Drift `Error` findings (requires `--drift`) | Warning only |

**Verdict:**

| Verdict | Condition | Exit code |
|---------|-----------|-----------|
| `Ready` | All gates pass, no warnings | `0` |
| `NeedsReview` | All gates pass, warnings present | `0` |
| `NotReady` | Any blocking gate failed | `1` |

---

## Severity and Weighting Model

Quality evaluation does not use numeric scoring. It uses a **categorical severity model** — the most severe finding across all gates determines the overall verdict.

| Severity | Weight | Effect |
|----------|--------|--------|
| `Error` / `Failed` | Highest | Blocks release; overall verdict = `Failed` |
| `ManualVerificationRequired` | Second | Blocks automation; overall verdict = `ManualVerificationRequired` |
| `Warning` | Third | Surfaced in report; overall verdict = `Warning` |
| `Info` / `Passed` | Lowest | No effect on verdict |

**Rationale:** categorical precedence is simpler and more predictable than numeric scoring for CI gate decisions. A single blocking error always fails the gate regardless of how many passing rules exist.

---

## Evidence Requirements

Before `flowos-github quality evaluate` can produce a fully `Passed` verdict, all three input reports must be present:

| Report | Command to generate | Flag |
|--------|--------------------|----|
| Drift report | `flowos-github drift detect --json-out <path>` | `--drift <path>` |
| Release readiness report | `flowos-github release evaluate --snapshot <path> --milestone <name> --out <path>` | `--release-readiness <path>` |
| PR evidence report | `flowos-github pr evidence --pr <N> --out <path>` | `--pr-evidence <path>` |

A missing report always produces `ManualVerificationRequired` for that gate — it does not default to `Passed`.

---

## Output Schema

`flowos-github quality evaluate` produces a `QualityReport`.

```
QualityReport {
  OverallVerdict:  QualityGateState   // Passed | Warning | Failed | ManualVerificationRequired
  Gates: [
    {
      Gate:            string          // "BacklogDrift" | "ReleaseReadiness" | "PrEvidence"
      State:           QualityGateState
      Description:     string          // human-readable summary
      SourceArtifact:  string | null   // path to the input report consumed
    }
  ]
  Findings: [
    {
      Gate:            string
      State:           QualityGateState
      Category:        string          // e.g. "OpenIssue", "TrcTbd", "ManualOnly"
      Detail:          string          // specific finding message
      SourceArtifact:  string | null
    }
  ]
}
```

**Exit codes:**

| Code | Meaning |
|------|---------|
| `0` | `Passed` or `Warning` — no blockers |
| `1` | `Failed` or `ManualVerificationRequired` — action required |

---

## Usage

```sh
# 1. Export snapshot
flowos-github state export --out .tmp/flowos/state/github-state.json --project "FlowOS Roadmap"

# 2. Generate input reports
flowos-github drift detect \
  --json-out .tmp/flowos/reports/drift.json

flowos-github release evaluate \
  --snapshot .tmp/flowos/state/github-state.json \
  --milestone "M5 - Practitioner Platform" \
  --out .tmp/flowos/reports/release-readiness.json

flowos-github pr evidence \
  --pr <N> --out .tmp/flowos/reports/pr-evidence.json

# 3. Run quality evaluation
flowos-github quality evaluate \
  --drift        .tmp/flowos/reports/drift.json \
  --release-readiness .tmp/flowos/reports/release-readiness.json \
  --pr-evidence  .tmp/flowos/reports/pr-evidence.json \
  --out          .tmp/flowos/reports/quality-report.json
```
