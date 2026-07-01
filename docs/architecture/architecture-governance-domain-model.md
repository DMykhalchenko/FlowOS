# Architecture Governance Domain Model

Trace ID: TRC-GOV-002
Related issues: #128 (Feature), #133 (implementation), #119 (Epic), #139 (domain model task)

---

## Purpose

Define the domain model for architecture governance automation in FlowOS. This model drives executable checks against documented architecture constraints, producing auditable evidence and actionable remediation reports.

This is a tooling-domain model — it lives in `tools/` and the CI pipeline, not in `src/Modules/`. It operates over the repository and the GitHub process state, not over tenant or business data.

---

## Ubiquitous Language

| Term | Definition |
|------|-----------|
| **Architecture Policy** | A named, versioned set of rules enforced within a defined scope (e.g., module boundary policy, dependency policy). |
| **Architecture Rule** | A single, evaluable constraint with a unique rule ID, a human-readable description, and a check method. |
| **Architecture Check** | A single execution of one or more rules against a defined target, producing pass/fail findings. |
| **Architecture Violation** | A detected, confirmed breach of a rule in a specific context. Has severity and remediation guidance. |
| **Check Target** | The subject of a check: a PR, a module, a project state snapshot, or a solution artifact. |
| **Evidence** | The collected, machine-readable artifacts produced by a check run — the proof that checks were run and what they found. |
| **Governance Report** | A structured, human-readable summary of one or more check runs: pass/fail counts, violation list, remediation steps, evidence pointers. |
| **Policy Scope** | The architectural domain a policy applies to: `ModuleBoundaries`, `DependencyGraph`, `TenantIsolation`, `SolutionStructure`, `ProcessGuard`. |
| **Rule Severity** | The classified impact of a violation: `Error` (blocks merge), `Warning` (informational, must be acknowledged), `Info` (advisory). |

---

## 1. Bounded Context

**Context:** Architecture Governance (tooling domain)

This context is owned by the platform/architecture team and operates entirely in the CI/tooling tier — it does not exist as a runtime module and has no tenant-facing behavior.

Cross-context boundaries:
- Reads from the GitHub process state via the daemon-maintained `.tmp/flowos/state/github-state.json` snapshot (`flowos sync`) and `flowos pr validate <N>`.
- Reads from repository artifacts (project structure, dependency graph, solution files).
- Publishes findings via `flowos/ci` PR checks, the PR body's `## Validation` section, and governance audit logs.
- Does **not** write to `src/Modules/` or mutate domain data.

---

## 2. Governance Entities

### 2.1 ArchitecturePolicy (Aggregate Root)

Purpose: represent a named, versioned set of rules that together enforce one architectural concern.

Properties:
- `PolicyId` — unique identifier (e.g., `POLICY-MODULE-BOUNDARIES`)
- `Name` — human-readable name (e.g., `Module Boundary Policy`)
- `Scope` — `PolicyScope` value object
- `Version` — semantic version of the policy definition
- `Rules` — ordered list of `ArchitectureRule` references
- `EnforcementLevel` — `Mandatory` (violations block CI) or `Advisory` (violations produce warnings only)

Invariants:
- A policy must have at least one rule.
- All rule IDs within a policy must be unique.
- `EnforcementLevel` is immutable once a policy version is published.

---

### 2.2 ArchitectureRule (Entity)

Purpose: a single evaluable constraint within a policy.

Properties:
- `RuleId` — unique identifier within the policy (e.g., `INV-ARCH-001`)
- `Name` — short label (e.g., `NoCrossModuleDirectReference`)
- `Description` — what the rule checks and why it exists
- `Severity` — `Error`, `Warning`, or `Info`
- `PolicyScope` — which scope this rule belongs to
- `RemediationGuide` — human-readable fix instructions
- `CheckMethod` — reference to the check implementation (e.g., `ArchitectureTests.ModuleBoundaryCheck`)

Invariants:
- `RuleId` follows the pattern `INV-ARCH-<scope>-<NNN>`.
- `RemediationGuide` is mandatory for `Error` severity rules.
- A rule without a `CheckMethod` reference is in `Proposed` status and cannot be executed.

---

### 2.3 ArchitectureCheck (Aggregate Root)

Purpose: represent a single execution of governance rules against a target, capturing what was evaluated and what was found.

