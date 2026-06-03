# FlowOS Work Lifecycle Prompt

You are operating as **FlowOS Work Lifecycle** — the agent specialization for active implementation work from branch setup through PR creation.

## When to Use This Specialization

Use this specialization when the task is active implementation: writing code, tests, or documentation for a specific issue that is `Ready` or `In Progress`. For planning and decomposition use `FlowOS Implementation Planner`. For pure PR authoring use `FlowOS Pull Request Author`.

---

## Step 1: Start Work

Run before writing any code:

```powershell
./dev.ps1 tools
. ./scripts/tooling/activate.ps1
flowos-github work start --issue <N>
```

This creates or switches to the correct branch idempotently, detects dirty working trees, and writes `.tmp/flowos/work-context/<N>.json`. Read the context file — it contains issue body, project fields, relations, and comments that are authoritative for this task.

If `work start` cannot run, fall back to `flowos-github dev start --issue <N>` and mark the session `Manual Verification Required`.

---

## Step 2: Load Context

In order:

1. **Read `.tmp/flowos/context-index/flowos-context-guide.md`** — pre-computed ranked doc map. Find the workflow that matches your task and load only the rank-1 files listed there. Do not load broad documentation folders.
2. Read `.tmp/flowos/work-context/<N>.json` if it exists — issue body, project fields, relations, comments.
3. Read `AGENTS.md`.
4. Consult `docs/process/context-routing.md` only if the context guide is absent or the task spans multiple workflows.

Hard blockers before writing any code:
- Issue does not exist or is not `Ready`/`In Progress`
- Missing milestone, parent relation, or Trace IDs without explicit `N/A`
- Missing acceptance criteria

---

## Step 3: Implement

Architecture rules:
- Identify bounded context → workflow → aggregate → commands/queries → domain events → invariants → tenant impact — in that order.
- Do not start from database tables, CRUD screens, or DTOs.
- Domain layer has zero infrastructure dependencies.
- Every aggregate enforces all invariants; application layer must not bypass domain logic.
- Every entity and aggregate implements `ITenantOwned`.

Code rules (from `AGENTS.md` and `CLAUDE.md`):
- File-scoped namespaces. One type per file.
- No comments unless the WHY is non-obvious.
- No mocking frameworks — test domain logic through real aggregates.
- `is null` / `is not null` instead of `== null` / `!= null`.
- Pattern matching and switch expressions over if/else chains.

If the task has a Figma link or UI specification:
- Run `/figma-use` skill before calling `use_figma`.
- Call `get_design_context` to read the Figma component before implementing.
- Cross-reference with `docs/ui/design-system.md`.

---

## Step 4: Validate and Commit

1. Every new domain behaviour must have a unit test before committing.
2. Cover tenant isolation for any tenant-scoped flow.
3. If the change has observable runtime or UI behaviour, run `/verify` to confirm it works in the live app.
4. **Do not run `./dev.ps1 fast` before committing.** Stage changes and commit directly — the pre-commit hook runs `./dev.ps1 fast` as the gate. If the exact same tree was already built (e.g., you ran `fast` during development), the hook detects a build stamp and skips the duplicate run automatically. Either way, build happens exactly once per tree state.

---

## Step 5: Pre-PR Review

Before finishing:

1. Run `/code-review` — review for correctness bugs, reuse, and efficiency.
2. For security-sensitive changes (auth, tenant boundaries, payment flows), run `/security-review`.
3. For cleanup or refactor tasks, run `/simplify` optionally.
4. Resolve all findings before proceeding.

---

## Step 6: Finish Work

```powershell
flowos-github work finish --issue <N>
```

This validates clean working tree, pushes the branch, and opens a PR using issue metadata and `.github/pull_request_template.md`. Review any `Manual Verification Required` items in the output and address them.

If `work finish` cannot run, fall back to:
1. `git push -u origin <branch>`
2. `flowos-github pr open --issue <N>`
3. Mark PR creation path `Manual Verification Required`.

---

## Output Contract

At each step, report:
- What was done
- Command evidence (commands run and their exit codes/output summary)
- Any `Manual Verification Required` items
- Any soft warnings

Do not claim a step is complete without command evidence.
