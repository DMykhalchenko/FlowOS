# Traceability Coverage Model

Trace ID: TRC-DOMAIN-TRACEABILITY-001
Related issues: #129 (Feature), #140 (this task), #119 (Epic)

---

## Purpose

Define the traceability coverage metrics, report schema, release validation rules, and missing trace detection logic used by `flowos-github trace audit` and `flowos-github release evaluate`.

This model is the specification that drives `AuditTraceabilityOperation` and `EvaluateReleaseReadinessOperation` in `tools/FlowOS.Tools.GitHub/`.

---

## Coverage Metrics

Coverage is calculated over all issues whose type can be resolved — `Epic`, `Feature`, `Task`, `Bug`. Issues of type `Unknown` (no `type:*` label and no `[Type]` title prefix) are excluded from all metrics.

| Metric | Field | Description |
|--------|-------|-------------|
| `Total` | `TraceCoverage.Total` | Count of auditable issues (type is resolvable) |
| `WithTraceId` | `TraceCoverage.WithTraceId` | Issues with a valid, non-TBD `Trace IDs:` field |
| `WithTrcTbd` | `TraceCoverage.WithTrcTbd` | Issues where `Trace IDs:` contains `TRC-TBD` |
| `MissingTraceId` | `TraceCoverage.MissingTraceId` | Issues with no `Trace IDs:` field at all |
| `MissingParentRelation` | `TraceCoverage.MissingParentRelation` | Feature/Task/Bug issues with no parent (native or body-mirror) |
| `MissingInvariants` | `TraceCoverage.MissingInvariants` | Feature issues with no `Invariants Covered:` field |
| `MissingEvents` | `TraceCoverage.MissingEvents` | Feature issues with no `Events Affected:` field |
| `MissingCommandQueryScope` | `TraceCoverage.MissingCommandQueryScope` | Task issues with no `Command/Query Scope:` field |

**Coverage percentage** (informational):

```
TraceIdCoverage% = WithTraceId / Total * 100
```

Target: `TraceIdCoverage% = 100` before milestone close. `WithTrcTbd = 0` is a hard gate.

---

## Trace Audit Rules

`flowos-github trace audit` evaluates each auditable issue against the following rules. Rules are applied to the issue body parsed by `TraceBodyParser`.

### TRACE-001 — Missing Trace ID (Blocking)

**Condition:** `Trace IDs:` field is absent or empty.

**Scope:** All issue types except `Unknown`. Epics: field is optional but audited (Epics typically use `Trace Scope:` / `Coverage Goal:` instead — absence is a warning, not a block for Epics).

**Finding severity:** `BlockingError`

**Remediation:** Add `Trace IDs: TRC-<DOMAIN>-<NNN>` to the issue body. Assign a real trace ID from `docs/domain/traceability-matrix.md`. If no matching entry exists, add one to the matrix first.

---

### TRACE-002 — Unresolved TRC-TBD (Blocking)

**Condition:** `Trace IDs:` field contains the string `TRC-TBD` (case-insensitive).

**Scope:** All issue types except `Unknown`.

**Finding severity:** `BlockingError`

**Remediation:** Replace `TRC-TBD` with a real trace ID. Update `docs/domain/traceability-matrix.md` first if the workflow does not yet have an entry. Back-fill the issue body after the matrix is updated.

---

### TRACE-003 — Missing Parent Relation (Blocking)

**Condition:** Issue has neither a native GitHub sub-issue relation (from `snapshot.Relations`) nor a `Parent relation: #N` body-mirror line.

**Scope:** `Feature`, `Task`, `Bug` only.

**Finding severity:** `BlockingError`

**Variant — TRACE-003-MIRROR (Manual):** Issue has a body-mirror `Parent relation: #N` but no native GitHub relation. The relation exists but should be promoted to a native sub-issue link.

**Remediation (blocking):** Add the issue as a sub-issue of its parent in GitHub Relations, and add `Parent relation: #<N>` to the body. See `AGENTS.md` § Issue requirements.

**Remediation (mirror):** Run `flowos-github relation ensure --parent <N> --child <M>` to promote to a native relation.

---

### TRACE-004 — Feature Missing Invariants Covered (Warning)

**Condition:** `Invariants Covered:` field is absent, empty, or whitespace only.

**Scope:** `Feature` only.

**Finding severity:** `Warning`

**Remediation:** Add `Invariants Covered: INV-<DOMAIN>-<NNN>` referencing entries from `docs/domain/invariants.md`. Use `N/A` only when the feature genuinely touches no invariants.

---

### TRACE-005 — Feature Missing Events Affected (Warning)

**Condition:** `Events Affected:` field is absent, empty, or whitespace only.

**Scope:** `Feature` only.

**Finding severity:** `Warning`

**Remediation:** Add `Events Affected: <EventName>, ...` referencing entries from `docs/domain/events.md`. Use `N/A` if no domain events are produced or consumed.

---

### TRACE-006 — Task Missing Command/Query Scope (Warning)

**Condition:** `Command/Query Scope:` field is absent, empty, or whitespace only.

**Scope:** `Task` only.

**Finding severity:** `Warning`

**Remediation:** Add `Command/Query Scope: <CommandName>, ...` referencing entries from `docs/domain/commands-and-queries.md`. Use `N/A` for infrastructure-only tasks.

---

