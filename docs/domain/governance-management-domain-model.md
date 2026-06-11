# Governance Management Domain Model

Trace ID: TRC-DOMAIN-GOV-001
Related issues: #121 (Feature), #122 (this task), #119 (Epic)

---

## Purpose

Define the domain model for the Governance Management bounded context — the platform-owned domain responsible for governance policies, checks, quality gates, reports, evidence, and metrics across FlowOS.

This is a **tooling and platform-engineering domain**. It operates over repository state, process metadata, and CI artifacts — not over tenant business data. It has no runtime tenant-facing behavior.

---

## Ubiquitous Language

| Term | Definition |
|------|-----------|
| **Governance Policy** | A named, versioned set of rules that together enforce one governance concern (architecture, process, traceability, documentation, quality). |
| **Governance Check** | A single execution of one or more governance rules against a defined target, producing findings and evidence. |
| **Governance Finding** | A detected rule result — pass, warning, or failure — in a specific context, with a remediation recommendation. |
| **Quality Gate** | A decision point that aggregates one or more governance check results to produce a pass/fail/manual-review verdict for a release or merge event. |
| **Governance Report** | A structured summary of one or more check runs: findings by severity, remediation guidance, and evidence pointers. |
| **Evidence** | Machine-readable artifacts produced by a check run — the proof that checks executed and what they found. Immutable after the check completes. |
| **Check Target** | The subject of a check: a PR, a module, a release milestone, a state snapshot, or a repository artifact. |
| **Governance Domain** | A named category of governance concern: `Architecture`, `Process`, `Traceability`, `Documentation`, `Quality`. |
| **Rule Severity** | The classified impact of a finding: `Error` (blocks gate), `Warning` (must be acknowledged), `Info` (advisory). |
| **Gate Verdict** | The outcome of a Quality Gate evaluation: `Passed`, `Warning`, `Failed`, `ManualVerificationRequired`, `SkippedWithJustification`. |

---

## 1. Bounded Context

**Context:** Governance Management (tooling / platform-engineering domain)

Owned by: platform/architecture team.

Operates entirely in the CI/tooling tier — not a runtime module, no tenant-facing API or UI. Consumes repository and process state; publishes findings and reports.

Cross-context relationships:

| Context | Relationship |
|---------|-------------|
| GitHub Process State (`flowos-github`) | **Upstream supplier** — exports issue, PR, milestone, and relation data consumed by governance checks |
| CI / GitHub Actions | **Execution environment** — runs checks; receives exit codes; publishes job summaries |
| Architecture Governance | **Sub-domain** — specialisation of Governance Management scoped to architecture rules (see `docs/architecture/architecture-governance-domain-model.md`) |
| Traceability (`flowos-github trace audit`) | **Sub-domain** — specialisation scoped to trace ID and coverage rules |
| Quality Gate (`flowos-github quality evaluate`) | **Downstream consumer** — aggregates governance check results into gate verdicts |
| Release Readiness (`flowos-github release evaluate`) | **Downstream consumer** — uses gate verdicts as release blockers |

---

## 2. Aggregates

### 2.1 GovernancePolicy (Aggregate Root)

Purpose: represent a named, versioned set of rules enforcing one governance concern.

Properties:
- `PolicyId` — unique identifier (e.g., `POLICY-ARCH-BOUNDARIES`, `POLICY-PROCESS-GUARD`, `POLICY-TRACEABILITY`)
- `Name` — human-readable label
- `Domain` — `GovernanceDomain` value object
- `Version` — semantic version of the policy definition
- `Rules` — ordered list of `GovernanceRule` references
- `EnforcementLevel` — `Mandatory` (gate-blocking) or `Advisory` (report-only)

Invariants:
- A policy must have at least one rule.
- All `RuleId` values within a policy must be unique.
- `EnforcementLevel` is immutable once the policy version is published.
- A policy with no executable rules (all `Proposed`) cannot be in `Active` state.

Domain events:
- `GovernancePolicyCreated` — on first publish
- `GovernancePolicyUpdated` — on rule set or enforcement level change

---

### 2.2 GovernanceCheck (Aggregate Root)

Purpose: represent a single execution of governance rules against a target, capturing what was evaluated and what was found.

