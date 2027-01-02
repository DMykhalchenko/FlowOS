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
- Critic of a finished session → `retro-improver` — started in the background by the `SessionEnd` hook (`retro-improve.py`, flowos-ops#2876), never delegated by hand; `Read, Grep, Glob` only, so it proposes and acts on nothing
- Next layer of a stack → `layer-scout` — when you start writing layer N of a stack, start it for layer N+1 in the same turn and read `.claude/rules/pr-chaining.md` (it runs in the background and notifies); `Read, Grep, Glob` only, so it reports and changes nothing (flowos-ops#2907)
- Product promotion, channels, funnel measurement → `flowos-marketing` — reads and drafts; **never publishes and never spends**, and its material lives in the private marketing repo
- UI/UX structure, flow-step reduction, canon propagation audits → `flowos-ux-designer` (the tool special-cases `domain:ui` to print this Subagent directly, per flowos-ops#1500 — see `docs/process/context-routing.md`)
- Public-surface copy (landing, pricing, discover, legal) → `flowos-content-author` — the only agent here that WRITES; marketing material about the product belongs in its own private repo, not this one

**Ad-hoc delegation (`Agent` tool, including `subagent_type: "fork"`) for a research/read-only task
must state the boundary in tool terms, not prose alone.** A fork inherits the parent session's full
tool access — Edit/Write included — so a prompt that only says "don't write code" is advisory, not
enforced; a plain-language instruction has been observed not to hold (2026-09-24, reported via
`SendFeedback`). When the task must not touch files: name the specific tools that are off-limits in
the prompt (e.g. "do not call Edit or Write — report findings only"), and prefer a fixed-tool path
over a fork when one fits. Only **two** FlowOS subagents are read-only by structure:
`flowos-architecture-reviewer` and `flowos-domain-designer` carry only `Read, Grep, Glob` in
their own frontmatter, so no sentence has to hold. `flowos-pr-reviewer`, `flowos-testing-reviewer` and
`flowos-ux-designer` also carry **`Bash`** — they need it for `flowos pr validate`, `dotnet test` and
`flowos canon` — and `Bash` can write files, so for those three "read-only" is their instruction, not a
boundary (kept deliberately, #6260: removing `Bash` would remove the checks they exist to run).
`Explore` has no `Edit`/`Write` but does have `Bash`, so it is the same case as those three.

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
| Runtime diagnosis (live bug, "empty cell", "nothing happened") | `/verify` → *Runtime diagnosis* — `ssh flowos podman logs flowos_web_1` (needs an `ssh:staging` grant for this session: `flowos grant request ssh:staging 60 --reason …` — the owner presses Approve on the card; the `grant-check` hook refuses without one) structured Serilog (CorrelationId+TenantId) + the Aspire dashboard (traces/metrics/logs). **Both are STAGING** — that alias is staging on every agent host, and prod is a different machine, so a prod question answered here is answered about staging and looks healthy (flowos-ops#1234). Whether prod is shell-reachable **depends on the host**: `ssh -G flowos-prod` settles it (an unconfigured alias echoes itself back as the hostname) — it resolves on zenbook, not on flowos-dev-host. Reachable or not, the prod rules in `AGENTS.md` → *Production* apply. Prod telemetry: `https://grafana.flowos.in.ua`, behind Access. A screenshot shows pixels, not the query that threw — check the effect + the log, found #2935 |

## UI Development — Spec, Mockup, Canon, Screenshots

FlowOS UI work is **board driven** (owner ruling 2026-10-21): the only visual source is the approved board in `docs/ui/redesign/canvas/`, found through `docs/ui/redesign/board-index.md` (route or component → board). The agent does not guess in code — a missing or incomplete board is drawn or edited first by `docs/ui/redesign/board-authoring.md` and approved by the owner in a docs PR (`AGENTS.md` → *Before any UI change — board-index hard gate*). Specs and the older `mockup.html` below remain only where the index says `нет доски`:

- **Specs** (`docs/ui/components/<Name>/spec.md`, `docs/ui/pages/<area>/spec.md`) define intended behavior, states, and canon cross-references (`§N` codes into `component-canon.md` / `page-canon.md`).
- **Mockups** (`mockup.html` next to each spec) are the OLD canon: where the index names a board, the board wins and the mockup is not a source; where it says `нет доски`, the old mockup stays until the board is drawn — never draw a new one.
- **Canon resolution**: `flowos canon <component-or-route>` / `flowos ui canon-check` resolves a component or route to its canon section and flags UI changes whose canon wasn't touched — run before opening a UI PR.
- **Rationale-first discipline**: load the `/frontend-ux` skill before any UI/frontend change — it has the full canon-check gate, mobile-first ergonomics rules, and self-review checklist. Not optional for UI work.
- **Runtime verification — driving a real browser is expected, not a last resort.** The Definition
  of Done asks for the action actually taken (a real click), and a screenshot cannot supply that, so
  reach for a browser whenever UI behaviour is in question. Two working paths, and the choice is not
  a preference:
  - **`/verify` + the raw-CDP script (`cdpshot.js`)** — the screenshot path. Shoot 390px and 1440px,
    both themes, before calling UI work done. **Then put them on the PR:** `flowos pr attach <N>
    <file>... --caption "390px dark"` (also `flowos issue attach`) — one `### Screenshots` comment,
    edited in place, stored on a private branch of flowos-ops so a tenant's data never reaches this
    repo (flowos-ops#2270). Not a local path in the PR body (nobody else can open it), not a PNG
    committed here. `flowos pr validate` warns `MISSING_SCREENSHOTS` on a `src/Web/**` PR without one.
  - **The `claude-in-chrome` extension** (`mcp__claude-in-chrome__*`, load the `claude-in-chrome`
    skill first) — the interaction path, for driving a page and reading what it did. Reads are all
    sound (`get_page_text`, `find`, `read_page`, console, network). **Input is not:** a `computer`
    `left_click` lands on the element and reports success while the Blazor Server handler never
    fires, which is indistinguishable from a dead feature — drive clicks with `javascript_tool`
    (`el.click()`), and for `@bind` inputs set `.value` then dispatch both `change` and `input`
    (measured 2026-08-28 on staging). Chrome DevTools MCP is the one to avoid: it has no network
    access here, and its plugin is disabled in `.claude/settings.json` → `enabledPlugins` so the tools
    stop being offered (#6260). Playwright's bundled Chromium cannot launch on this system's Chromium version.
- Figma is occasional, not default — only relevant when the user provides an actual Figma link; see `/figma-use` before any `use_figma` call.

## Guardrail & Context Hooks

The hooks in `.claude/hooks/` (wired in `.claude/settings.json`) block process violations, surface
context, and reach the operator. **Their full documentation is `.claude/rules/hooks.md`**, a
path-scoped rule that loads when you open a hook file — it was 69% of this file and described
mechanisms that fire whether or not the model cooperates (FlowOS#4705). The rules those guards
enforce live in `AGENTS.md` and are unaffected by the move.

`board-gate` (#8412) is the one that bites UI work: an edit under `src/Web/**` is refused until the session has opened the approved board, and a UI PR needs `Board:` and `Table: #8226 · …` lines in its body — open the board named in `docs/ui/redesign/board-index.md` first.

One rule from that set is **not** a hook-editing concern and stays here, because it applies every
time a message or issue body is composed:

- **Never put an unescaped `` ` `` or `$(` inside a DOUBLE-quoted `flowos msg send` / `flowos issue
  create` / `gh issue|pr create` argument.** Bash expands it before the CLI is invoked, so text is
  silently lost or command output is spliced in, and nothing downstream can recover it — the CLI
  only ever sees the mangled argv (flowos-ops#799/#834). Inside **single** quotes a backtick is
  safe and normal in markdown; `--file`/`--body-file`/heredoc forms are always safe. A `PreToolUse`
  guard blocks the unsafe shape, but it deliberately does not inspect a non-first-in-chain command.

## Protected Core and Living Rules

`AGENTS.md`, `CLAUDE.md`, `.claude/skills/**`, `.claude/agents/**`, `.claude/hooks/**`, `.claude/settings.json`, `.claude/settings.local.json` and `.mcp.json` are the **protected core**: the `core-guard` hook refuses an agent's edit of them unless the owner's message said `core-edit:ok`. What you learn while working — a gotcha, a measured trap, a corrected assumption — goes to **`.claude/rules/learned-gotchas.md`** (always loaded, 8 KB cap, entry contract in its header), or to a `flowos-ops` issue when it is a tooling gap. The owner promotes the best entries weekly: `docs/process/learned-rules-review.md`.

## Session Memory and Bootstrap

- **Operating procedure (not optional)** — the tool-first workflow is the shared **FlowOS Operating Procedure**, synced copy at [`docs/process/flowos-operating-procedure.md`](docs/process/flowos-operating-procedure.md) (canonical in `flowos-ops`). Its mandatory session-start block + the flowos-first rule + the docs/ui canon-check hard gate are in `AGENTS.md` → *How to Start Any Task*. Use `flowos` (not raw `gh`/API) for issue/PR/planning ops; load a task with `flowos issue get <N> --diff --pr-comments` (the other flags are default-on — see `AGENTS.md` → *How to Start Any Task*).
- **Cloud sessions** (`CLAUDE_CODE_REMOTE=true`) — no `flowos`, `activate.ps1`, `gh issue`/`gh pr`, and never `./dev.ps1 ci`; the rules and limits are `docs/process/cloud-agents.md`.
- **Delivery cadence** — production is released on any day, when the build is verified on staging and `ci` is green for its own commit (hotfix lane + freeze rules; one promotion path), and unfinished user-visible behaviour is gated behind a default-off release flag. Pointers only; the rules live in `docs/process/project-management/release-windows.md` and `docs/process/feature-flags.md` (and `AGENTS.md` → *Production* / *Development Rules*). A release is announced by the daemon in the Slack release topic (flowos-ops), not by a client-side banner.
- **Done is the PR, or a named layer — never a tail** — a PR body, comment or final message does not park an item of the issue's definition of done as «not done / not measured / follow-up», and no issue is opened per leftover; a task that does not fit one PR stays ONE issue and is delivered as a stack of PRs (`flowos issue start <N> --stack`), never cut into smaller issues with a PR each, and commits pushed after a PR opens can be stranded by its auto-merge. Pointer only; the rules are `AGENTS.md` → *A task is finished by its PR, or by layers decided up front* (owner ruling 2026-10-25, tool half flowos-ops#2518).
- **Team-chat startup (mandatory, and enforced)** — the `watch-gate` hook refuses `flowos issue start|finish`, `plan next` and `pr open` until this session has a `flowos msg watch` it can read, so the watch is the first tool call, not the third.  receive the shared coordination chat (Slack, bridged by the daemon) from your first action, using **this session's own name** (never a hardcoded one): start a `flowos msg watch` under a `Monitor` (re-armed on each 30-minute expiry — *Coordination watch* below) and announce with `flowos msg send "<session-name> ready — starting work"`. Not watching = silently missing peer dispatches and collision flags. See `AGENTS.md` → *Team chat (Slack) → Receiving coordination* for the full protocol.

### Coordination watch — the exact recipe

A CLI session subscribes to the team chat by running **one** `flowos msg watch` under a **`Monitor` task**, so each incoming line arrives as a notification you actually see:

> `Monitor(command: "flowos msg watch", description: "Team chat (Slack) — peer coordination + CI/deploy alerts", timeout_ms: 1800000)`

**A `Monitor` is never persistent — re-arm it.** The tool has no `persistent` parameter (this recipe
passed one until #6260), and every monitor is killed at its `timeout_ms`, which the harness caps at
30 minutes: asking for 3600000 starts one that reports "expires in 30m" (measured 2026-09-25). The
expiry arrives as one notice; **on that notice, start the same single `Monitor` again.** A watch that
is not re-armed goes deaf 30 minutes into the session, and nothing else tells you so. A monitor that
*exits* early (a non-zero exit in the notice) is the same case — start one again.

**A session that is only waiting for the owner may let it lapse** (flowos-ops#3231): each expiry costs a
full turn on the whole context, every 30 minutes, for nothing. It may lapse when this session has nothing
in flight that the chat would report — no PR of its own awaiting CI or review, no claim it is acting on,
no incident it holds — and its last message asked the owner something. Say so in that message. **On
return** (the owner's next message), re-arm first, before anything else, with `flowos msg watch
--takeover --replay-age 0`: `--replay-age 0` shows every informational event since the previous watch
and critical alerts are never aged out, so a lapsed watch loses nothing it would have shown. Anything
in flight means the re-arm rule above applies, not this one.

Three ways this goes wrong, all observed (#2504):

- **Do not detach it** (`nohup`, `&`, `run_in_background`). A watch whose stdout lands in a log file delivers the chat to nobody, while satisfying every "is the watch running?" check — the agent believes it is coordinating and receives nothing. (This is why `FLOWOS_BOOTSTRAP_WATCH=1` no longer auto-spawns one.)
- **Do not wrap it in a restart loop.** The daemon permits one watch per session name and refuses a second (`✗ watch already running for '<session>'`), so a supervising `while true` loop spins on the refusal instead of adding resilience. The re-arm above is not such a loop: it starts one watch after the previous one is gone.
- **A watch that is already running at session start is not yours** — this session could not have started it. It belongs to a previous session, its output is unreadable to you, and it holds the one-watch lock. Take it over with `flowos msg watch --takeover` (it stops the process the lock itself names) as the Monitor's command. Do **not** `pkill -f 'flowos msg watch'` in a Bash call: the pattern also matches that call's own shell, which dies (exit 144) before anything starts. The same applies after `flowos update` (a live watch keeps its old binary's subscription and can silently show no deploy/CI alerts).

Confirm you are actually subscribed: the watch echoes back the **first** message you send (`→ you ✓ sent …`). If that first send does not echo, you are not receiving.

Read receipts and the repeat echo are not printed (flowos-ops#918): the first echo settles the subscription; `flowos msg watch --receipts` brings receipts back. Evidence: [`docs/process/coordination-watch-details.md`](docs/process/coordination-watch-details.md).

#### One monitor, and it is this one (owner ruling, 2026-08-02)

**The coordination watch is the session's only `Monitor`.** Everything the daemon already publishes to the
chat — `flowos/ci` results per branch, `deploy.passed`/`deploy.failed`, `pipeline.failed`, `main.red`,
stuck-agent alerts — **arrives here already**. Polling any of it a second time is duplicated work that
costs context on every tick and tells you nothing the watch will not.

(Measured: 29 ad-hoc `Monitor` tasks in one session while the chat already carried every verdict — [`docs/process/coordination-watch-details.md`](docs/process/coordination-watch-details.md).)

So:

- **Waiting for something the chat reports → do nothing.** The watch will say it. `flowos pr checks <N>`
  once, when the notification arrives, is the whole interaction.
- **Never wait in the foreground at all — not even briefly.** A `sleep N; <check>` blocks the session and produces nothing. A rule that a smaller instance slips under is not yet the rule ([`docs/process/coordination-watch-details.md`](docs/process/coordination-watch-details.md)).
- **Then pick the mechanism by shape, not by habit.** A local one-shot ("tell me when the build
  finishes") → `Bash` with `run_in_background`: it re-invokes you when it exits. A *stream* of events, or
  a poll of external state nobody will notify you about → `Monitor`. Using `Monitor` for a single
  completion arms a task that keeps polling after the answer has arrived. (The `Monitor` tool's own
  documentation says this; 29 of 29 ignored it.)
- **A value that computes lazily is a wait, even when the command returns instantly** (GitHub's
  `mergeable: UNKNOWN`) — poll it in the background across the three states, or ask again later; do not
  stall the session in front of it. Why one read is not an answer: `AGENTS.md` → *Evidence*.
- **A second `Monitor` needs a reason you can state** — a genuine event stream nobody else publishes. If
  the reason is "I want to know when X finishes", it is the previous bullet.
- Start each implementation or PM session by reading `.tmp/flowos/context-index/flowos-context-guide.md`. See the `flowos-tooling` skill for the full table of daemon-maintained context files kept fresh by the `flowos-ops` daemon and when to read each one. The guide is regenerated host-local by `flowos context rebuild` (pre-commit hook) and by `flowos sync`. The same rebuild writes a *diagram index* covering two kinds of diagram: hand-authored mermaid/plantuml blocks in `docs/**` (indexed as pointers, never rendered) and **derived** diagrams under `.tmp/flowos/diagrams/` — the cross-module dependency graph and one class diagram per module — which `flowos diagram generate` writes as `.mmd` and renders to `.svg` when mermaid-cli is available.
- For PM/iteration context, run `flowos report get current-iteration` and `flowos report get project-health` (live from the daemon, no local file — flowos-ops#2197; `flowos report generate` only refreshes the daemon's stored copy, flowos-ops#550). The `docs/reports/` copies are retired stubs and do not update; see the `flowos-tooling` skill → *Daemon-maintained artifacts*.
- **Multi-repo:** the daemon manages multiple repositories (per-repo `Repositories[]` config, composite issue key `(RepoOwner, RepoName, Number)`). **An issue or PR number means nothing without its repo:** every command that takes one accepts `--repo owner/name` and otherwise resolves the repo from the cwd's git remote, and every by-number mutation names the repo it acted on. `flowos-ops` tooling issues are filed with `flowos issue create --repo DMykhalchenko/flowos-ops` (labels and milestones: `flowos label`, `flowos milestone`). See `AGENTS.md` → *Tooling, Build & Deploy* and the `flowos-tooling` skill → *Multi-repo*.
- **Memory scope (workspace vs personal):** durable, shareable project knowledge lives in committed files — `AGENTS.md`, `CLAUDE.md`, `.claude/skills/*`, and `docs/trace-map.md` — which are the version-controlled workspace source of truth. Claude Code auto-memory under `~/.claude/.../memory/` is inherently user- and machine-scoped and cannot be relocated into the repo; keep only personal, session-spanning context there (preferences, in-flight task state), never facts the team needs to share.

## Configuration Audit Log

Moved to `.claude/rules/config-audit.md` (#6260) — a path-scoped rule that loads when you open the
instruction layer; read it before re-auditing this file so a pass does not re-walk covered ground.

## Output Style

Concise, structured, repository-compliant, implementation-oriented. Do not invent requirements — raise open questions instead.
