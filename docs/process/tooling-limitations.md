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