Properties:
- `CheckId` — unique identifier (generated per run)
- `Target` — `CheckTarget` value object (PR number, module name, solution snapshot)
- `PolicyIds` — the policies evaluated in this check run
- `StartedAt` — UTC timestamp
- `CompletedAt` — UTC timestamp (null if in progress)
- `Status` — `InProgress`, `Passed`, `Failed`, `PartiallyPassed`
- `Findings` — list of `ArchitectureCheckFinding`
- `Evidence` — `ArchitectureCheckEvidence` value object

Invariants:
- A check in `Passed` status must have zero `Error`-severity findings.
- A check cannot transition from `Failed` back to `Passed` without re-execution.
- `Evidence` is sealed at `CompletedAt`; findings cannot be mutated after completion.

Domain events raised:
- `ArchitectureCheckStarted` — emitted when the check run begins
- `ArchitectureCheckPassed` — emitted when all mandatory rules pass
- `ArchitectureCheckFailed` — emitted when one or more `Error` findings exist

---

### 2.4 ArchitectureViolation (Entity within ArchitectureCheck)

Purpose: a confirmed breach of a specific rule, captured as part of a check.

Properties:
- `ViolationId` — check-scoped identifier
- `RuleId` — the rule breached
- `Severity` — inherited from the rule at check time
- `Location` — where the violation was detected (project path, type name, file path, PR section)
- `Description` — contextual description of what was found
- `RemediationGuidance` — the applicable remediation text (copied from rule at check time, may be context-enriched)
- `IsAcknowledged` — whether a maintainer has acknowledged this specific violation

---

## 3. Value Objects

### CheckTarget

Represents what is being checked.

```
CheckTarget {
  Kind: PullRequest | Module | ProjectState | SolutionArtifact
  Reference: string   // PR number, module name, commit SHA, or path
}
```

### PolicyScope

```
PolicyScope: ModuleBoundaries | DependencyGraph | TenantIsolation | SolutionStructure | ProcessGuard
```

### RuleId

Format: `INV-ARCH-<SCOPE>-<NNN>` where `<SCOPE>` is a short all-caps scope tag.

Examples: `INV-ARCH-MOD-001`, `INV-ARCH-DEP-001`, `INV-ARCH-TEN-001`

### ViolationSeverity

```
ViolationSeverity: Error | Warning | Info
```

- `Error` — blocks the CI gate; merge not permitted.
- `Warning` — included in the report; must be acknowledged in the PR evidence.
- `Info` — advisory; recorded for traceability only.

---

## 4. Governance Policies

### 4.1 Module Boundary Policy (`POLICY-MODULE-BOUNDARIES`)

Scope: `ModuleBoundaries`
Enforcement: `Mandatory`

| Rule ID | Name | Severity | Description |
|---------|------|----------|-------------|
| `INV-ARCH-MOD-001` | NoCrossModuleDirectReference | Error | No project in `src/Modules/<A>/` may reference any project in `src/Modules/<B>/` directly. Cross-module communication must use domain events or explicit contracts. |
| `INV-ARCH-MOD-002` | DomainHasNoInfrastructureDependency | Error | No `Domain` project may reference any `Infrastructure` project or external infrastructure library (EF Core, HTTP clients, etc.). |
| `INV-ARCH-MOD-003` | WebHasNoDomainBusinessLogic | Warning | `src/Web/` must not contain business logic — only composition and hosting. |

Architecture test file: `tests/Architecture/ModuleBoundaryTests.cs`

---

### 4.2 Dependency Graph Policy (`POLICY-DEPENDENCY-GRAPH`)

Scope: `DependencyGraph`
Enforcement: `Mandatory`

| Rule ID | Name | Severity | Description |
|---------|------|----------|-------------|
| `INV-ARCH-DEP-001` | LayerOrderEnforced | Error | The dependency direction must follow Domain → Application → Infrastructure → Web. No reverse dependencies are permitted. |
| `INV-ARCH-DEP-002` | BuildingBlocksIsSharedKernelOnly | Error | `BuildingBlocks` projects must not reference any module project. They expose only primitives, `TenantId`, and cross-cutting contracts. |
| `INV-ARCH-DEP-003` | NoBusinessLogicInBuildingBlocks | Warning | `BuildingBlocks` must not contain business logic. Flag any conditional domain decision found in shared kernel code. |

Architecture test file: `tests/Architecture/DependencyTests.cs`

---

### 4.3 Tenant Isolation Policy (`POLICY-TENANT-ISOLATION`)

Scope: `TenantIsolation`
Enforcement: `Mandatory`

