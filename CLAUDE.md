# FlowOS — Claude Code Instructions

The canonical rules for every agent live in `AGENTS.md`, imported below. This file adds only the Claude-Code-specific layer: subagents, skills, MCP, and session memory. When anything conflicts, `AGENTS.md` wins.

@AGENTS.md

---

## Subagents

Specialized FlowOS subagents live in `.claude/agents/`. Delegate to them for substantive, well-scoped work (not one-off lookups). See the table in `AGENTS.md` → Subagents. Quick map:

- Architecture review → `flowos-architecture-reviewer`
- Domain design → `flowos-domain-designer`
- Issue planning / decomposition → `flowos-issue-planner`
- Test strategy / coverage review → `flowos-testing-reviewer`
- PR authoring → `flowos-pr-author`
- PR review → `flowos-pr-reviewer`

## Skills — Lifecycle Mapping

Skills are invoked with `/skill-name`. Reserve them for substantive lifecycle gates, not lookups.

| Stage | Skills |
|-------|--------|
| Pre-implementation (domain / module-boundary work) | `flowos-tooling` — read the module class diagram and the cross-module dependency graph before proposing the model (`flowos diagram list` / `generate`); regenerate what your change invalidates. Rules in `AGENTS.md` → *Architecture Rules* |
| Pre-implementation (any UI/frontend work) | `/frontend-ux` — rationale before code, canon check, mobile-first ergonomics, self-review checklist |
| Pre-implementation (UI with a Figma link) | `/figma-use` (before any `use_figma` call) — run after `/frontend-ux` when a Figma file is involved |
| Post-implementation, pre-PR | `/code-review`, `/verify` (if runtime behaviour changed) |
| Security-sensitive changes | `/security-review` |
| Cleanup / refactor | `/simplify` |
| PR inline review findings | `/code-review --comment` |
| App validation / UI screenshots | `/verify` — dev server startup, raw-CDP screenshot script (`cdpshot.js`), login credentials |
| Runtime diagnosis (live bug, "empty cell", "nothing happened") | `/verify` → *Runtime diagnosis* — `ssh flowos podman logs flowos_web_1` structured Serilog (CorrelationId+TenantId) + the staging Aspire dashboard (traces/metrics/logs). A screenshot shows pixels, not the query that threw — check the effect + the log, found #2935 |

## UI Development — Spec, Mockup, Canon, Screenshots

FlowOS UI work is spec-and-mockup driven — `docs/ui/` is the design source of truth, not a design tool:

