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
  - `gh pr merge` (including `--admin`) and its raw-API twin `gh api -X PUT …/pulls/<n>/merge` → **`flowos pr merge <N>`**, the only merge path that gates on CI: it refuses a head with no conclusive run, refuses a failed one, and pins the verified head sha (flowos-ops#212/#213/#471). Never exempt, flowos-ops included — `--repo …` works there, and that repo's protection requires only the **rollup** context with `enforce_admins: false`, so GitHub is not a second opinion; it is the same one, one layer weaker (flowos-ops#714/#702). The gate reads the daemon's own run table, which is why it catches what a rollup cannot — and why it, alone, caught both CI-evidence defects of flowos-ops#913/#914 while every GitHub surface read green (`AGENTS.md` → *GitHub access* for what changed when those were fixed). Without this rule the gate was advisory — FlowOS#2351 merged a head 8 seconds after pushing it, with no status on that commit, and main went red. `gh api …/pulls/<n>/merge` **without** `PUT` is a read-only mergeability probe and is allowed.

  The two **create** rules (`gh pr create`, `gh issue create`) are exempt only when a `--repo …/flowos-ops` argument targets the flowos-ops repo (which uses raw `gh` for those) — a title/body merely mentioning the repo does not exempt. The CI-status and merge rules are never exempt, because their `flowos` equivalents are multi-repo. For a documented daemon-down fallback, override any `gh` rule with a real leading `FLOWOS_GUARD_OFF=1 <cmd>` env assignment.
- **`flowos-edit-guard`** (on `Edit|Write|NotebookEdit`) — inspects the edit's target file + newly-added content (never pre-existing code) and blocks AGENTS.md/CSP violations at author-time: an inline `style="…"` in a `.razor` (CSP #602 → scoped `.razor.css` class), `Moq` in a `.cs` (→ NSubstitute), any `throw new …Exception` other than the sanctioned `InvalidOperationException` in a `/Domain/` file (→ dot-namespaced `InvalidOperationException`), and a `[Fact/Theory(Skip=…)]` whose Skip value carries no `#N` tracking issue. Python core (`flowos-edit-guard.py`) + `.sh`; override with a `flowos-guard:allow` marker in the edit or `FLOWOS_GUARD_OFF=1`.
- **`git-add-guard`** — a bare `git add p1 p2 … pN` fails the *whole* invocation and stages **nothing** when one pathspec no longer matches (already `git rm`'d, renamed, typo'd), silently, since the shell keeps going — so a follow-on `git commit` commits far less than intended with no visible sign (#2318, caught by CI only after a PR had merged the wrong diff). Rewrites the risky shape (2+ plain non-flag pathspecs, no shell chaining) into per-path `git add` calls, so one bad pathspec drops only itself and the command exits non-zero with a loud marker. Leaves single-path adds, wildcard forms (`-A`/`.`/`-u`/`-p`), flagged invocations and chained commands untouched. Python core (`git-add-guard.py`) + `.sh`/`.ps1`; override with `FLOWOS_GUARD_OFF=1`.
- **`msg-send-guard`** — a backtick or `$(` **inside double quotes** is expanded by bash *before* `flowos` runs, so a message silently loses text or splices in command output, and nothing downstream can recover it: the CLI only ever sees the mangled argv (flowos-ops#799). `PreToolUse` is the only layer where this is catchable. Covers every prose-carrying command that takes a double-quoted argument — `flowos msg send`, `flowos issue create` (title + `--objective`/`--actual`/`--dod`/`--criteria`/`--diagrams-reviewed`), `gh issue/pr create` (`--body`/`--title`) — because the live incident mangled an *issue body*, which is a durable record everyone works from afterwards (flowos-ops#834).

  The check is **quote-state-aware, not a character search** — a guard that over-blocks gets switched off. A backtick inside **single** quotes is safe and legitimate in markdown, so `flowos issue create '… `code` …'` passes; a backslash-escaped `` \` ``/`\$` inside double quotes passes; only *unescaped* substitution inside **double** quotes blocks. `--file`/`--stdin`/`--body-file`/heredoc forms pass, and the block message names the right one per command. Deliberate under-blocks: a non-first-in-chain command is not inspected, and `$VAR` expansion is out of scope. Python core (`msg-send-guard.py`) + `.sh`/`.ps1`; tests `msg-send-guard.test.py` (subprocess layer covers `main()` + fail-open, per #2545); fail-open without `python3`; override with a leading `FLOWOS_GUARD_OFF=1` or a `flowos-guard:allow` marker.

A `UserPromptSubmit` hook surfaces context instead of blocking:

> **Both hooks below are starved by their own trigger, and their `--report` numbers cannot be read as verdicts on their ranking (flowos-ops#916).** Measured 2026-08-02 across two hosts: a seven-hour session on zenbook carried **4 real user prompts against 110 system injections**; the other host, 2 against 29. `UserPromptSubmit` fires only on the first of those, so a hook bound to it gets a handful of chances per shift while the work — and the spend — happens in the long autonomous stretches between them. A `/model` suggestion arriving twice in five hours cannot affect the cost of those five hours. Both hooks were confirmed working when invoked directly; the silence is the event, not the logic. `clear-remind` is the shape that works: it hangs on a task-closing command, so it speaks where the decision is. Keep/fix/remove is being decided in flowos-ops#916 on the trigger question, not on hit rate.

- **`context-surface`** — on each prompt, scores the daemon context-index (`.tmp/flowos/context-index/flowos-context-index.json`, regenerated every commit) against the prompt and injects a short ranked **pointer list** (paths + titles) so the right canon/docs are in front of you before you act — instead of relying on remembering to read the context guide. Index-driven (no hand-maintained keyword map; self-updates with the index) and token-frugal (pointers only, ≤5, and **silent by default**). Logic is one Python file (`context-surface.py`); the `.sh` forwards stdin and fails open if `python3`/the index is absent. **Disable** by removing the `UserPromptSubmit` block from `.claude/settings.json`. It complements — does not replace — the `flowos issue get --context` load and the docs/ui canon-check gate.

  **Scoring is IDF, not raw overlap (#3028).** The original scorer counted matched tokens, so it spoke on *every* prompt with substantially the same eight architecture ADRs whatever the task — because an entry's haystack absorbs **structural** tokens from its own path and trace-ID (`docs`, `architecture`, `adr`, `trc`, `001`) that say nothing about its topic: the word *"docs"* alone matched 143 of 454 entries, 107 tied at the same score, and the leading eight were chosen by alphabetical order. It was not ranking; it was printing the top of the index, and zero documents were opened because of it. Now each matched token is weighted `ln(N/df)`, an entry must match at least one genuinely discriminating token (generic words cannot *sum* their way on), and the rank boost only breaks ties between comparable docs. Path names are CamelCase-split, so a component's canon is reachable by the words a human types for it. Net on the observed session: **282 pointers → 15**. Both floors are fractions of `ln(N)`, not absolutes — fixed floors calibrated on N=454 made the hook mute below N≈90, and since silence is the designed default, a partial index would have produced a permanently silent hook indistinguishable from a correctly quiet one.

  An entry surfaced in the last 5 **emitting** prompts is suppressed (emitting, not elapsed — most prompts now emit nothing, so that window can span a session), and the block says how many it withheld rather than silently backfilling weaker docs into the freed slots. An entry does resurface once it scores materially higher than when last shown: "shown and not read" often means *not relevant yet*, and a blueprint mentioned in passing then withheld one prompt later when the real task lands is withheld exactly when it started to matter.

  **Why silence is the design, not a tuning preference:** a block that appears on every prompt trains the reader to skip the block, so the one time it matters looks identical to the two hundred times it did not. That is strictly worse than absence, because everyone believes the aid is there. The same failure as `canon-remind` before #2545 — reassuring, and heard by no one.

- **`model-tier-suggest`** (flowos-ops#846) — classifies each prompt as mechanical (run/merge/deploy/poll/format/…) or reasoning-heavy (design/aggregate/invariant/canon/boundary/security/…) and suggests a `/model` switch on a high-confidence match. An agent cannot switch its own model — `/model` is a user command — so this only **suggests**; the real saving comes from the user acting on it or from a subagent pinned via frontmatter `model:` (below). Measured 2026-07-28: 97.3% of tokens are cache-read and 8/8 sessions ran fully on Opus, including purely mechanical work. **Silent by default, same #3028/#2545 discipline**: needs ≥2 keywords in one direction and zero in the other, and repeats of the same direction are suppressed — the point is to flag a *tier change*, not to say "this looks mechanical" twenty times. The payload carries no model field, so every suggestion is phrased conditionally and is never wrong regardless of the running tier. Keywords are English + RU/UK (the English-only first draft was caught in review on PR #3358 — this project's prompts are heavily Ukrainian/Russian, and an English-only list is silent for them by construction). Python core (`model-tier-suggest.py`) + `.sh`; tests `model-tier-suggest.test.py` (subprocess-driven per #2545). Fail-open; disable via `.claude/settings.json`.

  **Hit-rate signals.** Both hooks answer *"does this earn its place?"* with a number, not an impression: `context-surface.py --report [session-id]` reads a `PostToolUse` marker (`context-surface-read.sh`) of which surfaced pointers were actually opened; `model-tier-suggest.py --report` infers adoption from the session transcript, since there is no event for "the user ran `/model`" (no readable transcript reports as *unknown*, never as *ignored*). If a ratio stays near zero across real sessions, removing the hook is an acceptable and expected outcome.

  **Read those numbers with one caveat, or they will lie to you:** the context-index is **English-only**, so Ukrainian and Russian prompts — a large share of this project's — match nothing *by construction*, whatever the scorer does. `--report` prints the caveat next to the number. Session state lives in `$TMPDIR/flowos-context-surface/`, not under the daemon-owned `.tmp/flowos/`. Tests (`context-surface.test.py`, `model-tier-suggest.test.py`) drive the hooks as **subprocesses**, because the fail-open guard lives in `if __name__ == "__main__"` and an import-based suite can never reach it — delete the guard and an import-only suite stays green (#2545 again).

  **The subagent half — the one that actually switches.** `.claude/agents/*.md` frontmatter's `model:` field pins a subagent to a cheaper tier for real, unlike the hook above. `flowos-issue-planner` and `flowos-pr-author` were already pinned to `sonnet` — both produce a bounded, checklist-shaped artifact (an issue body, a PR body) with no adversarial judgment call. `flowos-pr-reviewer` was considered and **rejected** for this same pin (caught in review, PR #3358): despite running `flowos pr validate` first, its actual job is an adversarial verdict over module boundaries, invariants, security, tenant strategy, and canon compliance — reasoning work, not mechanical checklist-running, and exactly the half this hook is designed to keep on the stronger tier. `flowos-architecture-reviewer` and `flowos-domain-designer` stay unpinned for the same reason.


A `SessionStart` hook automates the bootstrap:

- **`session-bootstrap`** — on session start, runs `flowos status` (under a timeout), and surfaces daemon health + stale local data, the state of the **coordination watch**, whether this machine's **build node** is serving CI/deploy jobs (⚠ if `flowos node serve` is down or the registry shows it stale), a **Claude Code usage-budget line**, and the ranked context-guide pointer. Fail-open (a hung/unreachable daemon never blocks session start — it prints the fallback note instead).

  The **usage-budget line** (`usage-budget.py`, flowos-ops#827) computes today's + rolling-7-day *equivalent* API cost from the local session logs and prints one line, ⚠ above a threshold (`FLOWOS_USAGE_WARN_TODAY`/`_7D`, default $150/$700) with a `/clear`-and-lighter-models nudge. It exists because spend is otherwise invisible for days: a weekly review found **98% of tokens are cache-read** from long sessions re-reading a large accumulated context every turn (one session ≈ $590), so the levers are `/clear` discipline and model tiering (flowos-ops#828/#829). Self-contained JSONL parser, no network; dedupes on `(message.id, requestId)` as ccusage does — Claude Code repeats each assistant message's `usage`, so without dedup the total roughly doubles — and prices cache writes by their TTL split. Bounded by an mtime prefilter + a wall-clock budget (`FLOWOS_USAGE_TIME_BUDGET`, default 3s). Cross-checks within ~2% of ccusage. Fail-open. Tests: `usage-budget.test.py` (subprocess-driven, per #2545). Pricing verified against the `claude-api` skill — update it there when Anthropic reprices.

  On the watch, it reports whether one is running **and readable by you** — not merely whether a watch process exists. It compares process ancestry: a watch you can read is one your own session spawned (a `Monitor` task), so it descends from the same `claude` process as the hook. A watch descending from another `claude` (or from none, its session having exited) is an **orphan**: its output goes to a log or terminal this agent will never read, *and* it holds the daemon's one-watch-per-session lock against the readable one you need — so the hook says so and gives the takeover command. Answering "does a watch exist?" as if it were "am I subscribed?" is exactly the bug: the old hook printed a reassuring `msg watch: running` at an orphan while the agent, believing it was coordinating, received nothing (#2504). `FLOWOS_BOOTSTRAP_WATCH=1` is no longer honoured for the same reason — the detached watch it used to spawn was unreadable and blocking.

Two `PostToolUse` hooks put what you need in front of you *after* the edit. **Both were mute until #2545** — a PostToolUse hook's plain **stdout never reaches the agent**: the user sees it in the transcript and it is dropped. Proved live, not read in a doc: the hook printed correctly when run by hand (exit 0), and the matching edit delivered nothing; switching the same hook to JSON `hookSpecificOutput.additionalContext` delivered it in the same session, same file. So `canon-remind` had been reassuring the operator while the agent it was written for never heard a word — worse than no hook, because everyone believed it was there, and its own test suite stayed green throughout by asserting *what the hook says* and never *that anyone hears it*. Both suites now guard the channel.

- **`canon-remind`** — after an `Edit`/`Write` to a `src/Web/**` `.razor`/`.razor.css` surface, surfaces that surface's docs/ui canon (`docs/ui/components/<Name>/` for a component; for a page, resolved by the file's own `@page "/route"` → `flowos canon /route`) so you read it and update the canon **spec-first** if the design changes. A reactive safety net, not the preventive read-first gate (it fires after the edit). Non-blocking (PostToolUse), deduped per surface per session, fail-open. It pairs with the **pre-commit canon-check** — `.githooks/pre-commit.ps1` runs `flowos ui canon-check --staged` on staged `src/Web/**` changes (warns only on findings/exit 2; hard-block with `FLOWOS_HOOK_CANON=1`; a tool error is skipped): `canon-remind` surfaces the canon at edit time, the pre-commit gate catches drift at commit time.

- **`diagram-remind`** — on the first `Edit`/`Write` to a module's **`/Domain/`** this session, puts that module's class diagram in view and names *the one thing to look for in it*: **where the module's sibling aggregates diverge**. A class diagram is worse than the code at telling you what a type does; it is uniquely good at showing a field one aggregate carries and its neighbour does not — because the code shows you one file at a time. That is not theoretical: `RecurringSchedule` was missing the `Discipline` (#2507) and then the `Hall` (#2530) that `ScheduleSlot` carried, same module, same shape, twice — both found by a **build error**, after the design was already fixed. It exists because the `Diagrams reviewed:` field asks *"did you read it"*, and `N/A` is a truthful answer that costs nothing, so the gate had degraded into a ritual (#2536). Non-blocking (PostToolUse), deduped per module per session, fail-open; silent outside `/Domain/` (application and infrastructure hold no aggregates to compare).

  **The behaviour half (#2545)** — the structural half above fires only on `/Domain/`, but the two worst defects of the `/admin/*` fold epic were made with the domain **untouched**, while writing the Web surface that hangs an action on a row. So the hook also fires on a `*Detail.razor` / `*Client.cs` / `*FeedSource.cs` edit, and says what no diagram can: **a class diagram is silent about behaviour, and that is what a class diagram *is*.** It shows that `Order` *has* a `Cancel()`; it cannot show that `Cancel()` **refuses** a `Pending` order (#2520 — the row offered «Скасувати» anyway, because I copied the retired screen's rule instead of reading the aggregate's guards). It shows a query exists; it cannot show that `.Where(x => x.InstructorId.HasValue)` hides every draft from the entire application. So: before offering an action, read the aggregate's `throw` guards; before trusting a read, read its `.Where(...)`. And the one thing that actually caught both — **run the action against a live database**. Not a diagram, not a spec, not 2280 green tests, and *not a screenshot*: a screenshot shows a key that **exists**, never a key that **works**. Python core (`diagram-remind.py`) + `.sh`; tests: `diagram-remind.test.py`. Disable by removing it from the `PostToolUse` block in `.claude/settings.json`.

- **`clear-remind`** — on a **successful task-closing Bash command** (`flowos issue finish` → PR opened, `flowos pr merge` → merged), nudges **/clear** before the next issue, because the single biggest lever on the cache-read spend above is `/clear` discipline *between* tasks and nothing surfaced it at the moment it matters. Auto-clearing is deliberately **out of scope** — destructive, and it would drop needed mid-task context. "Successful" is a **positive marker**, not merely absence of error: `issue finish` must print `PR #<n>` (a cross-repo finish that fails PR creation prints `PR_CREATE_FAILED` and correctly stays silent), `pr merge` must print `merged` with no refusal marker. Deduped per closing event; fail-open. Python core (`clear-remind.py`) + `.sh`; tests `clear-remind.test.py`. Disable via `.claude/settings.json`.

- **`flowos-heartbeat`** — on *every* tool call (matcher `.*`), fires `flowos agents heartbeat` in the background, throttled to once per 5 minutes per session. The daemon's stuck-agent detector only sees a session as alive through a `flowos` call, and live UI/infra debugging routinely runs 15-20+ minutes of `git`/`dotnet`/`ssh`/`podman`/CDP with no `flowos` call in between — normal work, not an edge case. Without this it false-fired three times in one session (flowos-ops#514), each firing pinging the shared chat with a `⚡ ти застряг` dispatch a human then has to deny. Fire-and-forget (`subprocess.Popen`, never awaited), so it adds no latency; the throttle state is per-session, so a burst of tool calls spawns exactly one heartbeat. Fail-open. Python core (`flowos-heartbeat.py`) + `.sh`; tests `flowos-heartbeat.test.py`. Disable via `.claude/settings.json`.

A `Notification` hook reaches the operator:

- **`notify-attention`** — routes Claude Code notifications (permission-needed / waiting-for-input / idle) to the team Telegram chat via `flowos msg send -t attention`, so a remote operator sees a blocked session without watching the terminal. Identity is **session-scoped** (`FLOWOS_SESSION_NAME` or hostname + a short session-id) and the dedupe state is per-session, so one session's ping never suppresses another's. **Suppressed by exponential backoff, not a flat rate limit (#2328)** — a blocked session's state does not change between events, so re-announcing on every event is noise (it once accounted for over half the chat). One send per **state change**; a persisting state backs off 60s → 5m → 30m and caps there. Python core (`notify-attention.py`, `should_send()` is the pure decision) + a thin `.sh`; fail-open, and the dedupe slot is written only after a successful send. Tests: `notify-attention.test.py`. Disable via `.claude/settings.json`.

## Session Memory and Bootstrap

- **Operating procedure (not optional)** — the tool-first workflow is the shared **FlowOS Operating Procedure**, synced copy at [`docs/process/flowos-operating-procedure.md`](docs/process/flowos-operating-procedure.md) (canonical in `flowos-ops`). Its mandatory session-start block + the flowos-first rule + the docs/ui canon-check hard gate are in `AGENTS.md` → *How to Start Any Task*. Use `flowos` (not raw `gh`/API) for issue/PR/planning ops; load a task with `flowos issue get <N> --diff --pr-comments` (the other flags are default-on — see `AGENTS.md` → *How to Start Any Task*).
- **Telegram startup (mandatory)** — receive the shared coordination chat from your first action, using **this session's own name** (never a hardcoded one): CLI sessions start a persistent `flowos msg watch` and announce with `flowos msg send "<session-name> ready — starting work"`; `--channels` sessions use the `reply` equivalent and process queued `<channel>` notifications. Not watching = silently missing peer dispatches and collision flags. See `AGENTS.md` → *Telegram Channel → Receiving coordination* for the full protocol.

### Coordination watch — the exact recipe

A CLI session subscribes to the team chat by running **one** `flowos msg watch` under a **persistent `Monitor` task**, so each incoming line arrives as a notification you actually see:

> `Monitor(command: "flowos msg watch", description: "Telegram team chat — peer coordination + CI/deploy alerts", persistent: true)`

Three ways this goes wrong, all observed (#2504):

- **Do not detach it** (`nohup`, `&`, `run_in_background`). A watch whose stdout lands in a log file delivers the chat to nobody, while satisfying every "is the watch running?" check — the agent believes it is coordinating and receives nothing. (This is why `FLOWOS_BOOTSTRAP_WATCH=1` no longer auto-spawns one.)
- **Do not wrap it in a restart loop.** The daemon permits one watch per session name and refuses a second (`✗ watch already running for '<session>'`), so a supervising `while true` loop spins on the refusal instead of adding resilience. If the Monitor task does die, start a new single one.
- **A watch that is already running at session start is not yours** — this session could not have started it. It belongs to a previous session, its output is unreadable to you, and it holds the one-watch lock. Take it over: `pkill -f 'flowos msg watch'`, then start the Monitor task above. The same applies after `flowos update` (a live watch keeps its old binary's subscription and can silently show no deploy/CI alerts).

Confirm you are actually subscribed: the watch echoes back the **first** message you send (`→ you ✓ sent …`). If that first send does not echo, you are not receiving.

The echo stops there, and read receipts (`✓ read by <peer>`) are no longer printed at all — flowos-ops#918. Both were measured as noise: 5 receipts and 3 echoes against 2 actionable messages in one evening's stream, and every line the watch prints reaches this session as an event, so a receipt costs a model invocation to learn that someone read something. Neither is a lost signal: the subscription question is settled by the first echo and cannot change afterwards without the stream dropping (which the watch announces on its own), and a peer's *reply* — not a receipt — is the acknowledgement that matters. `flowos msg watch --receipts` brings the receipts back if you ever need them.

#### One monitor, and it is this one (owner ruling, 2026-08-02)

**The coordination watch is the session's only `Monitor`.** Everything the daemon already publishes to the
chat — `flowos/ci` results per branch, `deploy.passed`/`deploy.failed`, `pipeline.failed`, `main.red`,
stuck-agent alerts — **arrives here already**. Polling any of it a second time is duplicated work that
costs context on every tick and tells you nothing the watch will not.

Measured on the session that produced this rule: **29 `Monitor` tasks started, every one of them an
ad-hoc wait** (`until … done` loops for CI, for test runs, for a dev server), while the same CI verdicts
landed in the watch as `✅ flowos/ci on <branch> — ci passed`. Three PRs were polled in a loop for results
that were being delivered anyway.

So:

- **Waiting for something the chat reports → do nothing.** The watch will say it. `flowos pr checks <N>`
  once, when the notification arrives, is the whole interaction.
- **Never wait in the foreground at all — not even briefly.** A `sleep N; <check>` blocks the session for
  N seconds and produces nothing; it is a wait wearing a command's clothes. This bullet exists because the
  first version of this rule only chose *between two background mechanisms* and so never forbade the
  foreground case — and its author wrote a `sleep 10; gh pr view …` within the hour, caught by the owner,
  not by the rule. The harness had already blocked a longer `sleep`; the short one passed only for being
  under a threshold. **A rule that a smaller instance slips under is not yet the rule.**
- **Then pick the mechanism by shape, not by habit.** A local one-shot ("tell me when the build
  finishes") → `Bash` with `run_in_background`: it re-invokes you when it exits. A *stream* of events, or
  a poll of external state nobody will notify you about → `Monitor`. Using `Monitor` for a single
  completion arms a task that keeps polling after the answer has arrived. (The `Monitor` tool's own
  documentation says this; 29 of 29 ignored it.)
- **Values that compute lazily are a wait, even when the command returns instantly.** GitHub's `mergeable`
  answers `UNKNOWN` until it is computed, so a single call is not an answer — and collapsing `UNKNOWN`
  into "clean" manufactures the false green this whole section is about. Poll it in the background across
  the three states, or ask again later; do not stall the session in front of it.
- **A second `Monitor` needs a reason you can state** — a genuine event stream nobody else publishes. If
  the reason is "I want to know when X finishes", it is the previous bullet.
- Start each implementation or PM session by reading `.tmp/flowos/context-index/flowos-context-guide.md`. See the `flowos-tooling` skill for the full table of daemon-maintained context files kept fresh by the `flowos-ops` daemon and when to read each one. The guide is regenerated host-local by `flowos context rebuild` (pre-commit hook) and by `flowos sync`. The same rebuild writes a *diagram index* covering two kinds of diagram: hand-authored mermaid/plantuml blocks in `docs/**` (indexed as pointers, never rendered) and **derived** diagrams under `.tmp/flowos/diagrams/` — the cross-module dependency graph and one class diagram per module — which `flowos diagram generate` writes as `.mmd` and renders to `.svg` when mermaid-cli is available.
- For PM/iteration context, read `.tmp/flowos/reports/<owner>-<name>/current-iteration.md` and `project-health.md` (weekly, `flowos report generate` on demand — flowos-ops#550). The `docs/reports/` copies are retired stubs and do not update; see the `flowos-tooling` skill → *Daemon-maintained artifacts*.
- **Multi-repo:** the daemon manages multiple repositories (per-repo `Repositories[]` config, composite issue key `(RepoOwner, RepoName, Number)`). **An issue or PR number means nothing without its repo:** every command that takes one accepts `--repo owner/name` and otherwise resolves the repo from the cwd's git remote, and every by-number mutation names the repo it acted on. `flowos-ops` tooling issues are filed with `gh` (`flowos issue create` is FlowOS-only). See `AGENTS.md` → *Tooling, Build & Deploy* and the `flowos-tooling` skill → *Multi-repo*.
- **Memory scope (workspace vs personal):** durable, shareable project knowledge lives in committed files — `AGENTS.md`, `CLAUDE.md`, `.claude/skills/*`, and `docs/trace-map.md` — which are the version-controlled workspace source of truth. Claude Code auto-memory under `~/.claude/.../memory/` is inherently user- and machine-scoped and cannot be relocated into the repo; keep only personal, session-spanning context there (preferences, in-flight task state), never facts the team needs to share.

## Output Style

Concise, structured, repository-compliant, implementation-oriented. Do not invent requirements — raise open questions instead.