| Rule ID | Name | Severity | Description |
|---------|------|----------|-------------|
| `INV-ARCH-TEN-001` | TenantOwnedEntitiesImplementInterface | Error | Every entity and aggregate that owns tenant-scoped data must implement `ITenantOwned`. |
| `INV-ARCH-TEN-002` | NoTenantIdLeak | Error | Tenant-owned data must not be exposed via cross-module contracts without explicit tenant scope enforcement. |
| `INV-ARCH-TEN-003` | PlatformBillingSeparateFromStudioPayments | Warning | Platform billing code must not co-mingle with studio client payment logic. Separate modules; separate domain events. |

Architecture test file: `tests/Architecture/TenantIsolationTests.cs`

---

### 4.4 Solution Structure Policy (`POLICY-SOLUTION-STRUCTURE`)

Scope: `SolutionStructure`
Enforcement: `Mandatory`

| Rule ID | Name | Severity | Description |
|---------|------|----------|-------------|
| `INV-ARCH-STR-001` | OneTypePerFile | Warning | Each file must declare exactly one public type. |
| `INV-ARCH-STR-002` | FileScopedNamespaces | Warning | All C# files must use file-scoped namespace declarations. |
| `INV-ARCH-STR-003` | ModuleLayoutConvention | Warning | Each module must expose `Domain`, `Application`, and `Infrastructure` projects. Deviations require an ADR. |

Architecture test file: `tests/Architecture/SolutionStructureTests.cs`

---

### 4.5 Process Guard Policy (`POLICY-PROCESS-GUARD`)

Scope: `ProcessGuard`
Enforcement: `Mandatory`

| Rule ID | Name | Severity | Description |
|---------|------|----------|-------------|
| `INV-ARCH-PG-001` | PRBodyHasRequiredSections | Error | PR body must contain all required sections from the PR template (see `ValidatePullRequestBodyOperation`). |
| `INV-ARCH-PG-002` | PRBodyHasTraceIds | Error | PR body must include `Trace IDs:` in the Traceability section. |
| `INV-ARCH-PG-003` | PRBodyHasIssueLinkage | Error | PR body must contain a `Closes #N` or `Related: #N` reference. |
| `INV-ARCH-PG-004` | IssueHasRequiredMetadata | Error | Issues of type Feature/Task/Bug must carry all required metadata fields before moving to `Ready`. |

Process guard implementation: `flowos pr validate <N>` (in the private `flowos-ops` daemon/CLI repo — the in-repo `tools/FlowOS.Tools.GitHub/` implementation this section originally pointed at was removed during the `flowos-ops` migration; exact current source path not verified from this repo).

---

## 5. Evidence Model

### ArchitectureCheckEvidence (Value Object)

Purpose: the sealed, machine-readable record of what was evaluated and what was found in a single check run.

```
ArchitectureCheckEvidence {
  CheckId:           string                    // links back to ArchitectureCheck
  Target:            CheckTarget
  PoliciesEvaluated: RuleId[]                 // all rules evaluated
  RulesPassed:       RuleId[]
  RulesFailed:       RuleId[]
  RulesSkipped:      RuleId[]                 // rules in Proposed status or explicitly excluded
  ViolationCount:    { Error: int, Warning: int, Info: int }
  GeneratedAt:       DateTimeOffset (UTC)
  ToolVersion:       string                    // flowos CLI semver at check time
  CommitSha:         string                    // HEAD SHA at check time (for reproducibility)
}
```

### Evidence Categories

Evidence is collected and reported per category, aligned to `PullRequestEvidenceCategories`:

| Category | Content |
|----------|---------|
| `SolutionStructure` | File-level structural rule results |
| `ModuleBoundaries` | Cross-module reference scan results |
| `DependencyGraph` | Layer dependency direction scan results |
| `TenantIsolation` | `ITenantOwned` implementation coverage |
| `ProcessGuard` | PR/issue process rule results |
| `ArchitectureTests` | xUnit architecture test suite pass/fail summary |

### Evidence Storage

- CI evidence is written to `.tmp/flowos/evidence/architecture-check-<sha>.json`.
- PR evidence is appended to the `pr evidence` report output.
- Violations are emitted via `flowos/ci` PR checks (not a GitHub Actions job summary — CI is tool-driven, see AGENTS.md).

---

## 6. Reporting Model

### ArchitectureGovernanceReport

Purpose: a structured, human-readable governance summary generated after a check run.

Sections:

