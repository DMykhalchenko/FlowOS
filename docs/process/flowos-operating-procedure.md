<!-- synced from flowos-ops@f5414c0f — canonical copy lives in flowos-ops; do not edit here, reconcile to source (see "Keeping the synced copy current") -->
# FlowOS Operating Procedure (FOP)

Trace ID: TRC-PROC-FOP-001

**Canonical home: `flowos-ops` repo** (`docs/process/flowos-operating-procedure.md`). Every repo that
uses the `flowos` CLI keeps a synced copy at the same relative path — see [Keeping the synced copy
current](#keeping-the-synced-copy-current). If this file and a repo's copy disagree, this one wins.

This document is repo-agnostic: it describes how to use the `flowos` tool, not any repo's domain
rules. A consuming repo's own `AGENTS.md` should hold only its domain-specific rules and a pointer
to this file — not a duplicate copy of the process.

## Why this document exists

Real incident (2026-07-06): agents on two different repos were bypassing the `flowos` tool —
reading/writing issues via raw `gh`/API, skipping the context-index at session start, never calling
`flowos issue get` (its context and related-issue loading is default-on), not running `plan`/`preplan`/`metrics`, letting the diagram
index go stale. Root cause: the process lived in an **opt-in skill** in one repo (nothing forces it
in front of an agent before it starts working) while the other repo baked the same process directly
into `AGENTS.md` (never skipped). The two copies had already diverged before anyone noticed.

The fix is structural, not just "try harder": anything **mandatory** goes inline into every
consuming repo's `AGENTS.md`, not behind a skill invocation an agent might not think to make.
Reference material (full command tables, gate internals) can stay skill-gated, since an agent that
needs it will look it up — the problem was never the *lookup* material being opt-in, it was the
*start sequence* being opt-in.

---

## 1. Mandatory session start (verbatim block for AGENTS.md)

Every consuming repo's `AGENTS.md` should include this block, near the top, under its own "How to
start any task" section — not deferred to a skill:

> **Before any non-trivial work, in order:**
> 1. `flowos status` — current work context, daemon health, staleness of every local data source.
>    If the daemon is unreachable, see the repo's own daemon-unavailable fallback before proceeding.
> 2. **Subscribe to the team channel** (see [§2](#2-subscribe-to-the-team-channel--persistent-msg-watch)) —
>    start a persistent `flowos msg watch` **whose output you read** *before* starting work, not after.
>    An agent that isn't watching silently misses peer dispatches, collision flags, and CI/stuck-agent
>    alerts relayed through the channel — and so does an agent whose watch is running somewhere it
>    cannot read, which looks identical from every other angle.
> 3. Read the repo's context-index (if the repo maintains one) — a ranked doc map for the task at
>    hand, kept fresh by `flowos sync`/`flowos context rebuild`. Load the rank-1 docs for the workflow
>    instead of guessing which folder to search.
> 4. Read the repo's own `AGENTS.md` for domain rules this document doesn't cover.

This is a **checklist**, not a suggestion — an agent that skips straight to implementation without
running it has skipped the process, not merely taken a shortcut.

## 2. Subscribe to the team channel — persistent `msg watch`

"Subscribing to the team channel" (Slack since ADR-0002, bridged by the daemon) means: start `flowos msg watch` (optionally `-m`/`--mention <name>` to be
woken specifically on a mention, `--auto-relaunch` to keep watching through a mention instead of
exiting) as a **persistent, supervised background process**, for the whole session — not a one-shot
call.

- **Supervision means "something relaunches it AND you still read its output".** The second half is
  the one that gets lost, and it fails silently: a watch started with `nohup`/`&`, or under a loop
  that redirects to a log, satisfies every "is the watch running?" check and delivers the channel to
  nobody. The agent believes it is coordinating and receives nothing (flowos-ops#2504 in the FlowOS
  repo, where an orphaned watch held the subscription for a whole session). Whatever supervises it
  must surface its lines back to the agent — in Claude Code that is a persistent `Monitor` task, not
  a shell loop.
- **A watch left behind by an earlier session is not yours** and holds the one-watch lock. Take it
  over with `flowos msg watch --takeover` (it stops the process the lock itself names). Avoid
  `pkill -f 'flowos msg watch'` inside a shell command that contains the same text — the pattern also
  matches that shell, which dies (exit 144) before the new watch starts. `--attention` additionally
  prints peers' attention pings (idle / permission / release-credential), which are withheld by
  default because only their own terminal can answer them (#2372).
- **Issue threads (flowos-ops#2545).** The claim card `flowos issue start` posts to `#ops-work` is the root of that
  issue's Slack thread, and the issue's PR, review, CI and staging-deploy messages reply under it. What the watch
  prints is unchanged, and a session does nothing different - except that a PR must name its issue (`Closes #N`, or
  `Related: [owner/name]#N` via `flowos pr open --issue N --relates`), because that line is how the daemon finds the
  thread. To see an issue's whole story, open its thread in `#ops-work`. Detail: flowos-ops
  `docs/runbooks/messaging.md` -> *One thread per issue*.
- **A quiet watch (flowos-ops#2560).** `flowos msg watch --mine` shows only the threads you follow (the issues you hold
  or review, or `flowos msg subscribe <issue>`), the critical alerts and chat addressed to you; `flowos msg pair add
  <identity>` also follows a peer you work with, including the issue they claim next (`--mine --pair <identity>` for one
  watch). The plain watch is unchanged. Detail: `docs/runbooks/messaging.md` -> *Following a thread*.
- Relaunch only after the process has actually **exited**. The resilient variant reconnects and
  replays unread messages on its own, so a handled drop needs no help. A loop that relaunches while
  the old instance still lives is refused by the single-instance guard (#194) — one watch per CLI
  identity — and the refusal now names the holding pid so it cannot be mistaken for a stuck lock
  (#515). The lock is an OS file handle released the instant the holder dies, for any reason
  including `kill -9`, so a loop that waits for a real exit never meets it.
- Two supervision styles both work: (a) run `--mention <name> --auto-relaunch` under a monitor that
  never expects the process to exit — a mention just prints a marker and the watch keeps going; or
  (b) run plain exit-on-mention `--mention <name>` under a background runner that re-invokes the
  agent when the process exits — the exit *is* the wake signal. Pick whichever matches how the
  harness actually notices background-task completion.
- **Every message the channel relays is a potential event to act on** — peer work dispatches,
  collision flags (two agents about to touch the same issue), CI/pipeline results, stuck-agent
  alerts. An agent that started work without first subscribing has no way to receive these and can
  silently duplicate work another agent already claimed.
- The watch also surfaces **critical alerts** inline — `deploy.failed`, `pipeline.failed`,
  `agent.stuck`, `agent.subagent_stalled`, `main.red` — rendered as `❌ <event> <repo> <sha> step: …`
  with the tail of the failing output (flowos-ops#393). They previously reached only their Telegram
  topic, so a watching operator could miss a failed deploy entirely: the ops daemon sat on a stale
  build for hours because nobody saw the alert. A successful `deploy.passed` is shown too, in green
  (flowos-ops#429) — seeing only failures, an operator cannot tell "not deployed yet" from "deployed
  and fine", and the second is the common case. `--no-alerts` restores chat-only output.
- Announce your own presence once connected (`flowos msg send "<your name> ready — starting work"`),
  using your own display name — never a hardcoded one copied from an example.
- Process anything queued from before you connected — the channel does not replay history further
  back than "unread since you last connected," so if nothing arrived while you were offline, proceed
  normally; if something did, act on it (an issue-start command, a reassignment, a merge notice)
  before starting new work.

## 3. Flowos-first — don't reach for raw `gh`/API when a `flowos` command exists

**Read** (issue/PR details, labels, comments, searches): use `flowos issue get`/`issue list` where
they cover it. Reach for `gh api` or a raw GitHub API/MCP call only for what `flowos` genuinely
doesn't expose yet — and if a gap turns up repeatedly, that is itself a signal the CLI should grow a
command for it (file it), not a standing excuse to keep bypassing. That is exactly how
`flowos pr checks` came to exist: one session reached for `gh api …/commits/<sha>/status` fifteen
times before anyone noticed the gap.

**Reading CI state is no longer a gap.** Use `flowos pr checks <N>` — it reads the checks on the
PR's **head** commit and names that sha. GitHub reports `pending` for a commit with *no* statuses at
all, the same word it uses for a run in flight, so `gh pr view --json statusCheckRollup` shows the
**previous** commit's green when a follow-up push never triggered CI. `pr checks` says "no check has
reported on `<sha>`" and exits non-zero. For *why* a step failed, `flowos pipeline status <run-id>`
prints the steps, their exit codes and the failing step's captured output — no container log needed.

**Screenshots go through `flowos pr attach <N> <file>...` / `flowos issue attach <N> <file>...`**
(flowos-ops#2270), not through a pasted local path or a PNG committed into the product repo. The CLI
sends the bytes, the daemon stores them on an orphan `attachments` branch of the **private**
flowos-ops repo and keeps one `### Screenshots` comment on the PR/issue current (a second attach
edits it, the same image attached twice stores nothing new). The type is judged by content, at most 10
images / 2 MB each / 3 MB per call. Only people with access to flowos-ops can open the links, so an
image of a tenant's data never reaches the public FlowOS repo. `--caption "390px dark"` labels a call.

**An issue or PR number means nothing without its repo.** Every command that takes one accepts
`--repo owner/name`; without it the repo is resolved from the cwd's git remote, not from a daemon
default, and every by-number mutation names the repo it acted on. A bare `#379` is ambiguous the
moment a second repo is registered — and a command that guesses will eventually guess wrong.

**Create** (issues, PRs, branches): route through `flowos` (`issue start` / `issue finish` /
`pr open`) so branch naming, labels, status transitions, and context tracking all happen
consistently. A repo may have its own rule for when raw `gh` is acceptable for creates (e.g. a
lighter-governance tooling repo vs. a heavier-governance product repo) — that's a domain rule for
the repo's own `AGENTS.md` to state, not something this document overrides.

**Update** (status, labels, comments, closing): any source is fine — `gh`, `flowos`, or the GitHub
MCP tools — since updates don't have the same branch/context-tracking side effects as a create.

### Per-task context enrichment

Once work starts on an issue, pull its full context before diving into implementation:

```
flowos issue get N --diff --pr-comments
```

Two flags, not five. **`--context` and `--related` are default-on and the class diagram is injected
by default**, so the longer form this section used to prescribe was mostly inert — verified against
`flowos issue get --help` on CLI 0.3.74, where `--diagrams` is kept only for compatibility and says
so in its own description. A mandated incantation that is largely a no-op teaches typing that
changes nothing, and hides which part still matters (flowos-ops#1237; the consuming repo's
`AGENTS.md` had already dropped the three inert flags, which is how the divergence was found).

This is where "docs-in-tasks" and "diagram pointers" actually happen — it returns ranked docs
relevant to the issue, the module class diagram, the branch diff so far, related issues
(parent/blockers/slice-peers), and, with `--pr-comments`, PR review comments if a PR already exists.
Skipping it and grepping cold is exactly the failure mode this document exists to prevent.

Diagrams are hand-authored (mermaid/plantuml) directly in the repo's own docs; the daemon indexes
pointers to them (it indexes, it does not render) so `--diagrams` can surface the relevant one for
an issue. Write diagrams where the repo's doc conventions say to, not in a separate tool-specific
location — the daemon's index follows the docs, not the other way around.

### Planning loop (the "mini-SAFe")

For iteration-level work, the same tool-first rule applies to planning, not just individual issues:

```
flowos sync            # refresh the local backlog from GitHub
flowos preplan          # governance drift, stuck agents, CI health, TODO markers — scan before planning
flowos plan create      # build the next iteration slice
flowos plan next        # pick the next unblocked, unassigned issue
flowos drift            # batch governance audit across the backlog
flowos metrics iteration / metrics close   # velocity + retro data at iteration boundaries
```

Running an ad-hoc triage via a subagent + raw `gh` instead of this loop is the same class of miss as
skipping `issue get` on a single issue — it produces a plan that isn't tracked, isn't
governance-checked, and doesn't feed the velocity/metrics history the next planning cycle uses.

## 3a. Community bug intake

If a repo's daemon bridges a community bug-report channel (`flowos community`), those reports are
**first-class work dispatches, not chat noise** — they arrive over the same coordination channel
[§2](#2-subscribe-to-the-team-channel--persistent-msg-watch) already has you watching, typically as
`community-intake #community: 🐛 New community bug report — flowos community show <id>`. No separate
subscription is needed, but the triage runbook below is mandatory whenever one appears:

1. `flowos community show <id>` — read the report text and screenshot URL.
2. Triage it into a normal Bug issue (`flowos issue create --type bug --domain ... --parent ...`,
   with a `source:community` label, the report id, and the screenshot linked in the body).
3. `flowos community triage <id> --issue <url>` — mark the report triaged and link it to the issue.
4. At release time, `flowos community notify-fixed` announces every triaged report whose linked Bug
   has since closed — this closes the loop back to the reporter. Run it as part of the release
   routine, not ad hoc.

`flowos community list` shows the intake queue. Treat it the same as any other queue this document
covers — don't let it sit unprocessed because it arrived as chat rather than an assigned issue.

## 4. Command reference

The full, canonical command reference is `flowos --help` / `flowos <command> --help` — the CLI's
help output is generated from the same command definitions that execute, so it cannot drift from
reality the way a hand-maintained table can. Consult it directly rather than memorizing a copy here.
The categories worth knowing exist, so you reach for the tool instead of `gh`:

| Category | What it's for |
|---|---|
| `status`, `context` | Current work context, daemon health, data-source staleness |
| `sync`, `normalize` | Pull the GitHub backlog into local state; extract structured fields from issue bodies |
| `issue` | Full lifecycle: list, get (with `--context`/`--diagrams`/`--diff`/`--related`/`--pr-comments`), start, validate, report, finish, block/unblock |
| `commit`, `push`, `changes` | Git operations tracked against the current work context |
| `review` | Claim/approve/request-changes on issues awaiting review |
| `pr` | Open/validate a PR body against the repo's template |
| `plan` | Create iteration slices, pick the next issue, list slices |
| `pipeline` | Run/inspect CI/CD pipeline runs |
| `audit`, `drift` | Governance completeness checks — single issue or batch |
| `metrics` | Iteration throughput, lead time, stuck incidents, velocity |
| `agents` | Registered agents, heartbeat (stuck-agent detection) |
| `msg` | Team channel — `send`/`watch` (see [§2](#2-subscribe-to-the-team-channel--persistent-msg-watch)) |
| `community` | Community bug-report intake — see [§3a](#3a-community-bug-intake) |
| `node`, `connect`, `job` | Build-node registry, one-command bootstrap (tunnel+init+serve), job dispatch |
| `daemon` | Daemon health, watch, session list, cache reload |

## 5. Gates and staleness

Gates are **warn-only by default** (surface, don't block) unless a repo's daemon config sets a gate
to hard-block — check the repo's own `AGENTS.md`/config for which gates (if any) are hard in that
repo. Common gates: missing size estimate or acceptance criteria on `issue start`; CI not passed
before `issue finish`; WIP limit per agent.

Local state auto-invalidates on a TTL and `flowos status` shows staleness for every source — don't
assume a locally-cached view is current without checking; re-run `flowos sync` if it's stale.

`flowos sync` is **incremental** (flowos-ops#1726): it resumes from the newest GitHub update time it
already holds for that repo and re-reads only what changed since, so it is cheap to run often.
`flowos sync --force` ignores that watermark and re-reads every issue — the flag to reach for when
you suspect the local store is *wrong* rather than merely old. The daemon's automatic loop syncs the
same way and keeps one full sweep per repo per day.

One limit worth knowing before you trust a `--force` sweep (flowos-ops#1734): it re-reads every
issue, but every write into the store is an upsert and **nothing prunes**. So an issue transferred to
another repository or deleted on GitHub keeps its local row after a full sweep, and `issue get`,
`plan next` and the reports will still show it. A sweep answers "is what I hold up to date", never
"is everything I hold still real".

## 6. Rules by agent type

**AI agents:**
1. Check context first (`flowos status`) before starting any work session — see [§1](#1-mandatory-session-start-verbatim-block-for-agentsmd).
2. Pick via `plan next --agent <your-session-name>` where the repo has planning — it atomically claims (`TakenBy`) the returned issue as part of selecting it, so a concurrent call under a different name can never get the same one. This depends on the local issue cache being kept fresh (`flowos sync`/the repo's own auto-sync cadence — see [§5](#5-gates-and-staleness)); a stale cache can hand out a closed or already-taken issue with false confidence. Never manually claim an issue with open blockers.
3. Heartbeat regularly while working, if the repo's daemon tracks stuck-agent detection.
4. Enrich context after starting (`issue get N --diff --pr-comments`) — see [§3](#per-task-context-enrichment).
5. Report progress at meaningful milestones.
6. Run CI before finishing, if the repo gates on it.
7. On a request-changes / back-to-author outcome, read the findings before re-implementing — don't restart from scratch.
8. Never push directly to the repo's main/default branch — all work goes through issue branches.
9. Validate before finishing, if the repo has a validate command, to catch governance gaps early.

**Human agents:**
1. Run the repo's one-time setup (`flowos init` or equivalent) once per machine.
2. Ensure the daemon is running/reachable before starting work.
3. Sync at the start of each session (or trust the daemon's auto-sync if it has one).
4. Audit before opening a PR, if the repo has an audit command, to catch missing governance fields early.
5. Close out metrics/velocity tracking at the end of each iteration, if the repo tracks it.
6. Run a periodic drift check across the backlog to catch governance decay before it accumulates.

## Keeping the synced copy current

Each consuming repo keeps a copy of this file at the same path
(`docs/process/flowos-operating-procedure.md`) rather than a submodule or symlink, so it stays
readable/diffable in that repo's own history. To avoid silent re-divergence:

1. Copy this file's content verbatim into the consuming repo at the same path.
2. Note the source commit SHA (from `flowos-ops`) in a one-line comment at the top of the copied
   file, e.g. `<!-- synced from flowos-ops@<sha> -->`.
3. Periodically (or when either repo's own AGENTS.md changes in a way that touches process), diff
   the two copies. A mismatch means one side drifted — reconcile back to this canonical copy rather
   than editing the consuming repo's copy independently.

This is intentionally a manual, low-ceremony process for now — see flowos-ops#267 if a lighter-touch
mechanism (a `flowos docs sync-fop` command, a scheduled drift check) becomes worth building once
this content has been validated in practice across both repos.