### TRACE-007 — Closed Issue With No Linked PR (Manual)

**Condition:** Issue is `CLOSED` and does not appear in any PR's `LinkedIssueNumbers` in the snapshot.

**Scope:** `Feature`, `Task`, `Bug` only.

**Finding severity:** `ManualVerificationRequired`

**Remediation:** Verify that a PR was opened for this issue. The snapshot may be stale — re-export with `flowos-github state export` to refresh PR links. If genuinely no PR exists, investigate whether the issue was closed manually without implementation.

---

## Report Schema

`flowos-github trace audit` produces a `TraceAuditReport` in JSON and Markdown form.

### JSON schema (`TraceAuditReport`)

```
TraceAuditReport {
  GeneratedAt:              string (ISO 8601 UTC)
  Snapshot:                 string (path to state snapshot)
  IssuesAudited:            int
  Coverage: {
    Total:                  int
    WithTraceId:            int
    WithTrcTbd:             int
    MissingTraceId:         int
    MissingParentRelation:  int
    MissingInvariants:      int
    MissingEvents:          int
    MissingCommandQueryScope: int
  }
  BlockingErrors: [
    {
      IssueNumber:          int | null
      IssueTitle:           string | null
      Code:                 string     // e.g. "TRACE-001"
      Message:              string
      RecommendedAction:    string
    }
  ]
  Warnings:                 TraceAuditFinding[]
  ManualVerificationRequired: TraceAuditFinding[]
}
```

### Exit codes

| Code | Meaning |
|------|---------|
| `0` | No blocking errors or warnings |
| `2` | One or more findings (blocking, warning, or manual) |
| `1` | Tool error (snapshot not found, parse failure) |

### Markdown report sections

```
# FlowOS Traceability Audit

## Coverage Summary
| Metric | Count |
...

## 🔴 Blocking Errors (N)
| # | Code | Title | Detail | Recommended Action |

## 🟡 Warnings (N)
...

## 🔵 Manual Verification Required (N)
...
```

---

## Release Validation Rules

`flowos-github release evaluate --snapshot <path> --milestone <name>` evaluates release readiness for a milestone. Traceability is one input to this evaluation.

### Gate 1 — No Open Issues (Blocking)

Issues assigned to the milestone (by GitHub milestone field or `Target Milestone` project field) must all be closed or have `Status = Done`.

Failing this gate blocks release with exit code `1`.

### Gate 2 — No TRC-TBD Trace IDs (Blocking)

No issue in the milestone may carry an unresolved `TRC-TBD` trace ID.

Failing this gate blocks release with exit code `1`.

### Warning — Missing Trace IDs

Issues in the milestone with no `Trace IDs:` field at all produce a warning. Does not block release (exit code `0`), but is surfaced in the report.

### Gate 3 — No Blocked Issues (Blocking)

No issue in the milestone may carry the `status:blocked` label.

### Gate 4 — No Open Issues in Closed Milestones (Blocking)

The milestone being evaluated must not have open issues if it transitions to closed state.

### Drift Gate (optional, blocking if provided)

When `--drift <path>` is passed, drift errors (`FlowOSDriftSeverity.Error`) from `flowos-github drift detect` are surfaced as warnings. Drift errors do not block release on their own but are included in the report.

### Release Readiness Verdict

| Verdict | Condition |
|---------|-----------|
| `Ready` | All blocking gates pass, no warnings |
| `NeedsReview` | All blocking gates pass, but warnings present |
| `NotReady` | One or more blocking gates failed |

Exit code: `0` = Ready or NeedsReview; `1` = NotReady.

---

## Missing Trace Detection — Field Parsing

`TraceBodyParser` extracts trace fields from issue bodies using regex patterns.

| Field | Pattern | Null when |
|-------|---------|-----------|
| `TraceIds` | `Trace IDs?:\s*(.+)` | No match |
| `InvariantsCovered` | `Invariants Covered:\s*(.+)` | No match |
| `EventsAffected` | `Events Affected:\s*(.+)` | No match |
| `CommandQueryScope` | `Command/Query Scope:\s*(.+)` | No match |
| `HasParentRelation` | `Parent relation[:\s]+#?\d+` | No match |

A field is considered **missing** (`TraceBodyParser.IsMissing`) when it is `null`, empty, or whitespace.

A trace ID is considered **TRC-TBD** (`TraceBodyParser.IsTrcTbd`) when the `TraceIds` value contains the string `TRC-TBD` (case-insensitive).

A trace ID is considered **valid** (`TraceBodyParser.HasValidTraceId`) when the field is non-empty and does not contain `TRC-TBD`.

---

## Usage

```sh
# Run traceability audit against a snapshot
flowos-github trace audit --snapshot .tmp/flowos/state/github-state.json \
  --out .tmp/flowos/reports/trace-audit.md \
  --json-out .tmp/flowos/reports/trace-audit.json

# Run release readiness evaluation (includes traceability gates)
flowos-github release evaluate \
  --snapshot .tmp/flowos/state/github-state.json \
  --milestone "M5 - Practitioner Platform" \
  --drift .tmp/flowos/reports/drift.json \
  --out .tmp/flowos/reports/release-readiness.md
```

Always export a fresh snapshot before running either command:

```sh
flowos-github state export --out .tmp/flowos/state/github-state.json --project "FlowOS Roadmap"
```