Properties:
- `CheckId` — unique identifier (generated per run)
- `PolicyId` — the policy evaluated
- `Target` — `CheckTarget` value object
- `Domain` — `GovernanceDomain` value object
- `StartedAt` — UTC timestamp
- `CompletedAt` — UTC timestamp (null while in progress)
- `Status` — `InProgress`, `Passed`, `Failed`, `PartiallyPassed`
- `Findings` — list of `GovernanceFinding`
- `Evidence` — `GovernanceCheckEvidence` value object (sealed at `CompletedAt`)

Invariants:
- A check in `Passed` status must have zero `Error`-severity findings.
- A check cannot transition from `Failed` to `Passed` without re-execution.
- `Evidence` is sealed at `CompletedAt`; findings cannot be mutated after completion.
- `Target` is immutable after the check starts.

Domain events:
- `GovernanceCheckStarted`
- `GovernanceCheckPassed`
- `GovernanceCheckFailed`

---

### 2.3 QualityGate (Aggregate Root)

Purpose: aggregate one or more governance check results into a single gate verdict for a release or merge event.

Properties:
- `GateId` — unique identifier
- `Context` — `GateContext` value object (PR number, milestone name, release tag)
- `CheckIds` — list of `CheckId` references evaluated
- `Verdict` — `GateVerdict` value object
- `EvaluatedAt` — UTC timestamp
- `Justification` — optional human-provided justification when verdict is `SkippedWithJustification`

Invariants:
- A gate cannot reach `Passed` while any referenced check has `Error`-severity findings.
- `ManualVerificationRequired` is set when any check has unresolvable `Warning` findings lacking an acknowledgement.
- `SkippedWithJustification` requires a non-empty `Justification`.
- A gate verdict is immutable after `EvaluatedAt` is set; re-evaluation creates a new gate instance.

Domain events:
- `QualityGateEvaluated`
- `QualityGatePassed`
- `QualityGateFailed`

---

### 2.4 GovernanceReport (Aggregate Root)

Purpose: a structured, human-readable summary generated after one or more check runs.

Properties:
- `ReportId` — unique identifier
- `GeneratedAt` — UTC timestamp
- `Domain` — `GovernanceDomain` value object
- `CheckIds` — check runs included in this report
- `FindingsByDomain` — grouped list of `GovernanceFinding`
- `GateVerdict` — optional gate verdict if report covers a gate evaluation
- `Snapshot` — path to the state snapshot used as input

Domain events:
- `GovernanceReportGenerated`

---

## 3. Entities

### GovernanceRule (Entity within GovernancePolicy)

Properties:
- `RuleId` — unique within the policy (format: `INV-<DOMAIN>-<NNN>`)
- `Name` — short label
- `Description` — what the rule checks and why
- `Severity` — `Error`, `Warning`, `Info`
- `Domain` — `GovernanceDomain`
- `RemediationGuide` — fix instructions (mandatory for `Error` severity)
- `CheckMethod` — reference to implementation; null = `Proposed` status

---

### GovernanceFinding (Entity within GovernanceCheck)

Properties:
- `FindingId` — check-scoped identifier
- `RuleId` — the rule that produced this finding
- `Severity` — inherited from the rule at check time
- `Category` — short tag (e.g., `MissingParent`, `TRC-TBD`, `MissingMilestone`)
- `Target` — where the finding was detected (issue number, file path, PR section)
- `Detail` — contextual description of what was found
- `RemediationGuidance` — applicable fix text (copied from rule at check time)
- `IsAcknowledged` — whether a maintainer has acknowledged this finding

---

## 4. Value Objects

### GovernanceDomain

```
GovernanceDomain: Architecture | Process | Traceability | Documentation | Quality
```

### CheckTarget

```
CheckTarget {
  Kind:      PullRequest | Module | ReleaseMilestone | StateSnapshot | SolutionArtifact
  Reference: string   // PR number, module name, milestone title, snapshot path, or file path
}
```

### GateVerdict

```
GateVerdict {
  Outcome:       Passed | Warning | Failed | ManualVerificationRequired | SkippedWithJustification
  ErrorCount:    int
  WarningCount:  int
  InfoCount:     int
}
```

