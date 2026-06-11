# GitHub Relations Setup

Trace ID: TRC-PROC-GITHUB-RELATIONS-001

## Purpose

Define a safe, repeatable, idempotent process to apply and verify GitHub issue hierarchy and dependency relations for FlowOS planning.

This document does not mutate live state by itself.

## Preconditions

- `gh` CLI is installed and authenticated.
- Repository is selected as `DMykhalchenko/FlowOS`.
- Executor has `triage`, `write`, or `admin` permissions appropriate for issue relation updates.
- Relation mutation commands are validated against current `gh` CLI/API support before use.

## Canonical Rules

- Use sub-issues for parent/child hierarchy.
- Use `blocked by` / `blocking` relations for dependencies.
- Use PR Development links (`Closes #...`, issue links) for execution trace.
- Keep issue body links only as fallback/human-readable mirrors.

## Manual Verification Checklist

1. Open parent issue and confirm expected sub-issues are listed under Relationships/Sub-issues.
2. Open each blocked issue and confirm dependency indicators show the expected blocker(s).
3. Confirm GitHub Project parent/sub-issue fields reflect hierarchy.
4. Confirm blocked items visibly show dependency status in issue/project views.
5. Confirm active PRs are linked through Development/Related Issues and close only intended leaf issues.

## Execution Placeholders

### Set sub-issue relationships

Status: TODO - verify exact command support in current `gh` version/session.

If unsupported in CLI session:
- Apply via GitHub UI: issue -> Relationships/Sub-issues -> add parent/sub-issue.
- Record manual completion in tracking notes/PR checklist.

### Set dependency relationships (`blocked by` / `blocking`)

Status: TODO - verify exact command/API support in current `gh` version/session.

If unsupported in CLI session:
- Apply via GitHub UI: issue -> Relationships -> add blocked by/blocking issue.
- Record manual completion in tracking notes/PR checklist.

### Verify relations via CLI/API

Status: TODO - verify query shape against current GraphQL/API schema in this environment.

Suggested verification approach:
- Query each target issue for parent/sub-issue and dependency relationship fields.
- Compare actual relations against planned mapping.
- Emit a diff-style report: missing, extra, mismatched relations.

### Check project fields

Status: TODO - verify available project field commands for current `gh`/Project configuration.

Manual fallback:
- Open project board item details and confirm parent/sub-issue metadata and status alignment.

## Safety Notes

- Do not rely on issue body parent links as canonical hierarchy.
- Keep commands idempotent and rerunnable.
- Use small batches and post-condition verification to reduce failure risk.
- If tooling limitations block mutation, document limitation and fallback steps in the same change.