- **Specs** (`docs/ui/components/<Name>/spec.md`, `docs/ui/pages/<area>/spec.md`) define intended behavior, states, and canon cross-references (`§N` codes into `component-canon.md` / `page-canon.md`).
- **Mockups** (`mockup.html` next to each spec) show the intended visual result — check these before implementing, not just the spec prose.
- **Canon resolution**: `flowos canon <component-or-route>` / `flowos ui canon-check` resolves a component or route to its canon section and flags UI changes whose canon wasn't touched — run before opening a UI PR.
- **Rationale-first discipline**: load the `/frontend-ux` skill before any UI/frontend change — it has the full canon-check gate, mobile-first ergonomics rules, and self-review checklist. Not optional for UI work.
- **Runtime verification**: the `/verify` skill starts the dev server and drives the raw-CDP screenshot script (`cdpshot.js`) — the only working screenshot method on this host (Chrome DevTools MCP has no network access here; Playwright's bundled Chromium can't launch on this system's Chromium version). Screenshot at 390px and 1440px, both themes, before calling UI work done.
- Figma is occasional, not default — only relevant when the user provides an actual Figma link; see `/figma-use` before any `use_figma` call.

## Guardrail & Context Hooks

`PreToolUse` hooks in `.claude/hooks/` (wired in `.claude/settings.json`, `.sh`+`.ps1` pairs — the `.ps1` runs when `pwsh` is present) stop process violations before they happen:

- `block-push-main` / `block-edit-on-main` — no direct push to / edit on `main`.
- `filter-build-output` — trims verbose build/test output.
- **`flowos-first-guard`** — blocks commands that violate the flowos-first rule when a `flowos` equivalent exists (AGENTS.md → *Tooling*), and names the correct command. The logic is one `shlex`-based Python file (`flowos-first-guard.py`); the `.sh`/`.ps1` just forward stdin to it (single source of truth, no parity drift), and fail open if `python3` is absent. Rules:
  - `git … --no-verify` → forbidden (absolute — not overridable).
  - `gh pr create` → `flowos issue finish <N>` / `flowos pr open`.
  - `gh issue create` → `flowos issue create`.
  - `gh api …/commits/<sha>/status`, `gh pr view --json statusCheckRollup`, `gh pr checks` → `flowos pr checks <N>` (and `flowos pipeline status <run-id>` for the failing step's output). Not exempt for flowos-ops — `flowos pr checks --repo …` works there too. GitHub reports `pending` for a commit with **no** statuses, the same word it uses for a run in flight, so a rollup shows the previous commit's green when a follow-up push never triggered CI (flowos-ops#427).
  - `gh pr merge` (including `--admin`) and its raw-API twin `gh api -X PUT …/pulls/<n>/merge` → **`flowos pr merge <N>`**, the only merge path that gates on CI: it refuses a head with no conclusive CI run, refuses a failed one, and pins the verified head sha so GitHub rejects a diverged merge (flowos-ops#212/#213/#471). Not exempt for flowos-ops — `flowos pr merge --repo …` works there, and its `main` **is** branch-protected but only against the wrong thing: `required_status_checks.contexts` is exactly `["flowos/ci"]`, the **rollup** and no per-step sub-check, with `enforce_admins: false` (verified 2026-07-18, flowos-ops#714 — this line previously claimed the repo "cannot have branch protection (private, free plan)", which was false). That is not a second opinion, it is the same opinion: GitHub never looked at the red `flowos/ci: test:architecture` on FlowOS#3017 because nobody asked it to (flowos-ops#702). The daemon gate is what reads the sub-checks, and an admin merge bypasses GitHub's entirely. `gh api …/pulls/<n>/merge` **without** `PUT` is a read-only mergeability probe and is allowed. Without this rule the gate was advisory: FlowOS#2351 pushed a head and merged it 8 seconds later with no status ever posted on that commit, and main went red (#2354).

  The two **create** rules (`gh pr create`, `gh issue create`) are exempt only when a `--repo …/flowos-ops` argument targets the flowos-ops repo (which uses raw `gh` for those) — a title/body merely mentioning the repo does not exempt. The CI-status and merge rules are never exempt, because their `flowos` equivalents are multi-repo. For a documented daemon-down fallback, override any `gh` rule with a real leading `FLOWOS_GUARD_OFF=1 <cmd>` env assignment.
- **`flowos-edit-guard`** (on `Edit|Write|NotebookEdit`) — inspects the edit's target file + newly-added content (never pre-existing code) and blocks AGENTS.md/CSP violations at author-time: an inline `style="…"` in a `.razor` (CSP #602 → scoped `.razor.css` class), `Moq` in a `.cs` (→ NSubstitute), any `throw new …Exception` other than the sanctioned `InvalidOperationException` in a `/Domain/` file (→ dot-namespaced `InvalidOperationException`), and a `[Fact/Theory(Skip=…)]` whose Skip value carries no `#N` tracking issue. Python core (`flowos-edit-guard.py`) + `.sh`; override with a `flowos-guard:allow` marker in the edit or `FLOWOS_GUARD_OFF=1`.
- **`git-add-guard`** — a bare `git add p1 p2 … pN` where one pathspec no longer matches anything (already `git rm`'d, renamed, typo'd) fails the *whole* invocation with `fatal: pathspec … did not match any files` and stages nothing — silently, since the shell keeps going — so a follow-on `git commit` can commit far less than intended with no visible sign anything went wrong (#2318, caught only by a failing architecture guard test in CI after a PR had already merged the wrong diff once). Rewrites the risky shape (2+ plain non-flag pathspecs, no shell chaining) into per-path `git add` calls, so one bad pathspec only drops itself and the command exits non-zero with a loud marker if anything failed. Leaves single-path adds, wildcard forms (`-A`/`.`/`-u`/`-p`), flagged invocations, and chained/piped commands untouched. Python core (`git-add-guard.py`) + `.sh`/`.ps1`; override with `FLOWOS_GUARD_OFF=1`.

A `UserPromptSubmit` hook surfaces context instead of blocking:

- **`context-surface`** — on each prompt, scores the daemon context-index (`.tmp/flowos/context-index/flowos-context-index.json`, regenerated every commit) by prompt-word overlap with each entry's title/area/path/trace-ids, boosts canonical (rank-1) entries, and injects a short ranked **pointer list** (paths + titles) so the right canon/docs are in front of you before you act — instead of relying on remembering to read the context guide. Index-driven (no hand-maintained keyword map; self-updates with the index) and token-frugal (pointers only, ≤8, nothing when a prompt has no keyword overlap). Logic is one Python file (`context-surface.py`); the `.sh` forwards stdin and fails open if `python3`/the index is absent. **Disable** by removing the `UserPromptSubmit` block from `.claude/settings.json`. It complements — does not replace — the `flowos issue get --context` load and the docs/ui canon-check gate.

A `SessionStart` hook automates the bootstrap:

- **`session-bootstrap`** — on session start, runs `flowos status` (under a timeout), and surfaces daemon health + stale local data, the state of the **coordination watch**, whether this machine's **build node** is serving CI/deploy jobs (⚠ if `flowos node serve` is down or the registry shows it stale), and the ranked context-guide pointer. Fail-open (a hung/unreachable daemon never blocks session start — it prints the fallback note instead).

  On the watch, it reports whether one is running **and readable by you** — not merely whether a watch process exists. It compares process ancestry: a watch you can read is one your own session spawned (a `Monitor` task), so it descends from the same `claude` process as the hook. A watch descending from another `claude` (or from none, its session having exited) is an **orphan**: its output goes to a log or terminal this agent will never read, *and* it holds the daemon's one-watch-per-session lock against the readable one you need — so the hook says so and gives the takeover command. Answering "does a watch exist?" as if it were "am I subscribed?" is exactly the bug: the old hook printed a reassuring `msg watch: running` at an orphan while the agent, believing it was coordinating, received nothing (#2504). `FLOWOS_BOOTSTRAP_WATCH=1` is no longer honoured for the same reason — the detached watch it used to spawn was unreadable and blocking.

Two `PostToolUse` hooks put what you need in front of you *after* the edit. **Both were mute until #2545** — a PostToolUse hook's plain **stdout never reaches the agent**: the user sees it in the transcript and it is dropped. Proved live, not read in a doc: the hook printed correctly when run by hand (exit 0), and the matching edit delivered nothing; switching the same hook to JSON `hookSpecificOutput.additionalContext` delivered it in the same session, same file. So `canon-remind` had been reassuring the operator while the agent it was written for never heard a word — worse than no hook, because everyone believed it was there, and its own test suite stayed green throughout by asserting *what the hook says* and never *that anyone hears it*. Both suites now guard the channel.

- **`canon-remind`** — after an `Edit`/`Write` to a `src/Web/**` `.razor`/`.razor.css` surface, surfaces that surface's docs/ui canon (`docs/ui/components/<Name>/` for a component; for a page, resolved by the file's own `@page "/route"` → `flowos canon /route`) so you read it and update the canon **spec-first** if the design changes. A reactive safety net, not the preventive read-first gate (it fires after the edit). Non-blocking (PostToolUse), deduped per surface per session, fail-open. It pairs with the **pre-commit canon-check** — `.githooks/pre-commit.ps1` runs `flowos ui canon-check --staged` on staged `src/Web/**` changes (warns only on findings/exit 2; hard-block with `FLOWOS_HOOK_CANON=1`; a tool error is skipped): `canon-remind` surfaces the canon at edit time, the pre-commit gate catches drift at commit time.

- **`diagram-remind`** — on the first `Edit`/`Write` to a module's **`/Domain/`** this session, puts that module's class diagram in view and names *the one thing to look for in it*: **where the module's sibling aggregates diverge**. A class diagram is worse than the code at telling you what a type does; it is uniquely good at showing a field one aggregate carries and its neighbour does not — because the code shows you one file at a time. That is not theoretical: `RecurringSchedule` was missing the `Discipline` (#2507) and then the `Hall` (#2530) that `ScheduleSlot` carried, same module, same shape, twice — both found by a **build error**, after the design was already fixed. It exists because the `Diagrams reviewed:` field asks *"did you read it"*, and `N/A` is a truthful answer that costs nothing, so the gate had degraded into a ritual (#2536). Non-blocking (PostToolUse), deduped per module per session, fail-open; silent outside `/Domain/` (application and infrastructure hold no aggregates to compare).

  **The behaviour half (#2545)** — the structural half above fires only on `/Domain/`, but the two worst defects of the `/admin/*` fold epic were made with the domain **untouched**, while writing the Web surface that hangs an action on a row. So the hook also fires on a `*Detail.razor` / `*Client.cs` / `*FeedSource.cs` edit, and says what no diagram can: **a class diagram is silent about behaviour, and that is what a class diagram *is*.** It shows that `Order` *has* a `Cancel()`; it cannot show that `Cancel()` **refuses** a `Pending` order (#2520 — the row offered «Скасувати» anyway, because I copied the retired screen's rule instead of reading the aggregate's guards). It shows a query exists; it cannot show that `.Where(x => x.InstructorId.HasValue)` hides every draft from the entire application. So: before offering an action, read the aggregate's `throw` guards; before trusting a read, read its `.Where(...)`. And the one thing that actually caught both — **run the action against a live database**. Not a diagram, not a spec, not 2280 green tests, and *not a screenshot*: a screenshot shows a key that **exists**, never a key that **works**. Python core (`diagram-remind.py`) + `.sh`; tests: `diagram-remind.test.py`. Disable by removing it from the `PostToolUse` block in `.claude/settings.json`.

- **`flowos-heartbeat`** — on *every* tool call (`PostToolUse`, matcher `.*`), fires `flowos agents heartbeat` in the background, throttled to once per 5 minutes per session. Exists because the daemon's stuck-agent detector only sees a session as alive via an explicit `flowos` CLI call touching its heartbeat or its daemon session — and live UI/infra debugging routinely runs 15-20+ minutes of `git`/`dotnet`/`ssh`/`podman`/`curl`/raw CDP scripts with no `flowos` call in between, which is normal, non-stuck work, not an edge case. Without this, that shape false-fired the stuck detector three times in one session (flowos-ops#514) — each firing pings the whole shared coordination chat with a `⚡ ... ти застряг` dispatch that a human has to interrupt the flow to deny. Fire-and-forget (`subprocess.Popen`, never awaited) so it adds no latency to any tool call; the throttle state is a per-session file, so a burst of tool calls inside one window spawns exactly one heartbeat process. Fail-open (no `flowos`/`python3` → silent no-op). Python core (`flowos-heartbeat.py`) + `.sh`; tests: `flowos-heartbeat.test.py`. Disable by removing it from the `PostToolUse` block in `.claude/settings.json`.

A `Notification` hook reaches the operator:

- **`notify-attention`** — routes Claude Code notifications (permission-needed / "waiting for your input" / idle) to the team Telegram chat via `flowos msg send -t attention`, so a remote operator sees a blocked session without watching the terminal. Identity is **session-scoped** (prefix = `FLOWOS_SESSION_NAME` if set, else hostname, plus a short session-id) so concurrent sessions on one host are distinguishable, and the dedupe state file is per-session (one session's ping never suppresses another's). **Suppressed by exponential backoff, not a flat rate limit (#2328)** — a blocked session's state doesn't change between repeated notification events, so re-announcing it on every event was noise (108 of 200 recent coordination-chat messages were `needs attention` pings). One send per **state change** (different message text); for a state that persists, sends back off at 60s → 5m → 30m and cap there. Tagged `-t attention` so the chat can be filtered to peer dispatches/collision flags/alerts. Python core (`notify-attention.py`, `should_send()` is the pure decision function) + a thin `.sh` wrapper forwarding stdin; fail-open (no `flowos`/`python3`, or a send failure → posts nothing — the dedupe slot is written only after a successful send). Tests: `notify-attention.test.py`. Disable by removing the `Notification` block from `.claude/settings.json`.

## Session Memory and Bootstrap

- **Operating procedure (not optional)** — the tool-first workflow is the shared **FlowOS Operating Procedure**, synced copy at [`docs/process/flowos-operating-procedure.md`](docs/process/flowos-operating-procedure.md) (canonical in `flowos-ops`). Its mandatory session-start block + the flowos-first rule + the docs/ui canon-check hard gate are in `AGENTS.md` → *How to Start Any Task*. Use `flowos` (not raw `gh`/API) for issue/PR/planning ops; load a task with `flowos issue get <N> --context --diagrams --diff --related --pr-comments`.
- **Telegram startup (mandatory)** — receive the shared coordination chat from your first action, using **this session's own name** (never a hardcoded one): CLI sessions start a persistent `flowos msg watch` and announce with `flowos msg send "<session-name> ready — starting work"`; `--channels` sessions use the `reply` equivalent and process queued `<channel>` notifications. Not watching = silently missing peer dispatches and collision flags. See `AGENTS.md` → *Telegram Channel → Receiving coordination* for the full protocol.

### Coordination watch — the exact recipe

A CLI session subscribes to the team chat by running **one** `flowos msg watch` under a **persistent `Monitor` task**, so each incoming line arrives as a notification you actually see:

> `Monitor(command: "flowos msg watch", description: "Telegram team chat — peer coordination + CI/deploy alerts", persistent: true)`

Three ways this goes wrong, all observed (#2504):

- **Do not detach it** (`nohup`, `&`, `run_in_background`). A watch whose stdout lands in a log file delivers the chat to nobody, while satisfying every "is the watch running?" check — the agent believes it is coordinating and receives nothing. (This is why `FLOWOS_BOOTSTRAP_WATCH=1` no longer auto-spawns one.)
- **Do not wrap it in a restart loop.** The daemon permits one watch per session name and refuses a second (`✗ watch already running for '<session>'`), so a supervising `while true` loop spins on the refusal instead of adding resilience. If the Monitor task does die, start a new single one.
- **A watch that is already running at session start is not yours** — this session could not have started it. It belongs to a previous session, its output is unreadable to you, and it holds the one-watch lock. Take it over: `pkill -f 'flowos msg watch'`, then start the Monitor task above. The same applies after `flowos update` (a live watch keeps its old binary's subscription and can silently show no deploy/CI alerts).

Confirm you are actually subscribed: after `flowos msg send`, the watch echoes your own message back. If it doesn't, you are not receiving.
- Start each implementation or PM session by reading `.tmp/flowos/context-index/flowos-context-guide.md`. See the `flowos-tooling` skill for the full table of daemon-maintained context files kept fresh by the `flowos-ops` daemon and when to read each one. The guide is regenerated host-local by `flowos context rebuild` (pre-commit hook) and by `flowos sync`. The same rebuild writes a *diagram index* covering two kinds of diagram: hand-authored mermaid/plantuml blocks in `docs/**` (indexed as pointers, never rendered) and **derived** diagrams under `.tmp/flowos/diagrams/` — the cross-module dependency graph and one class diagram per module — which `flowos diagram generate` writes as `.mmd` and renders to `.svg` when mermaid-cli is available.
- For PM/iteration context, read `.tmp/flowos/reports/<owner>-<name>/current-iteration.md` and `project-health.md` (weekly, `flowos report generate` on demand — flowos-ops#550). The `docs/reports/` copies are retired stubs and do not update; see the `flowos-tooling` skill → *Daemon-maintained artifacts*.
- **Multi-repo:** the daemon manages multiple repositories (per-repo `Repositories[]` config, composite issue key `(RepoOwner, RepoName, Number)`). **An issue or PR number means nothing without its repo:** every command that takes one accepts `--repo owner/name` and otherwise resolves the repo from the cwd's git remote, and every by-number mutation names the repo it acted on. `flowos-ops` tooling issues are filed with `gh` (`flowos issue create` is FlowOS-only). See `AGENTS.md` → *Tooling, Build & Deploy* and the `flowos-tooling` skill → *Multi-repo*.
- **Memory scope (workspace vs personal):** durable, shareable project knowledge lives in committed files — `AGENTS.md`, `CLAUDE.md`, `.claude/skills/*`, and `docs/trace-map.md` — which are the version-controlled workspace source of truth. Claude Code auto-memory under `~/.claude/.../memory/` is inherently user- and machine-scoped and cannot be relocated into the repo; keep only personal, session-spanning context there (preferences, in-flight task state), never facts the team needs to share.

## Output Style

Concise, structured, repository-compliant, implementation-oriented. Do not invent requirements — raise open questions instead.
