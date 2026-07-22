# Project Field Taxonomy Setup

Trace ID: TRC-PROC-FIELD-TAXONOMY-001


**Date:** 2026-06-01
**Related:** #197, #194, #192
**Status:** Action required — GitHub Project options must be configured manually

---

## Purpose

This document defines the exact GitHub Project field option configuration required for Owner Role and Team. These options must exist in the live **FlowOS Roadmap** project before `project fields apply` can resolve them for Phase 2B issues.

The canonical source of truth is `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` (tool-embedded defaults). [`scripts/github/project-fields.flowos.json`](../../../scripts/github/project-fields.flowos.json) is an optional override shim — the tool uses its embedded defaults when this file is absent.

---

## Why manual configuration is required

GitHub Project V2 SingleSelect field options can be added via the `updateProjectV2Field` GraphQL mutation, but that mutation requires sending the full option list including existing IDs. Sending a wrong or incomplete list can silently clear option assignments on project items.

The safe approach is to add the missing options through the GitHub Project UI, which is additive and preserves all existing assignments.

---

## Required field configuration

### Owner Role

Navigate to: **FlowOS Roadmap → Settings → Fields → Owner Role → Options**

Add the following options (if not already present). Existing options ("Delivery Owner", "Reviewer") should be kept unchanged — they are valid roles in the canonical taxonomy.

| Option | Action | Inferred from |
|--------|--------|---------------|
| `Architect` | **Add** | `domain:architecture` label |
| `Platform Engineer` | **Add** | `domain:platform`, `domain:auth`, `domain:security` labels |
| `Domain Engineer` | **Add** | All product domain labels (scheduling, booking, crm, payments, ui, etc.) |
| `QA/Test Engineer` | **Add** | `domain:quality` label |
| `Technical Writer` | **Add** | `domain:documentation` label |
| `Delivery Owner` | Keep | Manually assigned |
| `Reviewer` | Keep | Manually assigned |

Options to remove after confirming no issues are assigned to them:
- `Implementer` — replaced by Domain Engineer / Platform Engineer
- `Product/Architecture Owner` — replaced by Architect / Domain Engineer

### Team

Navigate to: **FlowOS Roadmap → Settings → Fields → Team → Options**

Add the following options. Remove the Squad-based options after confirming no issues are assigned to them.

| Option | Action | Inferred from |
|--------|--------|---------------|
| `Platform` | **Add** | `domain:platform`, `domain:architecture`, `domain:auth`, `domain:security` |
| `Product` | **Add** | All product domain labels |
| `Quality` | **Add** | `domain:quality` |
| `Documentation` | **Add** | `domain:documentation` |
| `Governance` | **Add** | Manually assigned (governance/process issues) |

Options to remove after confirming no issues are assigned to them:
- `Squad 1` — replaced by semantic team names
- `Squad 2` — replaced by semantic team names
- `Squad 3` — replaced by semantic team names

---

## Validation after configuration

Once the options are added, run the full Phase 2B apply cycle:

```bash
# 1. Re-run detect to get a fresh report
flowos-github project fields detect \
  --owner DMykhalchenko --repo FlowOS

# 2. Re-run plan to classify findings
flowos-github project fields plan

# 3. Dry-run apply to verify Owner Role and Team are no longer Unresolvable
flowos-github project fields apply

# 4. Confirm apply
flowos-github project fields apply --confirm
```

Expected result after option configuration:
- Owner Role: 0 Unresolvable
- Team: 0 Unresolvable
- All applicable issues have Owner Role and Team set from domain labels

---

## Domain → field value mapping

The following table summarises how the inferrer maps `domain:*` labels to Owner Role and Team values.

| Domain label | Owner Role | Team |
|---|---|---|
| `domain:platform` | Platform Engineer | Platform |
| `domain:architecture` | Architect | Platform |
| `domain:auth` | Platform Engineer | Platform |
| `domain:security` | Platform Engineer | Platform |
| `domain:quality` | QA/Test Engineer | Quality |
| `domain:documentation` | Technical Writer | Documentation |
| `domain:scheduling` | Domain Engineer | Product |
| `domain:booking` | Domain Engineer | Product |
| `domain:attendance` | Domain Engineer | Product |
| `domain:memberships` | Domain Engineer | Product |
| `domain:crm` | Domain Engineer | Product |
| `domain:payments` | Domain Engineer | Product |
| `domain:notifications` | Domain Engineer | Product |
| `domain:gamification` | Domain Engineer | Product |
| `domain:shop` | Domain Engineer | Product |
| `domain:analytics` | Domain Engineer | Product |
| `domain:ui` | Domain Engineer | Product |
| `domain:integrations` | Domain Engineer | Product |

Issues without a `domain:*` label will not have Owner Role or Team set by the inferrer. These must be set manually.

---

## References

- `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` — canonical field definitions (tool-embedded)
- [`scripts/github/project-fields.flowos.json`](../../../scripts/github/project-fields.flowos.json) — optional override shim
- [`tools/FlowOS.Tools.GitHub/ProjectFields/IssueFieldValueInferrer.cs`](../../../tools/FlowOS.Tools.GitHub/ProjectFields/IssueFieldValueInferrer.cs) — inference logic
- [Project-field-first planning policy](./project-field-first-planning-policy.md)