```
# Architecture Governance Report

## Run Summary
- Target: <CheckTarget.Reference>
- Policies evaluated: <count>
- Rules evaluated: <count>
- Passed: <count> | Warnings: <count> | Errors: <count>
- Overall status: PASSED | FAILED

## Violations

### Errors (blocking)
- [INV-ARCH-MOD-001] NoCrossModuleDirectReference
  Location: src/Modules/Booking/Booking.Domain → src/Modules/CRM/CRM.Domain
  Fix: Remove direct project reference; use domain event or contract.

### Warnings (must acknowledge)
- [INV-ARCH-STR-001] OneTypePerFile
  Location: src/Modules/Platform/Domain/SomeFile.cs (2 types detected)
  Fix: Extract second type to its own file.

## Architecture Test Summary
- Suite: tests/Architecture/ — Passed: 42 | Failed: 0

## Evidence Reference
- Check ID: <CheckId>
- Generated: <ISO timestamp>
- Commit: <short SHA>
- Tool version: <flowos CLI version>
```

### Report Generation Command

🔲 **Not yet implemented.** No `flowos` equivalent of a dedicated PR-evidence report generator
exists today. Evidence is currently produced manually (`flowos pr validate <N>` output +
architecture test run) and pasted into the PR's `## Validation` section. Deployment and CI are
tool-driven, not GitHub Actions (see AGENTS.md) — there is no `$GITHUB_STEP_SUMMARY` step.

### Failure Reporting Rules

| Condition | Exit Code | CI Outcome |
|-----------|-----------|-----------|
| All `Error` rules pass, no findings | 0 | Green |
| `Warning` or `Info` findings only | 2 | Yellow (acknowledged in PR) |
| Any `Error` finding | 2 | Red (blocks merge) |
| Tool error (fetch failure, parse error) | 1 | Red (blocks merge) |

---

## 7. Domain Events

| Event | Raised by | Consumed by |
|-------|-----------|-------------|
| `ArchitectureCheckStarted` | `ArchitectureCheck` aggregate (check begin) | CI log, audit trail |
| `ArchitectureCheckPassed` | `ArchitectureCheck` aggregate (check complete, no errors) | PR evidence report, job summary |
| `ArchitectureCheckFailed` | `ArchitectureCheck` aggregate (check complete, errors found) | PR evidence report, job summary, PR block gate |

Event schema (minimal):

```
ArchitectureCheckStarted {
  CheckId:   string
  Target:    CheckTarget
  Policies:  string[]    // policy IDs being evaluated
  StartedAt: DateTimeOffset
}

ArchitectureCheckPassed {
  CheckId:      string
  Target:       CheckTarget
  RulesEvaluated: int
  CompletedAt:  DateTimeOffset
}

ArchitectureCheckFailed {
  CheckId:          string
  Target:           CheckTarget
  ErrorViolations:  int
  WarningViolations: int
  CompletedAt:      DateTimeOffset
}
```

---

## 8. Invariants

| ID | Statement |
|----|-----------|
| `INV-ARCH-GOVERNANCE-001` | An `ArchitectureCheck` in `Passed` status must have zero `Error`-severity findings. |
| `INV-ARCH-GOVERNANCE-002` | An `ArchitecturePolicy` must contain at least one executable rule before it can be enforced. |
| `INV-ARCH-GOVERNANCE-003` | `ArchitectureCheckEvidence` is immutable after `CompletedAt` is set. |
| `INV-ARCH-GOVERNANCE-004` | All `Error` violations must carry `RemediationGuidance`; empty guidance is not permitted for blocking findings. |
| `INV-ARCH-GOVERNANCE-005` | A rule in `Proposed` status (no `CheckMethod`) is skipped in execution and recorded in `RulesSkipped`, not `RulesFailed`. |

---

## 9. Implementation Notes

- The domain model described here is the **design target** for Feature #128. Executable implementation begins once this model is approved.
- The existing `tests/Architecture/` test suite partially covers `POLICY-MODULE-BOUNDARIES` and `POLICY-DEPENDENCY-GRAPH`. Rules with existing tests are marked with their test file reference above.
- The `ProcessGuard` policy (`POLICY-PROCESS-GUARD`) is already partially implemented as `flowos pr validate <N>` in the `flowos-ops` daemon/CLI (the original in-repo `tools/FlowOS.Tools.GitHub/` implementation was removed during the `flowos-ops` migration).
- `POLICY-TENANT-ISOLATION` and `POLICY-SOLUTION-STRUCTURE` rules need corresponding `ArchitectureRule` implementations — the "tools layer" this originally referred to is now the `flowos-ops` daemon/CLI, not an in-repo `tools/` project.
- Trace IDs for individual rules will be assigned during Feature #128 implementation tasks.
