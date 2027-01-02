---
paths:
  - "CLAUDE.md"
  - "AGENTS.md"
  - ".claude/agents/**"
  - ".claude/skills/**"
  - ".claude/settings.json"
  - ".claude/rules/**"
---

<!-- Moved out of CLAUDE.md by #6260, as #4705 did for hooks: it is read only during an
     instruction-layer audit, and in CLAUDE.md it was loaded into every session. -->
## Configuration Audit Log

Re-run this checklist (not the whole of `CLAUDE.md`) on the next audit — it exists so that pass
does not re-walk ground already covered. Prior systematic pass: #4347. Full pass: #5633, 2026-09-14.
Latest pass: #8347, 2026-10-22 (CLI 2.1.308, first block below the Slack paragraph). Corrections against the Claude Code docs as of 2026-09-25 (CLI 2.1.282): #6260 — the `Monitor`
recipe, the read-only-subagent claim, the Chrome DevTools plugin, the GitHub MCP wording, and the two
rows below that had shipped. Hook wiring against the same docs: #6259 — `if` filters, `async`,
`filter-build-output` no longer self-approving, and the `StopFailure`/`PostModelSwitch` rows below
(detail and live measurements in `.claude/rules/hooks.md`).

**Permission lists — decision of flowos-ops#2645 (2026-11-23), so the next audit does not re-walk it.**
An agent does not edit `permissions.*` in any file, `core-edit:ok` or not (security settings); the owner or the host's own user does. What is decided:
- **Where an entry lives.** Shared `.claude/settings.json`: the safe set common to every host (read-only git, `git push` of a feature branch — `deny` keeps `origin main|master`, `ask` keeps the force forms —, `flowos` non-admin verbs, build/test, `gh` reads). Local: this host only, and a prefix rule (`Bash(cmd:*)`), never a pasted command line with a scratchpad path, pid, IP or token. User-level: the permission mode.
- **`git push` is out of `ask`** and the stranded-push guard is the hook, not a prompt (QA's and Tesseract's point on the issue: a prompt only asks «sure?»).
- **The mode matters more than the list.** On Zenbook, QA's host and flowos-dev-host `~/.claude/settings.json` has `defaultMode: auto` (an `autoMode` classifier), so what stops work there is hooks and the classifier; their local lists say little about what a default-mode host would stop on. Measure a shared change on a default-mode host.
- **The compound-command trap.** A compound line prompts if ANY part is unlisted — 91% of 18 418 measured Bash calls were compound. Not the verb but the shape: a `for … do … done` loop, `$var` in an argument, backticks inside double quotes, `GH_TOKEN=$(cat …)`. Write one `gh … --jq` call or one `flowos` call instead; a pattern with a backtick goes in single quotes.
- **A local file is audited by pattern, not by reading it** (it holds credentials): count entries that match scratchpad paths, `echo "exit=…"`, `kill -0 <pid>`, `nohup … $!`, LAN IPs, an old org name, a token shape, a line over 200 characters, an exact duplicate. Measured 2026-11-23 on flowos-dev-host: FlowOS-local 927 entries, 271 match (13 token-shaped), 9 exact duplicates; flowos-ops-local 929 / 271 / 9, and flowos-ops has no shared allow list at all.