### GovernanceCheckEvidence

```
GovernanceCheckEvidence {
  CheckId:           string
  Target:            CheckTarget
  RulesEvaluated:    string[]
  RulesPassed:       string[]
  RulesFailed:       string[]
  RulesSkipped:      string[]
  FindingCounts:     { Error: int, Warning: int, Info: int }
  GeneratedAt:       DateTimeOffset
  ToolVersion:       string
  SnapshotPath:      string
}
```

---

## 5. Domain Events

| Event | Raised by | Payload |
|-------|-----------|---------|
| `GovernancePolicyCreated` | `GovernancePolicy` | `PolicyId`, `Domain`, `EnforcementLevel` |
| `GovernancePolicyUpdated` | `GovernancePolicy` | `PolicyId`, `Version`, change summary |
| `GovernanceCheckStarted` | `GovernanceCheck` | `CheckId`, `PolicyId`, `Target`, `StartedAt` |
| `GovernanceCheckPassed` | `GovernanceCheck` | `CheckId`, `RulesEvaluated`, `CompletedAt` |
| `GovernanceCheckFailed` | `GovernanceCheck` | `CheckId`, `ErrorCount`, `WarningCount`, `CompletedAt` |
| `QualityGateEvaluated` | `QualityGate` | `GateId`, `Context`, `Verdict`, `EvaluatedAt` |
| `QualityGatePassed` | `QualityGate` | `GateId`, `Context` |
| `QualityGateFailed` | `QualityGate` | `GateId`, `Context`, `ErrorCount` |
| `GovernanceReportGenerated` | `GovernanceReport` | `ReportId`, `Domain`, `GeneratedAt` |

---

## 6. Commands and Queries

### Commands

| Command | Aggregate | Description |
|---------|-----------|-------------|
| `CreateGovernancePolicy` | `GovernancePolicy` | Define a new versioned governance policy with its rule set |
| `UpdateGovernancePolicy` | `GovernancePolicy` | Publish a new version of an existing policy |
| `ExecuteGovernanceCheck` | `GovernanceCheck` | Run a governance policy against a check target |
| `AcknowledgeGovernanceFinding` | `GovernanceCheck` | Record a maintainer acknowledgement on a warning finding |
| `EvaluateQualityGate` | `QualityGate` | Aggregate check results into a gate verdict |
| `JustifyGateSkip` | `QualityGate` | Record a skip justification for an advisory gate |
| `GenerateGovernanceReport` | `GovernanceReport` | Produce a structured report from one or more check runs |

### Queries

| Query | Returns | Description |
|-------|---------|-------------|
| `GetGovernanceReport` | `GovernanceReport` | Retrieve a generated report by ID |
| `GetGovernanceHistory` | `GovernanceCheck[]` | List past checks for a given target or domain |
| `GetQualityGateStatus` | `QualityGate` | Current gate verdict for a context |
| `GetGovernanceFindingsByDomain` | `GovernanceFinding[]` | All open findings for a governance domain |

---

## 7. Invariants

| ID | Statement |
|----|-----------|
| `INV-GOV-001` | A `GovernanceCheck` in `Passed` status must have zero `Error`-severity findings. |
| `INV-GOV-002` | `GovernanceCheckEvidence` is immutable after `CompletedAt` is set. |
| `INV-GOV-003` | A `GovernancePolicy` must have at least one executable rule to be in `Active` state. |
| `INV-GOV-004` | A `QualityGate` cannot reach `Passed` while any referenced check carries unacknowledged `Error` findings. |
| `INV-GOV-005` | `GateVerdict.SkippedWithJustification` requires a non-empty `Justification` value. |
| `INV-GOV-006` | All `Error`-severity rules must carry a non-empty `RemediationGuide`. |

---

## 8. Tenant Rules

Governance Management operates at the **platform tier**, not the tenant tier:

- No `TenantId` on governance aggregates — policies, checks, reports, and gates are platform-scoped.
- Tenant data (issues, PRs, project fields) appears only as `CheckTarget.Reference` strings — never as resolved domain objects from tenant-scoped modules.
- No `ITenantOwned` implementations in this domain.
- Platform billing and studio client payments are not referenced.
