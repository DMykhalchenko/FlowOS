# Governance Documentation Review

**Date:** 2026-05-31
**Related:** #180 (epic), #181, #182, #183
**Status:** First pass — pending owner review of recommendations

## Purpose

Identify contradictions, outdated references, and duplicate guidance across governance and process documentation so that corrections can be prioritized without broad restructuring.

---

## Source-of-Truth Map

| Layer | Source | Authoritative for |
|-------|--------|------------------|
| Process rules | `docs/process/project-management/*.md` | Label taxonomy, milestone roadmap, issue hierarchy, collaboration workflow, DoR/DoD |
| Architecture rules | `docs/architecture/*.md` | DDD design process, stack, solution structure, SDLC |
| CLI reference | `docs/process/project-management/github-management-automation.md` | All CLI commands, mutation safety rules, workflow integration |
| Script migration | `docs/process/project-management/github-script-migration.md` | Migration status of all PowerShell scripts |
| Backlog map | `scripts/github/backlog-map.flowos.json` | Canonical parent/child hierarchy |
| Label taxonomy | `tools/FlowOS.Tools.GitHub/Defaults/LabelDefaults.cs` | Canonical label definitions (JSON shim is optional override) |
| Milestone roadmap | `tools/FlowOS.Tools.GitHub/Defaults/MilestoneDefaults.cs` | M0–M4 milestones (JSON shim is optional override) |
| Project fields | `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` | FlowOS Roadmap field definitions (JSON shim is optional override) |
| Workflow audit | `docs/process/project-management/github-workflow-policy-audit.md` | Per-workflow classification |

**GitHub is a projection.** All state is derived from the sources above, not the reverse.

---

## Findings

### F-01 — `github-management-automation.md` migration count is stale

**File:** `docs/process/project-management/github-management-automation.md`, Migration Status section

**Issue:** The migration count table stated "5 thin launchers, 4 scripts kept temporarily, 5 scripts need migration, 6 scripts deleted, 1 pending deletion." After this pass:
- `Export-BacklogState.ps1` is now deleted → pending deletion count drops to 0, deleted count rises to 8.
- `flowos-github.ps1` and `Install-FlowOSGitHubCli.ps1` are not listed in the migration inventory.

**Recommendation:** Update migration count after each deletion pass. The migration doc (`github-script-migration.md`) is the authoritative source; the automation doc's summary should reference it rather than duplicate counts.

**Risk:** Low — informational only.

---

### F-02 — `github-script-migration.md` missing two scripts

**File:** `docs/process/project-management/github-script-migration.md`

**Issue:** The following scripts exist in `scripts/github/` but are not listed in the inventory:
- `flowos-github.ps1` — direct CLI launcher/passthrough. Should be `KeepAsThinLauncher`.
- `Install-FlowOSGitHubCli.ps1` — bootstrap installer. Should be `KeepTemporarily` (bootstrap).
- `tests/Publish-ReadinessSummary.Tests.ps1` — test file for a migration-target script. Should be listed as `Delete` when `Publish-ReadinessSummary.ps1` is migrated.

**Recommendation:** Add these three entries to the inventory.

**Risk:** Low — audit completeness only.

---

### F-03 — `scripts/github/README.md` still references deleted scripts

**File:** `scripts/github/README.md`

**Issue:** The README was written before several scripts were deleted. It currently references workflow patterns and command examples for scripts that have been migrated to the CLI. The "Files" section and "Limitations" section reference the old script surface. The README should become a CLI-first quick-start guide.

**Recommendation:** Update `scripts/github/README.md` to:
1. Remove file descriptions for deleted scripts.
2. List remaining scripts with their `KeepAsThinLauncher` / `KeepTemporarily` status.
3. Point to `github-management-automation.md` for the full CLI reference.

**Risk:** Medium — a stale README misleads contributors about what to use.

---

### F-04 — `collaboration-workflow.md` references specific issue numbers that may be stale

**File:** `docs/process/project-management/collaboration-workflow.md`, "Early Feedback Guardrail Chain"

