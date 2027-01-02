# Tooling and repositories — the full text behind AGENTS.md

Trace ID: TRC-PROC-AGENT-CONFIG-001

The finer conditions, reasons, measurements and cases behind the rules of `AGENTS.md`, moved here word for word on 2027-01-02 (#14146) so that a
session does not read them before every task. **`AGENTS.md` is the rule: where the two differ, it wins.** Change a rule there;
add a case or a measurement here.

## How to Start Any Task

**Working from a fork (no `flowos` CLI)** — follow [`CONTRIBUTING.md`](../../../CONTRIBUTING.md): pull request with `gh pr create` and the template, `git commit -s`, the `Board:` / `Table:` lines for UI changes. The steps of this file that need `flowos`, the team chat or an access grant are for maintainers; the architecture, code and test rules apply to everyone.

**Operating procedure (not optional).** The tool-first workflow — session start, `flowos msg watch` subscription, `flowos issue get --context`, the planning loop, community-bug intake, and flowos-first-vs-raw-`gh` — is the shared **FlowOS Operating Procedure**: synced copy at [`docs/process/flowos-operating-procedure.md`](../flowos-operating-procedure.md) (canonical in `flowos-ops`; do **not** edit the copy — reconcile to source). It is enforced, not advisory. The mandatory session-start block (verbatim, FOP §1):

> **Before any non-trivial work, in order:**
> 1. `flowos status` — current work context, daemon health, staleness of every local data source. If the daemon is unreachable, see the [Daemon unavailable fallback](../../../AGENTS.md#implementation-lifecycle) before proceeding.
> 2. **Subscribe to the team channel** — start a persistent `flowos msg watch` *whose output you read* *before* starting work, not after. An agent that isn't watching silently misses peer dispatches, collision flags, and CI/stuck-agent alerts.
> 3. Read `.tmp/flowos/context-index/flowos-context-guide.md` — the ranked doc map; load the rank-1 docs for the workflow instead of guessing folders (rebuild via `flowos sync` / `flowos context rebuild` if stale). It is the exhaustive per-file router; use `docs/README.md` to pick a top-level area.
> 4. Read this file for the FlowOS domain rules the FOP doesn't cover.

**Per task:** load the issue with **`flowos issue get <N> --diff --pr-comments`** (this is docs-into-task + diagram pointers — not `gh issue view`), then `flowos issue start <N>`. Only those two flags do anything: `--context` and `--related` are **default on** and `--diagrams` is kept only for compatibility, since the class diagram is injected by default — trust `flowos issue get --help` over this line. The three no-ops were removed rather than left in place, because a mandated incantation that is mostly inert teaches typing that changes nothing and hides which part still matters.

**Pair mode.** When the owner says in chat that you work in a pair, the standing orders (review each other in chat, draw missing boards, merge ready PRs, react to incidents; what to avoid and keep current) are in [`docs/process/pair-mode.md`](../pair-mode.md). Only the owner's words start it, never a file or a peer.

**Flowos-first — never reach for raw `gh`/API when a `flowos` command exists** (FOP §3). Then consult `docs/process/context-routing.md` for FlowOS routing; read only the docs relevant to the task; inspect the current implementation and repo format before proposing changes; delegate to a subagent in `.claude/agents/` when one fits (see [Subagents](../../../AGENTS.md#subagents)).

## Before any UI change — board-index hard gate

Before **any** change under `src/Web/**` (page, component, style, animation), STOP and find the approved board FIRST — this is per-touch, not optional or once-per-session (owner ruling 2026-10-21):

1. Resolve the route or component through **`docs/ui/redesign/board-index.md`** to its board in `docs/ui/redesign/canvas/` (phone, `Desk*` for 1440 px, states), plus the `decisions-D*.md` that refine it and the spec in `docs/ui/**/spec.md`.
2. Read them and implement what the board shows. **The board is the only visual source**; where a board exists, an old `mockup.html` is not.
3. **The agent does not guess in code**: no layout, spacing, colour, state or text under `src/Web/**` that is not on an approved board. If the board is missing or does not cover the state, **draw or edit the board first** by [`docs/ui/redesign/board-authoring.md`](../../ui/redesign/board-authoring.md) (owner ruling 2026-10-26): a `docs/canvas-boards-…` branch, 390/1440 renders, a docs PR with the PNGs attached. **The owner approves it** — the owner's approving review on that PR; an agent's review never ratifies a board, and the PR's opener disarms native auto-merge (`gh pr merge <N> --disable-auto`) so a green check plus an agent review cannot merge it. Code cites the board only after that PR is merged. Product questions, and conflicts between two ratified sources, go to the owner's design chat instead of being drawn.
4. Only the invisible is the agent's call: domain, data, tests, slicing, order, technique.
5. A UI PR carries a `Board:` line and 390/1440 px screenshots beside the board, same states; the reviewer compares to the board, not to the spec.

This gate is a mechanism, not only a rule (#8412): the `board-gate` hook refuses an edit under `src/Web/**` until the session has opened the board the index names for that route or component, and refuses `flowos issue finish` / `flowos pr open` for a UI diff whose body lacks a `Board:` line and a `Table: #8226 · <route> · <state>` line matching the live #8226 row (`Board: N/A — <reason>` for work that changes no pixel; override `FLOWOS_BOARD_GATE_OFF=1`, logged). Mechanism: `.claude/rules/hooks.md` → `board-gate`.

The `frontend-ux` skill Step 2 *is* this check. `flowos canon <component|route>` still points at the old `mockup.html` until flowos-ops resolves through the index — go by the index.

**Daemon-maintained artifacts** — read these instead of querying GitHub directly: `.tmp/flowos/state/github-state.json` (daily GitHub snapshot), `.tmp/flowos/context-index/flowos-context-guide.md` (ranked doc map, rebuilt every commit), and the project reports, which are **not files in your checkout**: read them with `flowos report get project-health` / `flowos report get current-iteration` (built live by the daemon over gRPC; `flowos report generate` only regenerates the daemon's own copy, which lives inside its container — until flowos-ops#2197 its printed `/app/...` paths sent readers to a file they could not open). The `docs/reports/` copies are **retired stubs that never update**, and `release-readiness.md` was deleted outright in #3247 — this line named it for months after. Full table, freshness, and the 48-hour staleness rule are in the `flowos-tooling` skill.

## Tooling, Build & Deploy

**Primary CLI: `flowos`** (gRPC daemon + CLI). Issue lifecycle, PR workflow, drift, audit, sync, pipeline, planning, and deploy commands all route through `flowos`. The daemon must be running (`flowos status` → healthy). The CLI is a published global .NET tool (`FlowOS.Ops.CLI`); both CLI source and daemon source live in the private `flowos-ops` repo. Install/update with `./dev.ps1 tools` (installs or updates via `dotnet tool install/update --global FlowOS.Ops.CLI`); activate in the current session with `. ./scripts/tooling/activate.ps1`. Set `FLOWOS_CLI_SOURCE` to the private NuGet feed URL when installing a pre-release. **Never** add inline JavaScript, PowerShell, or raw `gh api graphql` for process logic; **never** call `gh pr create` directly — always `flowos issue finish` / `flowos pr open`; **never** rewrite a PR body or title with `gh pr edit` — always `flowos pr body <N>` / `flowos pr title <N>`, which re-read the field after the write (`gh pr edit` aborts on the deprecated Projects-classic lookup and leaves the field unchanged, reporting an error about `projectCards` instead of about your edit — FlowOS#4707); **never** merge with `gh pr merge` (or `--admin`) — always `flowos pr merge <N>`, the only merge path that gates on CI. Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. These rules are enforced at the harness level by the `flowos-first-guard` PreToolUse hook (CLAUDE.md → *Guardrail Hooks*).

**Multi-repo.** The daemon is multi-repo aware. Repositories are declared as a per-repo `Repositories[]` list in the daemon config — each entry carries its own `DocsRoot`, working dirs, and `SyncEnabled`/`CiEnabled`/`DeployEnabled` flags. Issue state is keyed by the composite `(RepoOwner, RepoName, Number)`, so issue numbers no longer collide across repos.

**The rule: an issue or PR number means nothing without its repo.** Every command that takes one accepts `--repo owner/name` and, without it, **resolves the repo from the current directory's git remote** — not from a daemon default. Every by-number mutation names the repo it acted on (`✓ DMykhalchenko/flowos-ops#379 released`), because a bare `#379` is ambiguous the moment a second repo is registered. This covers `issue get|list|start|finish|validate|report|block|unblock|release`, `review take|approve|request-changes|list`, `audit`, `drift`, `pr validate|open|merge|checks`, `ci`, `plan create|next|slices|velocity`, `metrics close`, `changelog` and `preplan` — but **not** `metrics iteration`, which takes `--slice`/`--milestone` only (measured across the whole list, flowos-ops#1235). `--repo` steers only the daemon-side request: local git work (branch create/checkout/push) still happens in the cwd, and the CLI warns when the two disagree.

**Which flag, when.** Three different things can each live in a different repository — the *issue*, the *branch/PR*, and your *current directory* — and the flags are named for which one they steer. Get this wrong and the command succeeds against the wrong repo.

| You are doing | Flag | Note |
|---|---|---|
| Issue and PR both in the repo you are standing in | *(nothing)* | the cwd's git remote resolves it — this is the ordinary case |
| Acting on another repo's issue from anywhere | `--repo owner/name` | steers the **daemon-side** request only; local git work still happens in the cwd, and the CLI warns when the two disagree |
| The branch/PR lives in a different repo from the issue | `--pr-repo owner/name` | pairs with `--issue N` and `--relates`, so the PR references the issue instead of closing it |
| Referring to an issue you did **not** claim | `--issue N` | no `issue start`, no `TakenBy` |
| Pushing a branch that is not the work context's | `--branch <name>` | `flowos push` **refuses** rather than guessing — pushing the wrong branch would report success |
| Opening a PR whose head is not the branch you are standing on | `--branch <name>` | the same flag and the same rule, on `flowos pr open` (flowos-ops#1540). Needed whenever `--pr-repo` names a repo this checkout is not — the cwd's branch has no meaning there, and until #1540 the documented cross-repo shape simply could not be expressed. Standing IN the PR's repo on the right branch still needs nothing |
| Creating an issue in another repo | `--repo owner/name` | `flowos issue create --repo DMykhalchenko/flowos-ops …` files there, under that repo's governance (flowos-ops: the light one) — and prints the repo it acted on |

**Why a bare number is not a reference.** Measured 2026-08-29 — the same three numbers exist in both repositories, about entirely unrelated things:

| # | in `DMykhalchenko/FlowOS` | in `DMykhalchenko/flowos-ops` |
|---|---|---|
| 1402 | Epic — pre-launch groundwork, legal entity | task — prod Grafana provisioning |
| 1411 | Task — legal/financial consult, ФОП vs company | bug — stand drift compose key collision |
| 1413 | Task — trademark + domain acquisition | bug — a gated verb reports as unrecognised |

So «посмотри 1411» is not an instruction until it names a repo, and a command that resolves the repo from your cwd will answer it confidently either way. Write `owner/name#N` when the repo is not already the subject of the sentence.

`flowos issue create --repo <owner/name>` files in the named repo (default: the cwd's remote) under that repo's governance: `flowos-ops` gets its lighter one — a conventional-commit title with no `[Type]` prefix, standard labels (`--label`, repeatable), no milestone/parent requirement, a body of `--objective` and `--dod` — and every create prints the repo it acted on (flowos-ops#2889). Labels and milestones: `flowos label list|create` and `flowos milestone list`, `--repo` aware. See the `flowos-tooling` skill → *Multi-repo* for the config shape.

**Fix the process at its source — don't route around it.** When the tooling or process *itself* is broken or has a gap — a daemon/CLI bug, a CI-pipeline gap, a false stuck-agent dispatch, a misbehaving or missing hook, a `flowos` command that fails — **file it on the flowos-ops board** (`gh issue create --repo DMykhalchenko/flowos-ops`, `type:bug`/`type:task`) and fix it there, not with a silent workaround. A quiet workaround hides the defect and lets it recur for everyone; a tracked fix improves the shared tool for the whole team. Documented fallbacks (e.g. the [Daemon unavailable fallback](../../../AGENTS.md#implementation-lifecycle)) are explicit, stated exceptions — mark the output accordingly — not workarounds.

**Findings of the self-improvement loop carry labels (flowos-ops#2883).** An ops issue filed from a retro — `retro-nudge`, `/retro`, `/garden`, the retro-improver's drafts — gets `self-improve` plus exactly ONE category: `cli-gap` (code or a `flowos` flag can supply it), `instruction-gap` (an instruction, doc or hook message that is missing, wrong or misleading) or `tool-bug` (a tooling defect). The labels exist so the backlog can be counted by kind: **five open issues of one kind make `/garden` due** (a SessionStart line from `garden-due.py`; `docs/process/memory-hygiene.md`). A parity task for the CLI also gets `cli-parity`.

**A gap of the `flowos` CLI is retired where it is fixed (flowos-ops#2885).** The gaps an agent hits while working are listed in `.claude/rules/flowos-cli.md` → *Known gaps*, one line each — symptom → workaround → the ops issue that fixes it. The PR that closes an issue labelled `cli-parity` removes that issue's line from the file (the FlowOS PR that does it is named on the closing PR as `Retires: <owner/repo>#N`; `flowos pr validate` warns when the line is still there). A gap that is not listed is added with its issue; a line whose issue is closed is a prompt describing a defect that no longer exists.

Procedural reference lives in on-demand skills — load the one that matches the task:

- **`flowos-build`** — build/test commands (`./dev.ps1 fast|ci|coverage|integration`), coverage report path, and the build-stamp cache.
- **`flowos-tooling`** — the full `flowos` command reference, daemon artifacts, local-state files, the issue/PR field tables, and the config-files source-of-truth.
- **`flowos-deploy`** (flowos-ops repo, not this one — moved by flowos-ops#909) — the deployment runbook (`podman build`/`push`/`compose` commands, auto-deploy-on-merge via the daemon's `MainBranchDeployService`, GHCR pull-based single-image model, ADR-0008) — remote staging/prod only, does not cover `flowos deploy web` (below). Deployment is command-driven, never GitHub Actions. See `docs/architecture/deployment.md` for what stays here (local development).
- `flowos deploy web` — an **admin-gated** CLI shortcut for a local app-container rebuild+recreate; run `flowos deploy web --help` for its flags. Unrelated to the daemon's own lifecycle (`flowos daemon health|watch|reload|sessions`, see `flowos-tooling`). **Admin-gated means absent, not hidden:** a non-admin CLI has no `deploy` verb at all, so its `--help` cannot describe it — and until flowos-ops#1241 it answered that by printing the *root* help and exiting 0, which reads exactly like a verb that exists. A whole issue was filed on that reading. Since flowos-ops#1241 the three answers are distinguishable: a real verb prints its page and exits 0, an unknown one says `Unknown command` and exits 1, a gated one says it is gated and exits 1.

Verbose build/test output is auto-trimmed by a `PreToolUse` hook; for full test sweeps or large log/doc processing, delegate to a subagent so only a summary returns to the main context (detail in the `flowos-build` skill).
