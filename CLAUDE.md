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
- Product promotion, channels, funnel measurement → `flowos-marketing` — reads and drafts; **never publishes and never spends**, and its material lives in the private marketing repo
- UI/UX structure, flow-step reduction, canon propagation audits → `flowos-ux-designer` (the tool special-cases `domain:ui` to print this Subagent directly, per flowos-ops#1500 — see `docs/process/context-routing.md`)
- Public-surface copy (landing, pricing, discover, legal) → `flowos-content-author` — the only agent here that WRITES; marketing material about the product belongs in its own private repo, not this one

**Ad-hoc delegation (`Agent` tool, including `subagent_type: "fork"`) for a research/read-only task
must state the boundary in tool terms, not prose alone.** A fork inherits the parent session's full
tool access — Edit/Write included — so a prompt that only says "don't write code" is advisory, not
enforced; a plain-language instruction has been observed not to hold (2026-09-24, reported via
`SendFeedback`). When the task must not touch files: name the specific tools that are off-limits in
the prompt (e.g. "do not call Edit or Write — report findings only"), and prefer a fixed-tool path
over a fork when one fits — the five read-only FlowOS subagents above (`flowos-architecture-reviewer`,
`flowos-domain-designer`, `flowos-pr-reviewer`, `flowos-testing-reviewer`, `flowos-ux-designer`) carry
`Read, Grep, Glob` only in their own frontmatter, which enforces the boundary structurally instead of
relying on the model to honour a sentence. `Explore` (read-only search) is the equivalent for a
non-FlowOS-specific lookup.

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
| Runtime diagnosis (live bug, "empty cell", "nothing happened") | `/verify` → *Runtime diagnosis* — `ssh flowos podman logs flowos_web_1` structured Serilog (CorrelationId+TenantId) + the Aspire dashboard (traces/metrics/logs). **Both are STAGING** — that alias is staging on every agent host, and prod is a different machine, so a prod question answered here is answered about staging and looks healthy (flowos-ops#1234). Whether prod is shell-reachable **depends on the host**: `ssh -G flowos-prod` settles it (an unconfigured alias echoes itself back as the hostname) — it resolves on zenbook, not on flowos-dev-host. Reachable or not, the prod rules in `AGENTS.md` → *Production* apply. Prod telemetry: `https://grafana.flowos.in.ua`, behind Access. A screenshot shows pixels, not the query that threw — check the effect + the log, found #2935 |

## UI Development — Spec, Mockup, Canon, Screenshots

FlowOS UI work is spec-and-mockup driven — `docs/ui/` is the design source of truth, not a design tool:

- **Specs** (`docs/ui/components/<Name>/spec.md`, `docs/ui/pages/<area>/spec.md`) define intended behavior, states, and canon cross-references (`§N` codes into `component-canon.md` / `page-canon.md`).
- **Mockups** (`mockup.html` next to each spec) show the intended visual result — check these before implementing, not just the spec prose.
- **Canon resolution**: `flowos canon <component-or-route>` / `flowos ui canon-check` resolves a component or route to its canon section and flags UI changes whose canon wasn't touched — run before opening a UI PR.
- **Rationale-first discipline**: load the `/frontend-ux` skill before any UI/frontend change — it has the full canon-check gate, mobile-first ergonomics rules, and self-review checklist. Not optional for UI work.
- **Runtime verification — driving a real browser is expected, not a last resort.** The Definition
  of Done asks for the action actually taken (a real click), and a screenshot cannot supply that, so
  reach for a browser whenever UI behaviour is in question. Two working paths, and the choice is not
  a preference:
  - **`/verify` + the raw-CDP script (`cdpshot.js`)** — the screenshot path. Shoot 390px and 1440px,
    both themes, before calling UI work done.
  - **The `claude-in-chrome` extension** (`mcp__claude-in-chrome__*`, load the `claude-in-chrome`
    skill first) — the interaction path, for driving a page and reading what it did. Reads are all
    sound (`get_page_text`, `find`, `read_page`, console, network). **Input is not:** a `computer`
    `left_click` lands on the element and reports success while the Blazor Server handler never
    fires, which is indistinguishable from a dead feature — drive clicks with `javascript_tool`
    (`el.click()`), and for `@bind` inputs set `.value` then dispatch both `change` and `input`
    (measured 2026-08-28 on staging). Chrome DevTools MCP is the one to avoid: it has no network
    access here. Playwright's bundled Chromium cannot launch on this system's Chromium version.
- Figma is occasional, not default — only relevant when the user provides an actual Figma link; see `/figma-use` before any `use_figma` call.

## Guardrail & Context Hooks

The hooks in `.claude/hooks/` (wired in `.claude/settings.json`) block process violations, surface
context, and reach the operator. **Their full documentation is `.claude/rules/hooks.md`**, a
path-scoped rule that loads when you open a hook file — it was 69% of this file and described
mechanisms that fire whether or not the model cooperates (FlowOS#4705). The rules those guards
enforce live in `AGENTS.md` and are unaffected by the move.

One rule from that set is **not** a hook-editing concern and stays here, because it applies every
time a message or issue body is composed:

- **Never put an unescaped `` ` `` or `$(` inside a DOUBLE-quoted `flowos msg send` / `flowos issue
  create` / `gh issue|pr create` argument.** Bash expands it before the CLI is invoked, so text is
  silently lost or command output is spliced in, and nothing downstream can recover it — the CLI
  only ever sees the mangled argv (flowos-ops#799/#834). Inside **single** quotes a backtick is
  safe and normal in markdown; `--file`/`--body-file`/heredoc forms are always safe. A `PreToolUse`
  guard blocks the unsafe shape, but it deliberately does not inspect a non-first-in-chain command.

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
- **A value that computes lazily is a wait, even when the command returns instantly** (GitHub's
  `mergeable: UNKNOWN`) — poll it in the background across the three states, or ask again later; do not
  stall the session in front of it. Why one read is not an answer: `AGENTS.md` → *Evidence*.
- **A second `Monitor` needs a reason you can state** — a genuine event stream nobody else publishes. If
  the reason is "I want to know when X finishes", it is the previous bullet.
- Start each implementation or PM session by reading `.tmp/flowos/context-index/flowos-context-guide.md`. See the `flowos-tooling` skill for the full table of daemon-maintained context files kept fresh by the `flowos-ops` daemon and when to read each one. The guide is regenerated host-local by `flowos context rebuild` (pre-commit hook) and by `flowos sync`. The same rebuild writes a *diagram index* covering two kinds of diagram: hand-authored mermaid/plantuml blocks in `docs/**` (indexed as pointers, never rendered) and **derived** diagrams under `.tmp/flowos/diagrams/` — the cross-module dependency graph and one class diagram per module — which `flowos diagram generate` writes as `.mmd` and renders to `.svg` when mermaid-cli is available.
- For PM/iteration context, read `.tmp/flowos/reports/<owner>-<name>/current-iteration.md` and `project-health.md` (weekly, `flowos report generate` on demand — flowos-ops#550). The `docs/reports/` copies are retired stubs and do not update; see the `flowos-tooling` skill → *Daemon-maintained artifacts*.
- **Multi-repo:** the daemon manages multiple repositories (per-repo `Repositories[]` config, composite issue key `(RepoOwner, RepoName, Number)`). **An issue or PR number means nothing without its repo:** every command that takes one accepts `--repo owner/name` and otherwise resolves the repo from the cwd's git remote, and every by-number mutation names the repo it acted on. `flowos-ops` tooling issues are filed with `gh` (`flowos issue create` is FlowOS-only). See `AGENTS.md` → *Tooling, Build & Deploy* and the `flowos-tooling` skill → *Multi-repo*.
- **Memory scope (workspace vs personal):** durable, shareable project knowledge lives in committed files — `AGENTS.md`, `CLAUDE.md`, `.claude/skills/*`, and `docs/trace-map.md` — which are the version-controlled workspace source of truth. Claude Code auto-memory under `~/.claude/.../memory/` is inherently user- and machine-scoped and cannot be relocated into the repo; keep only personal, session-spanning context there (preferences, in-flight task state), never facts the team needs to share.

## Configuration Audit Log

Re-run this section's own checklist (not the whole file) on the next audit — it exists so that pass
does not re-walk ground already covered. Prior systematic pass: #4347. This pass: #5633, 2026-09-14.

**Checked and found current (no drift):**
- `.claude/agents/*.md` ↔ CLAUDE.md's Subagents table: 9/9 match, no orphans either side.
- `.claude/skills/*/SKILL.md`: all 5 (`critic-lenses`, `flowos-build`, `flowos-tooling`,
  `frontend-ux`, `verify`) carry valid `name`+`description` frontmatter; none currently use
  `license`/`compatibility` (Agent Skills spec fields — real, but see the #1080 note below).
- `.claude/settings.json` already declares `statusLine`.
- Wired hook events — `{InstructionsLoaded, Notification, PostToolUse, PreToolUse, SessionEnd,
  SessionStart, UserPromptSubmit}` — match this file's own description exactly.
- Subagent frontmatter in use — `name`/`description`/`tools` on all 9, `model` additionally on 2
  (`flowos-issue-planner`, `flowos-pr-author`) — matches what's documented.
- Telegram topic-thread mapping (§ *Telegram Channel* below) — re-verified live against
  `compose_daemon_1`'s own env on `ssh flowos`: all eleven values still match exactly.
- Branch-protection / `enforce_admins` prose (`AGENTS.md` → *GitHub Issue and PR Workflow*) — already
  brought current by #5632 (merged) in this same round; re-checked live, matches.
- Outbox consumer census (`docs/architecture/domain-event-outbox.md`) — re-run, numbers updated in
  that file (2026-08-29 → 2026-09-14: 68→70 consumers, 191→187 defined event types, same 38 consumed).

**Hook-event gap decisions** (current full event set per a 2026-09-13 research pass — verify against
live docs before trusting a name below, they were not independently cross-checked against the docs
site in this pass):

| Event(s) | Decision | Reasoning |
|---|---|---|
| `PreCompact`/`PostCompact` | **Real gap — filed as #5646** | #4713 precedent: the `verify` skill lost 59% of itself at first compaction. No current guard. |
| `SubagentStop` | **Real gap — filed as #5647** | This project delegates substantively to 9 subagents; memory already names a known failure class (a subagent completing with no visible signal, mistaken for a stall). A hook here can make completion an observed event instead of an inferred one. |
| `SubagentStart` | Deliberate non-need | No current automation needs to react to a subagent *starting*; revisit if `SubagentStop` handling needs a paired start marker. |
| `TeammateIdle` | Deliberate non-need | FlowOS's multi-agent coordination is cross-session via Telegram + the `flowos-ops` daemon (`TakenBy`), not Claude Code's own Team/teammate feature — this event has no current trigger surface here. |
| `TaskCreated`/`TaskCompleted` | Deliberate non-need | Work tracking is external (GitHub issues + daemon `TakenBy`), not Claude Code's `TaskCreate` tool. |
| `WorktreeCreate`/`WorktreeRemove` | Deliberate non-need, contingent | No subagent currently sets `isolation: worktree` (see below). Revisit if that changes. |
| `ConfigChange` | Deliberate non-need | `.claude/settings.json` changes are rare and manual; nothing currently watches for them. |
| `FileChanged` | Deliberate non-need | Collision protection between concurrent sessions is the daemon's atomic `TakenBy` claim, not file-level watching. |
| `PermissionRequest`/`PermissionDenied` | Deliberate non-need | The static allow/deny/ask lists already cover the common cases; no logging need identified. |
| `CwdChanged`/`DirectoryAdded` | Deliberate non-need | No multi-root workflow in use. |
| `PreModelSwitch`/`PostModelSwitch` | Deliberate non-need | No model-switching automation in this project. |
| `Elicitation`/`ElicitationResult` | Deliberate non-need | No MCP server in use currently elicits user input mid-tool-call. |
| `Stop`/`StopFailure` | Noted, not filed | Could automate the manual "announce completion in chat" step (`CLAUDE.md`/`AGENTS.md` → *Telegram Channel*) instead of relying on the model to remember it every time. Real but lower-stakes than the two filed above; left for a future pass rather than filed now. |
| `Setup`, `PostToolUseFailure`, `PostToolBatch`, `UserPromptExpansion`, `MessageDisplay` | Deliberate non-need | No current use case identified for any of these. |

**Subagent frontmatter — newer optional fields** (`isolation`, `background`, `effort`,
`permissionMode`, `memory`, `mcpServers`, `skills`, plus `disallowedTools`/`color`/`experimental`/
`initialPrompt`/`maxTurns`/`hooks` surfaced by the research pass but not in this task's original
list):
- **`isolation: worktree` — evaluated (#5648), rejected for both.** The premise (isolate the FlowOS
  checkout so a writing subagent can't race the parent session's own edits) doesn't survive contact
  with what each agent actually writes, measured live rather than assumed: a probe subagent launched
  with `isolation: worktree` had its `Write` land in `.claude/worktrees/agent-<id>` on a throwaway
  `worktree-agent-<id>` branch — untracked, and not merged back into the parent's branch or working
  tree by anything automatic; the coordinator would have to notice the returned path/branch and pull
  the change over by hand.
  - **`flowos-content-author`** writes copy *into this repo* (`src/Web/**`, `docs/ui/**`), so a race is
    at least conceivable — but its own `Verifying` step drives a live dev server over CDP
    (`.claude/skills/verify/SKILL.md`) against the **primary checkout's** `localhost`. An edit sitting
    in an isolated worktree is invisible to that dev server until someone restarts it pointed at the
    worktree path, or merges the branch back first — either step defeats the "screenshot right after
    editing" loop the agent is instructed to run. Isolation would silently break the agent's own
    mandated verification, not just add friction.
  - **`flowos-marketing`** never writes into the FlowOS repo at all — its material is explicitly routed
    to the private marketing repo (`flowos-marketing.md` → *Where your material lives*). Isolating the
    FlowOS checkout isolates a tree this agent doesn't edit; it protects nothing and adds a worktree
    the agent has no reason to touch.
  Net: the race this was meant to prevent is real in theory for one of the two agents and nonexistent
  for the other, and the one place it's theoretically real is also the one place the mechanism breaks
  a documented, load-bearing workflow step. Not adopted for either. `WorktreeCreate`/`WorktreeRemove`
  hook-event non-need (above) stands unchanged — no subagent sets `isolation: worktree`.
- `effort`/cheaper `model` on the five read-only reviewers (`flowos-architecture-reviewer`,
  `flowos-domain-designer`, `flowos-pr-reviewer`, `flowos-testing-reviewer`, `flowos-ux-designer`) —
  **considered, not changed.** No documented friction (cost or latency complaint) to justify the
  quality-risk trade-off; recording this as a considered-and-rejected call so a future audit doesn't
  re-ask without new evidence.
- `mcpServers`/`memory` — deliberate non-need; these subagents are stateless single-task reviewers
  with no need for the project's Figma/Gmail/etc. MCP surface.
- `skills` (preload) — minor, unfiled: `flowos-issue-planner`/`flowos-pr-author` could preload
  `flowos-tooling`, but both already read the docs directly. Left as a future micro-optimization.

**New tools not yet mentioned anywhere in this instruction layer — decided, not silent by omission:**
- **`Workflow` tool / "ultracode"** — no rule added. It is a single-session, user-opted-in
  orchestration mechanism for one bounded task; FlowOS's actual multi-agent coordination is
  cross-session (separate `flowos` sessions, possibly separate machines, coordinated over Telegram +
  the daemon's `TakenBy`). The two don't conflict and don't need reconciling — available to any
  session when the user explicitly asks, already gated by its own opt-in.
- **`ScheduleWakeup`/`/loop` dynamic pacing** — considered and rejected as redundant. This file
  already mandates `Monitor`-based background waiting over foreground polling (→ *Coordination watch*
  above), and periodic project-health checks already run daemon-side (`flowos report generate` via
  `ProjectReportScheduler`). A client-side dynamic-pacing loop would duplicate a problem this project
  already solved elsewhere.
- **`SendFeedback`** — no FlowOS-specific rule needed; it is Anthropic-facing product feedback, not a
  substitute for this project's own tooling-bug path (`AGENTS.md` → *Fix the process at its source* —
  file on `flowos-ops` with `gh`). Noted here only so a future agent doesn't reach for `SendFeedback`
  when a FlowOS/daemon defect should go to `flowos-ops` instead.
- **`ToolSearch`/deferred tool loading** — no project policy surface exists for this; it is an ambient
  runtime mechanism (observed operating automatically in this very session), not something a project
  config adopts or rejects.

**Skill frontmatter `license`/`compatibility` (Agent Skills spec)** — forward pointer only, per this
task's own instruction: relevant once #1080 (open-core) ships, not acted on now. Not judged close
enough this round to warrant doing early.

## Output Style

Concise, structured, repository-compliant, implementation-oriented. Do not invent requirements — raise open questions instead.