**Issue:** The document references specific issue numbers (#44, #45, #46, #37, #40) as the "owning issue" for quality gate guardrails. These are fine as permanent references, but the section also says "Current state: documentation/planned only" for the Project health audit extension — this is stale if the health audit has progressed.

**Recommendation:** Verify issues #44–#46 are still open and their scope matches what is described. Update the "Current state" note if the health audit has changed status.

**Risk:** Low — accuracy issue.

---

### F-05 — `github-management-automation.md` contains example that references a deleted script in a comment

**File:** `docs/process/project-management/github-management-automation.md`, lines 26–29

**Issue:** The "What they must never do" block shows a commented-out example of `pwsh -c "& scripts/github/Test-BacklogRelations.ps1"` with the note "deleted script (use CLI instead)". This is correct guidance but the comment format is slightly misleading — it reads like a live example.

**Recommendation:** Rephrase to clearly label it as a historical note:
```sh
# Deleted — Test-BacklogRelations.ps1 was replaced by:
flowos-github relation repair
```

**Risk:** Very low — cosmetic/clarity only.

---

### F-06 — `github-project-management.md` references docs that may not exist

**File:** `docs/process/project-management/github-project-management.md`, References section

**Issue:** The References section lists several files:
- `github-bootstrap-m0-m1.md` — existence not verified
- `github-relations-setup.md` — existence not verified
- `codex-pm-operating-instructions.md` — existence not verified
- `github-projects-governance.md` — existence not verified
- `delivery-planning.md` — existence not verified
- `project-health-dashboard.md` — existence not verified

**Recommendation:** Verify each referenced file exists. Remove or mark as `(planned)` those that do not.

**Risk:** Medium — broken references erode doc credibility.

---

### F-07 — Mutation-first language in `github-script-migration.md` TODOs

**File:** `docs/process/project-management/github-script-migration.md`, Remaining Migration TODOs

**Issue:** The TODOs list future CLI commands such as `flowos-github report health`, `flowos-github issue body`, etc. These are labeled correctly as future CLI commands, but the framing doesn't distinguish between report-only and mutation-capable commands.

**Recommendation:** Tag each TODO with `[report-only]` or `[mutation-requires-confirm]` to pre-classify the command's safety model before implementation.

**Risk:** Low — prevents scope creep if new commands are implemented without consulting the policy.

---

### F-08 — `backlog-governance-recovery-plan.md` tool gap table has a stale entry after Phase 1 fix

**File:** `docs/process/project-management/backlog-governance-recovery-plan.md`

**Issue:** The tool gap table lists:
- "GraphQL `closingIssuesReferences` field absent on `Issue` type" as High priority
- "`ProjectV2FieldConfiguration` union selection GraphQL error" as High priority

Both were fixed in #184.

**Recommendation:** Update the recovery plan's tool gap table to mark these as RESOLVED. Update the Current State table to reflect the new drift counts (50 errors: 25 label color mismatches + 5 mixed taxonomy + 16 missing canonical priority + 4 missing project assignment; 61 warnings: 37 label description mismatches + 24 native sub-issue hierarchy).

**Risk:** Medium — the plan is actively referenced by the recovery workflow.

---

### F-09 — Workflow audit doc predates Phase 1 fix note

**File:** `docs/process/project-management/github-workflow-policy-audit.md`

**Issue:** The audit doc notes "GraphQL warnings on `closingIssuesReferences` will appear in logs until tool query is fixed." This is now fixed.

**Recommendation:** Update the `flowos-governance-audit.yml` assessment note to remove this pending warning.

**Risk:** Low — informational.

---

### F-10 — `issue-traceability-rules.md` uses `TRC-TBD` placeholder format

**File:** `docs/process/project-management/issue-traceability-rules.md` (and issues #180–#183)

**Status:** Addressed by #134. `issue-traceability-rules.md` now defines Trace ID families, placeholder policy, trace graph model, coverage states, and release traceability requirements. Existing `TRC-TBD-*` issue values still require a separate replacement/apply pass.

**Historical issue:** The traceability rules specified that trace IDs like `TRC-00X` must be present, but the governance issues (#180–#183) used `TRC-TBD-GOVERNANCE-NORMALIZATION` as a placeholder. There was no actual trace ID registry or document defining what constitutes a valid Trace ID.

**Recommendation:** Follow `issue-traceability-rules.md`: use real Trace IDs for release-grade work, keep `TRC-TBD-*` only as a temporary planning placeholder, and resolve placeholders through a separate planning/apply pass before release readiness.

**Risk:** Medium — unresolved `TRC-TBD-*` placeholders can be mistaken for release-grade traceability unless the replacement pass runs before release readiness.

---

## Recommended Consolidations

| Priority | Action |
|----------|--------|
| High | Update `backlog-governance-recovery-plan.md` to reflect Phase 1 fix (F-08) |
| High | Update `github-workflow-policy-audit.md` to remove stale GraphQL warning note (F-09) |
| Medium | Update `scripts/github/README.md` to be CLI-first (F-03) |
| Medium | Verify referenced files exist in `github-project-management.md` (F-06) |
| Low | Add `flowos-github.ps1`, `Install-FlowOSGitHubCli.ps1`, `tests/*.ps1` to script migration inventory (F-02) |
| Low | Update `github-management-automation.md` migration count (F-01) |
| Low | Tag migration TODOs with safety model (F-07) |
| Defer | Rephrase deleted-script comment in automation doc (F-05) |
| Defer | Resolve existing `TRC-TBD-*` placeholders using the #134 policy (F-10 follow-up) |

---

## No Broad Restructuring in This Pass

Documentation files are not merged or reorganized. Only targeted corrections from the above list will be applied after owner review.

---

## 2026-06-02 Update — #251 Agent Instruction Review

**Command evidence checked:**
- `flowos-github --help`
- `flowos-context --help`
- `scripts/github/flowos-github.config.json`
- `scripts/github/backlog-map.flowos.json`
- `scripts/github/project-fields.flowos.json`
- `.github/ISSUE_TEMPLATE/*`
- `.github/pull_request_template.md`

**Reviewed file groups:**
- Agent instructions: `AGENTS.md`, `CLAUDE.md`, `.claude/agents/*`, `docs/ai/*`, `docs/ai/prompts/*`.
- GitHub/process docs: `docs/process/project-management/*`, `docs/planning/github-workflow.md`.
- Context-index docs: `docs/process/ai-assisted-engineering/*`, `docs/process/context-routing.md`.
- Local tooling and hook docs: `docs/process/local-tooling-environment.md`, `docs/process/quality-gates.md`.

**Updated in this pass:**
- Aligned state snapshot guidance in `AGENTS.md`, `CLAUDE.md`, and `docs/ai/claude-project-instructions.md` with the current exporter: Project items, pull requests, and native relations are treated as incomplete only when the snapshot reports a section-specific warning.
- Aligned PR author guidance in `docs/ai/pull-request-guidelines.md`, `docs/planning/github-workflow.md`, `docs/process/project-management/collaboration-workflow.md`, and `docs/process/project-management/project-field-first-planning-policy.md` with the current PR template sections: `Summary`, `Related Issues`, `Scope / Impact`, `Validation`, `Traceability`, `Notes`.
- Clarified the deleted-script example in `github-management-automation.md` so the replacement CLI command is not shown inside the forbidden-command block.
- Added hook/tool-action behavior and opt-in network metadata checks to `docs/process/local-tooling-environment.md` and `docs/process/quality-gates.md`.
- Documented `flowos-github pr open --issue <N>` as the normal agent PR creation path in `AGENTS.md` and `github-management-automation.md`.

**Safe/current after review:**
- `scripts/github/README.md` is CLI-first and lists configuration files only.
- `docs/process/context-routing.md` keeps local config and generated state snapshots in separate source-of-truth categories.
- `.github/ISSUE_TEMPLATE/*` and `.github/pull_request_template.md` remain the current issue/PR format sources.

**Deferred or owner-decision items:**
- Historical recovery/report docs such as `backlog-normalization-plan.md`, `backlog-governance-recovery-plan.md`, and `github-workflow-policy-audit.md` contain dated command evidence and older drift counts. Treat them as historical reports unless a new planning report updates them.
- Future commands such as `flowos-github report health`, `flowos-github report release-readiness`, `flowos-github report planning`, `flowos-github issue body`, and `flowos-github workflow audit` remain future-work references. They should not be treated as available commands until implemented and visible in `flowos-github --help`.
- Project assignment automation remains partially manual. `flowos-github project sync` exists, but a dedicated `project assign` command is still future work unless implemented in a later tooling issue.
- `TRC-TBD-*` governance placeholders still require owner decision or trace namespace cleanup; this remains blocked by the broader trace ID strategy.