**#6447 (2026-09-28), follow-up to #6260's two live findings:** (1) no `.claude/hooks/*.py`,
`.claude/agents/*.md`, `CLAUDE.md`, or `AGENTS.md` text assumes a `Monitor` survives unattended past
its 30-minute cap — the re-arm recipe in CLAUDE.md matches this session's own observed behaviour
(cap enforced at exactly 1,800,000ms; expiry delivers one notice; no doc claims a specific exit
code, so there was no exit-code claim to correct). (2) every `mcp__github__*` reference in the
instruction layer already states or falls back to `gh`/`flowos` (AGENTS.md → *GitHub access*); the
one gap #6260 actually left — the dangling plugin/permission entry — was closed by #6448
(`enabledPlugins["github@claude-plugins-official"]: false`, merged). Also found and fixed in this
pass, unrelated to either of #6260's two findings: three `.claude/rules/config-audit.md` lines
still named the retired `AGENTS.md → *Telegram Channel*` section and "cross-session via Telegram"
after the 2026-09-27 Slack cutover (ADR-0002) — corrected below and in the *Internal identifiers*
table entry (`AGENTS.md`), whose placeholder env-var names (`SLACK_TEAM_ID` etc.) never matched the
daemon's real `Slack__*` config keys, now re-verified live and corrected. A genuine gap the pass
could not close inline — `flowos-edit-guard.py` still only recognises a Telegram `chat_id`/IPv4
literal, not a Slack team/channel/user id or bot/app token — is filed as #6466 rather than
designed ad hoc here (same "file the real gap, don't act on it inline" discipline #5633 used for
#5646/#5647/#5648).

**#6968 (2026-10-04) — release-window instruction-layer pointers, no banner.** (The weekly window itself was replaced on
2027-01-02 by «any day, verified on staging, green `ci`»; the pointers stayed.) The short-cycle
delivery epic (#6964) added two policy docs — `docs/process/project-management/release-windows.md`
(#6965, merged) and `docs/process/feature-flags.md` (#6966) — plus a per-window promotion path
(#6967). This task wired **pointers** into the instruction layer, deliberately **no duplicated
rules**: `AGENTS.md` → *Production* points to release-windows.md for *when* a promotion happens;
`AGENTS.md` → *Development Rules* points to feature-flags.md for the release-flag policy; `CLAUDE.md`
→ *Session Memory and Bootstrap* carries one pointer bullet for both. **A SessionStart/hook
window-or-freeze banner was evaluated and NOT added** — justified, not silent: (1) there is no
freeze-state source of truth for a banner to read (freeze is declared by the owner in chat, not a
stored flag), so the freeze half would show nothing real; (2) "the window announces itself" is a
*cadence* signal, and this project's rule is that a cadence belongs to a **scheduler, not a
per-session ritual** (`planning-cadence.md`) — the scheduler is the daemon, which already surfaces
it to Slack via the release topic (flowos-ops#2251) and the changelog (flowos-ops#2248). A FlowOS
client banner would duplicate that and fire per session rather than per window. No `.claude/rules/hooks.md`
change, because no banner was added. Revisit only if a stored freeze flag appears that a banner could
honestly read.

**#8347 (2026-10-22, CLI 2.1.308) — re-audit against the docs fetched that day.** Changelog 2.1.282–2.1.294 was **not read** (the fetch was cut off inside 2.1.295), so "no change" below means "none found in what was read", not "none exist".
- **Unchanged, verified against the current docs:** `Monitor` is still capped at 30 minutes and documents no `persistent` parameter (default deadline 5 minutes) — the `CLAUDE.md` re-arm recipe stands. Plain `PostToolUse` stdout still reaches the agent only via `hookSpecificOutput.additionalContext` (or `updatedToolOutput`, or exit 2). `Bash(git push *)` does not match `git -C . push …` / `git -c k=v push …`; the docs call it not a security boundary, which is why `block-push-main` inspects the command itself.
- **Fixed:** `.claude/rules/hooks.md` had no section for `suite-reach`, `session-end-reap-watch` (and its shared `watch-ownership.sh`) or `statusline`, all wired in `settings.json` — added. The deny rules `Bash(git push * main:*)` / `master:*` raised a startup warning; now `main*` / `master*` (owner-observed). **Side effect worth knowing:** `main*` also matches a branch named `main-fix`; pushing one is denied until the rule is tightened to `Bash(git push * main)` plus the explicit refspec forms already listed.
- **New, decided:** hook `onFailure: "block"` (2.1.295), `asyncRewake`, `updatedToolOutput` for every tool, `classifierContext` (2.1.236) — no current need; `filter-build-output` stays a `PreToolUse` rewrite for the reason in `hooks.md`. Subagent `omitClaudeMd` (2.1.271), `autoCompactWindow` (2.1.296), `maxTurns` — considered for the five reviewers, **not adopted**: they rely on the `AGENTS.md` rules, and no cost complaint justifies the quality risk (same call as `effort`/`model` above). Skill frontmatter `paths`, `when_to_use`, `disallowed-tools`: unused, no need.
- **Unverified, left as is:** whether `if` sees through `env`/`timeout` on 2.1.308 (the docs are silent; `hooks.md` carries the 2.1.282 measurement); which hook events were added since 2.1.282 (the docs list 33 — the eleven this repo wires or has decided on are unchanged).
- **Filed, not fixed here:** `.claude/skills/verify/SKILL.md` is 22,714 bytes (~5.7k tokens at the bytes/4 estimate `compact-skill-guard` uses), over the ~5k-token re-attach budget — it was 47,760 bytes at #4713. Splitting it into reference files is its own change.

**flowos-ops#2645 (2026-10-26) — permission lists.** Measured on one host: 91% of 18 418 Bash calls are compound, and a compound line prompts if *any* subcommand is unlisted. `ask` beats `allow`, so `git push` in the shared `ask` made a local `allow` for it do nothing. Decided with Tesseract and QA: `git push` leaves `ask` only together with the `block-push-main` PR-state check (above); `--force`/`-f` stay in `ask`; the deny rules for main/master are the floor; `git switch|pull|merge|stash|show`, `gh pr list|diff`, `gh run list|view`, `podman ps|inspect|images` are allowed. Not settled: `python3`, `node`, `curl -s` (run arbitrary code). All three hosts run `defaultMode: auto` with an `autoMode` classifier, so allow-list counts say little about where prompts actually come from — a transcript records the call, not whether it stopped. A local `settings.local.json` entry is a prefix rule for one host, never a pasted command line with a scratchpad path, pid or address.

**#10778 (2026-11-18) — PowerShell-tool twins retired.** Owner ruling in chat the same day: Windows is not used for development. Removed the six `.claude/hooks/*.ps1` twins, the `PowerShell` matcher block and all `PowerShell(...)` permission lines from `settings.json`, and the `.ps1` layer of `filter-build-output.test.py`. The git hooks under `.githooks/*.ps1` and `dev.ps1` are untouched — they are the build entry point, not tool hooks. Measured basis: 0 of 45,101 tool calls on one host used the PowerShell tool (other hosts unmeasured; the owner's ruling is what settles it). Revisit only if a Windows agent host appears.

**2026-11-18 (CLI 2.1.325) — re-audit of 2.1.308 → 2.1.325, pair session.** Sources were read through WebFetch, which summarises pages: treat quotes as close paraphrase. Changelog 2.1.308–2.1.315 was **not** in any excerpt read, and 2.1.324 is absent from the page, so "no change" means "none found in what was read".
- **Confirmed, and now in `settings.json`:** `attribution.commit` and `attribution.pr` set to an empty string hide the commit trailer and the PR line (docs: "Set it to an empty string to hide commit attribution" / "…pull request attribution"; `attribution: false` hides all; `includeCoAuthoredBy` is deprecated and this repo never used it). Still to observe: a commit and PR made by a session that loaded the file.
- **Confirmed:** `if` is evaluated on `PreToolUse`, `PostToolUse`, `PostToolUseFailure`, `PermissionRequest` and `PermissionDenied`, and never runs on other events — so the five `stage-hint` handlers on `PostToolUse` are valid (and fired live). Not found: whether `if` applies to `async: true` hooks; none of ours combines them.
- **No action:** 33 hook events listed (the ten wired plus the decided non-needs above); `async` hooks cannot block or rewrite, which is why no guard is async; subagent frontmatter and the five skills show no change or deprecation in range; relative `deny`/`ask` rules such as `Read(./.env)` were fixed in 2.1.325 to keep covering the project after a `cd`, so the existing rules are fine on a current CLI (an older CLI loses them after a `cd` — the version floor is not enforced here).
- **Noted, not adopted:** `sandbox.autoAllowBashIfSandboxed` (2.1.325) — sessions here run `defaultMode: auto`; a 2.1.319 change refuses (rather than asks) an exact Bash `ask` rule when a broader `deny` covers it — none of our `ask` rules is shadowed that way.

**Checked and found current (no drift):**
- `.claude/agents/*.md` ↔ CLAUDE.md's Subagents table: 9/9 match, no orphans either side.
- `.claude/skills/*/SKILL.md`: all 5 (`critic-lenses`, `flowos-build`, `flowos-tooling`,
  `frontend-ux`, `verify`) carry valid `name`+`description` frontmatter; none currently use
  `license`/`compatibility` (Agent Skills spec fields — real, but see the #1080 note below).
- `.claude/settings.json` already declares `statusLine`.
- Wired hook events — `{InstructionsLoaded, Notification, PostCompact, PostToolUse, PreCompact,
  PreToolUse, SessionEnd, SessionStart, SubagentStop, UserPromptSubmit}` — re-read from
  `.claude/settings.json` by #6260 (the #5633 list predated #5646/#5647 and omitted three); the
  hook documentation in `.claude/rules/hooks.md` covers all ten.
- Subagent frontmatter in use — `name`/`description`/`tools` on all 9, `model` additionally on 2
  (`flowos-issue-planner`, `flowos-pr-author`) — matches what's documented.
- Slack topic-channel mapping (`AGENTS.md` → *Team chat (Slack)*) — re-verified live against
  `compose_daemon_1`'s own env on `ssh flowos` (`Slack__TopicChannels__*`, post-ADR-0002 cutover
  2026-09-27, superseding the pre-cutover `Notifications__TopicThreads__*` check this line used
  to describe): all eleven topics still resolve to the channel grouping the table in `AGENTS.md`
  names (#6447).
- Branch-protection / `enforce_admins` prose (`AGENTS.md` → *GitHub Issue and PR Workflow*) — already
  brought current by #5632 (merged) in this same round; re-checked live, matches.
- Outbox consumer census (`docs/architecture/domain-event-outbox.md`) — re-run, numbers updated in
  that file (2026-08-29 → 2026-09-14: 68→70 consumers, 191→187 defined event types, same 38 consumed).

**Hook-event gap decisions** (current full event set per a 2026-09-13 research pass — verify against
live docs before trusting a name below, they were not independently cross-checked against the docs
site in this pass):

| Event(s) | Decision | Reasoning |
|---|---|---|
| `PreCompact`/`PostCompact` | **Wired** — #5646 (closed): `compact-skill-guard` + `skill-invoke-log` | #4713 precedent: the `verify` skill lost 59% of itself at first compaction. |
| `SubagentStop` | **Wired** — #5647 (closed): `subagent-stop-log` | This project delegates substantively to 9 subagents; memory already names a known failure class (a subagent completing with no visible signal, mistaken for a stall). A hook here can make completion an observed event instead of an inferred one. |
| `SubagentStart` | Deliberate non-need | No current automation needs to react to a subagent *starting*; revisit if `SubagentStop` handling needs a paired start marker. |
| `TeammateIdle` | Deliberate non-need | FlowOS's multi-agent coordination is cross-session via Slack (Telegram before the 2026-09-27 ADR-0002 cutover) + the `flowos-ops` daemon (`TakenBy`), not Claude Code's own Team/teammate feature — this event has no current trigger surface here. |
| `TaskCreated`/`TaskCompleted` | Deliberate non-need | Work tracking is external (GitHub issues + daemon `TakenBy`), not Claude Code's `TaskCreate` tool. |
| `WorktreeCreate`/`WorktreeRemove` | Deliberate non-need, contingent | No subagent currently sets `isolation: worktree` (see below). Revisit if that changes. |
| `ConfigChange` | **Wired** — flowos-ops#3063 (supersedes «non-need»): `config-watch` | The old reasoning («rare and manual») is why nothing noticed an out-of-band `settings.json` write mid-session; warn by default, `FLOWOS_CONFIG_WATCH=block` to refuse (`hooks.md` → *config-watch*). |
| `FileChanged` | Deliberate non-need | Collision protection between concurrent sessions is the daemon's atomic `TakenBy` claim, not file-level watching. |
| `PermissionRequest` | Deliberate non-need | The static allow/deny/ask lists already cover the common cases; no logging need identified. |
| `PermissionDenied` | **Wired** — flowos-ops#3151: `review-denied-log` | A refused `pr review` made the pending-review prompt repeat every turn; the event fires only for an auto-mode classifier denial (`hooks-audit-stack.md`). |
| `CwdChanged`/`DirectoryAdded` | Deliberate non-need | No multi-root workflow in use. |
| `PreModelSwitch`/`PostModelSwitch` | Deliberate non-need — re-decided #6259 | The one candidate consumer is `model-tier-suggest`. Its "no model field" premise still holds for its own `UserPromptSubmit` trigger, and its real limit is that the trigger is starved, which knowing the tier would not fix (`hooks.md` → *model-tier-suggest*). |
| `Elicitation`/`ElicitationResult` | Deliberate non-need | No MCP server in use currently elicits user input mid-tool-call. |
| `Stop` | Noted, not filed | Could automate the manual "announce completion in chat" step (`CLAUDE.md`/`AGENTS.md` → *Team chat (Slack)*) instead of relying on the model to remember it every time. Real but lower-stakes than the two wired above; left for a future pass rather than filed now. |
| `StopFailure` | Not adopted — decided #6259 | The case it targets is real: a session that died on an API error currently reads as `agent.stuck`. The event suits a side-effect-only hook (it ignores all hook output), but it fires per failed request, so a rate-limit burst would post a burst. A chat post needs `notify-attention`'s backoff first, and re-using that is its own design, not a line in this pass. Matcher values per the docs: `rate_limit`, `overloaded`, `authentication_failed`, `server_error`, and eight others. |
| `PostToolUseFailure` | Deliberate non-need — surfaced #6259 | It can add context but not replace output. That is why `filter-build-output` stays a `PreToolUse` rewrite rather than moving to `PostToolUse` → `updatedToolOutput`, which would miss every failing build (`hooks.md` → *filter-build-output*). |
| `Setup`, `PostToolBatch`, `UserPromptExpansion`, `MessageDisplay` | Deliberate non-need | No current use case identified for any of these. |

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
- `effort`/cheaper `model` on the five reviewer subagents (`flowos-architecture-reviewer`,
  `flowos-domain-designer`, `flowos-pr-reviewer`, `flowos-testing-reviewer`, `flowos-ux-designer`) —
  **considered, not changed.** No documented friction (cost or latency complaint) to justify the
  quality-risk trade-off; recording this as a considered-and-rejected call so a future audit doesn't
  re-ask without new evidence.
- `mcpServers`/`memory` — deliberate non-need; these subagents are stateless single-task reviewers
  with no need for the project's Figma/Gmail/etc. MCP surface.
- `skills` (preload) — minor, unfiled: `flowos-issue-planner`/`flowos-pr-author` could preload
  `flowos-tooling`, but both already read the docs directly. Left as a future micro-optimization.

**New tools not yet mentioned anywhere in this instruction layer — decided, not silent by omission:**
- **`Workflow` tool / "ultracode"** — no rule added, and **off by the owner's setting**: the owner's
  user settings carry `enableWorkflows: false` (read on flowos-dev-host, 2026-09-25, #6260), and
  ultracode is unavailable while workflows are off. It is a user-level setting, so another host can
  differ — read `~/.claude/settings.json` rather than this line. Were it on, it would not need
  reconciling: it orchestrates one bounded task inside one session, while FlowOS's multi-agent
  coordination is cross-session (Slack + the daemon's `TakenBy`).
- **`ScheduleWakeup`/`/loop` dynamic pacing** — considered and rejected as redundant. This file
  already mandates `Monitor`-based background waiting over foreground polling (→ `CLAUDE.md` →
  *Coordination watch*), and periodic project-health checks already run daemon-side (`flowos report generate` via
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
