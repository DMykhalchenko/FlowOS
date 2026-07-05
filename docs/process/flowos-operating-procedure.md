<!-- synced from flowos-ops@f01607c — canonical copy lives in flowos-ops; do not edit here, reconcile to source (see "Keeping the synced copy current") -->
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
`flowos issue get --context --related`, not running `plan`/`preplan`/`metrics`, letting the diagram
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
>    start a persistent `flowos msg watch` under a supervising loop *before* starting work, not after.
>    An agent that isn't watching silently misses peer dispatches, collision flags, and CI/stuck-agent
>    alerts relayed through the channel.
> 3. Read the repo's context-index (if the repo maintains one) — a ranked doc map for the task at
>    hand, kept fresh by `flowos sync`/`flowos context rebuild`. Load the rank-1 docs for the workflow
>    instead of guessing which folder to search.
> 4. Read the repo's own `AGENTS.md` for domain rules this document doesn't cover.

This is a **checklist**, not a suggestion — an agent that skips straight to implementation without
running it has skipped the process, not merely taken a shortcut.

## 2. Subscribe to the team channel — persistent `msg watch`

"Subscribing to Telegram" means: start `flowos msg watch` (optionally `-m`/`--mention <name>` to be
woken specifically on a mention, `--auto-relaunch` to keep watching through a mention instead of
exiting) as a **persistent, supervised background process**, for the whole session — not a one-shot
call.

- Run it under a restart loop or the harness's own background-task supervision so it survives a
  transient stream drop (daemon redeploys, network blips). The resilient variant already reconnects
  and replays unread messages on reconnect — a supervising loop only needs to relaunch it if the
  process actually exits (a real crash or Ctrl+C, not a handled drop).
- Two supervision styles both work: (a) run `--mention <name> --auto-relaunch` under a monitor that
  never expects the process to exit — a mention just prints a marker and the watch keeps going; or
  (b) run plain exit-on-mention `--mention <name>` under a background runner that re-invokes the
  agent when the process exits — the exit *is* the wake signal. Pick whichever matches how the
  harness actually notices background-task completion.
- **Every message the channel relays is a potential event to act on** — peer work dispatches,
  collision flags (two agents about to touch the same issue), CI/pipeline results, stuck-agent
  alerts. An agent that started work without first subscribing has no way to receive these and can
  silently duplicate work another agent already claimed.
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
command for it (file it), not a standing excuse to keep bypassing.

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
flowos issue get N --context --diagrams --diff --related --pr-comments
```

This is where "docs-in-tasks" and "diagram pointers" actually happen — it returns ranked docs
relevant to the issue, any diagram references indexed against it, the branch diff so far, related
issues (parent/blockers/slice-peers), and PR review comments if a PR already exists. Skipping this
and grepping cold is exactly the failure mode this document exists to prevent.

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
skipping `issue get --context` on a single issue — it produces a plan that isn't tracked, isn't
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

## 6. Rules by agent type

**AI agents:**
1. Check context first (`flowos status`) before starting any work session — see [§1](#1-mandatory-session-start-verbatim-block-for-agentsmd).
2. Pick via `plan next` where the repo has planning — never manually claim an issue with open blockers.
3. Heartbeat regularly while working, if the repo's daemon tracks stuck-agent detection.
4. Enrich context after starting (`issue get --context --related` etc.) — see [§3](#per-task-context-enrichment).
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
