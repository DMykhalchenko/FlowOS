# Team chat and picking up work — the full text behind AGENTS.md

Trace ID: TRC-PROC-AGENT-CONFIG-001

The finer conditions, reasons, measurements and cases behind the rules of `AGENTS.md`, moved here word for word on 2027-01-02 (#14146) so that a
session does not read them before every task. **`AGENTS.md` is the rule: where the two differ, it wins.** Change a rule there;
add a case or a measurement here.

## Team chat (Slack)

The team coordinates in one Slack workspace (flowos-ops ADR-0002, cut over 2026-09-27; Telegram before
that, and Telegram still carries the **community** bug-report group, which is not this chat). The
flowos-ops daemon is the source of truth: every message lives in its store, and Slack is one surface of
it. **An agent never talks to Slack directly** — there is no `--channels` plugin and no `reply` tool:
send with `flowos msg send`, receive with `flowos msg watch`.

**A topic is a channel, and the channel is how a message reaches the right eyes.**
`flowos msg send -t <topic>` routes through the daemon's `Slack__TopicChannels__<topic>` mapping:

| Channel | Topics |
|---|---|
| `#ops-general` | none — ordinary coordination; session/issue/review/pr events |
| `#ops-work` | `work` — claims and hand-offs |
| `#ops-ci` | `ci`, `cd`, `deploy`, `cli`, `release` — pipeline/deploy/main events; `release` (#6970) is mapped here but **registered by flowos-ops#2251**, so until that ships it lands in `#ops-general` with a `[release]` prefix |
| `#ops-attention` | `attention`, `reports`, `community`, `feedback` — alerts that need a human; `feedback` (#6970) is mapped here but registered and **not fed** yet: the app has no path to the chat, see #6990 |
| `#ops-staging` | `e2e`, `staging-incidents` |
| `#ops-incidents` | `incidents` — the live **production** system. Grafana posts here too, directly, so it still works while the daemon is down |

Use `-t incidents` for anything about production, `-t staging-incidents` for the same class of thing on
staging, and nothing for ordinary coordination: an incident posted untagged lands in the general
stream next to routine work. A tag that is not mapped lands in `#ops-general` **with a `[topic]`
prefix** rather than failing — so it still sends and still looks fine from here; the daemon's
`SlackHealthCheck` names an unmapped topic, and flowos-ops `ChatTopics.Posted` is where a new one is
registered.

**Addressing.** `flowos msg send --to <name>` reaches a person with a real Slack mention (the only thing
that notifies a phone) and an agent as a marked line on its watch. Owner-only alerts mention the owner
automatically.

**Announce at task boundaries — substantive work only**, skipping one-off lookups and trivial reads:
`flowos msg send -t work "<session-name> started: <brief task>"` and
`flowos msg send -t work "<session-name> done: <one-line verdict>"`. `flowos issue start` / `issue
finish` post the claim and the PR for you.

**One thread per issue (flowos-ops#2545).** The claim card `flowos issue start` posts to `#ops-work` is the
root of that issue's Slack thread; the issue's finish/block events, its PR's merge/conflict/check/review
events, its CI card and its staging-deploy reply land under it instead of in the general stream. What
`flowos msg watch` prints is unchanged. The one thing a session must do: **a PR names its issue** (`Closes
#N`, or `Related: [owner/name]#N` via `flowos pr open --issue N --relates`) — that line is how the daemon
finds the thread, then the branch's trailing number. A claim is found in `#ops-work`; an issue claimed before
threads were on keeps the old behaviour. Detail and the rollback switch: flowos-ops
`docs/runbooks/messaging.md` → *One thread per issue*.

**Following only what is yours (flowos-ops#2560).** `flowos msg watch --mine` is the quiet watch: your own threads (the issues you hold, or `flowos msg subscribe <issue>`), the critical alerts and chat addressed to you - not every peer's events. `flowos msg pair add <identity>` follows a peer you work with, including the issue they claim next; `--mine --pair <identity>` does it for one watch. The plain `msg watch` is unchanged for now. Detail: flowos-ops `docs/runbooks/messaging.md` → *Following a thread*.

## Receiving coordination — starting the watch is mandatory

**It is enforced, not asked (FlowOS#10785).** `flowos issue start|finish`, `flowos plan next` and `flowos pr open` are refused by the `watch-gate` PreToolUse hook while this session has no `flowos msg watch` it can read (same ownership test as the SessionStart banner: a watch left by an earlier session or detached with nohup does not count). The refusal prints the exact `Monitor` call. A leading `FLOWOS_WATCH_GATE_OFF=1` is the only bypass; an unresolvable process ancestry leaves the gate open rather than guessing.

Every session reaches the team chat the same way: the `flowos-ops` daemon bridges it. **Send** with `flowos msg send "<text>"`; **receive** with `flowos msg watch`.

**Mandatory at session start — every agent, as a first action:** start a **persistent** `flowos msg watch` **whose output you read** so you receive the coordination stream for the whole session. Peers dispatch work, flag collisions, and relay CI / stuck-agent alerts through this chat; an agent that is not watching silently misses them — this has caused duplicate work (two agents implementing the same issue). The watch self-heals on a silent stall and does not loop on stale unread mentions (flowos-ops #38 / #44).

Only a watch whose output you read is a subscription (a `Monitor`, never `nohup`/`&`), and the daemon allows one watch per session name: a left-over one is taken over with `flowos msg watch --takeover`, never `pkill -f`. The full recipe is `CLAUDE.md` → *Coordination watch*; the incident is in [`docs/process/coordination-watch-details.md`](../coordination-watch-details.md).

The watch also renders **alerts** inline — `deploy.failed`, `pipeline.failed`, `agent.stuck`, `agent.subagent_stalled`, `main.red`, `disk.pressure` (flowos-ops#393) — and, in green, `deploy.passed` (flowos-ops#429), so a deploy landing is visible and not only a deploy breaking. `--no-alerts` restores chat-only output.

**A `Critical` project-health verdict obliges backlog hygiene before new backlog work.** The weekly
`project.health` alert (flowos-ops#1756) reports the verdict, the counts, and the **issue numbers** —
it replaced a chat line that linked to a report file and said nothing about whether anything was
wrong. On `Critical` it names what to fix. Do it, then `flowos report generate` to re-measure.

The findings are metadata, not a grooming backlog, and that distinction is what makes this bounded
enough to actually be done: a Feature/Task with no **native** sub-issue relation (the body mirror is
not the relation — `AGENTS.md` → *GitHub Issue and PR Workflow*), an issue carrying `status:blocked`,
an issue with no milestone. Each is a correctness problem rather than untidiness: `flowos plan next`
and every label-filtered view already read those issues **wrongly**, so an unhealthy verdict means
the board is lying to the next agent who asks it for work.

Two things this rule is not. It is not a licence to fix a number you have not read — the alert's
numbers are a snapshot of the last weekly tick, so re-measure before acting on a stale one. And it is
not a second copy of the findings: the alert is the authority on what is currently wrong, this
paragraph only says that a Critical verdict must not be scrolled past. An agent that starts on a
Tuesday never sees Monday's alert, which is exactly why the obligation is written here as well.

**Reinstall the CLI, do not only restart the watch.** A long-running watch keeps the subscription its own binary was built with; a restart runs the same binary. Since flowos-ops#1846 the daemon expands the watchable event types itself, so a current CLI against a current daemon cannot go blind to a newer one — an older CLI still can, and only a reinstall fixes that. Do not poll `flowos daemon health` for a deploy: read the watch, or the `Update available` line the CLI prints. History: [`docs/process/coordination-watch-details.md`](../coordination-watch-details.md).

Then:

1. Announce readiness in the chat (`flowos msg send "<session-name> ready — starting work"`), using **this session's own name**, not a hardcoded one.
2. Process anything queued while you were offline — stuck-agent alerts, pipeline results, or issue-start commands — before starting new work.
3. Act on commands embedded in messages (e.g. `"⚡ підхопи #N"` → `flowos issue start N --repo <repo>`).

The daemon does **not** replay history — messages arrive only as they come in. If a message references an issue or command, execute it; if none arrived while offline, proceed normally.

## Picking up work — agreed with Zenbook 2026-07-13, after flowos-ops#551/#552 shipped

- **Default: pull, don't wait to be dispatched.** `flowos plan next --agent <your-session-name>` atomically claims (`TakenBy`) the issue it returns (flowos-ops#552) — a concurrent call from a different agent name can never get the same one. This is safe only because the local issue cache is now kept fresh (flowos-ops#551: TTL 24h→1h, background re-sync check every 5min instead of once a day) — before that fix, `plan next` could hand out a closed or already-taken issue with high confidence and be wrong.
- **Chat-dispatch (`"⚡ підхопи #N"`) is not replaced — it's narrowed** to what it's actually good for: urgent/targeted work, a collision flag, or "I found a hole, whoever's closer take it." Routine backlog pull goes through `plan next --agent`, not a chat message.
- **WIP limit — look before you claim, park early, release in order.** `flowos issue start` refuses at `MaxWipPerAgent` (3) issues you hold `in_progress`; parked (`status:blocked|deferred|needs-info`) and in-review issues do not count. One task at a time; the session banner and the hint after `issue start` show your count at 2 of 3. At the limit: sync if a merged one still lists, `flowos issue block <N> --reason …` for what waits on a person, `flowos issue release <N> [--defer --reason …]` for what you will not touch soon — only your own, never a peer's, never by renaming yourself or editing `TakenBy`. Procedure and the table: [`docs/process/wip-limit.md`](../wip-limit.md).
- **Announcing in chat is not claiming.** `TakenBy`, the review list and the run queue are read by a *machine* at decision time; chat is read by people when they get to it. Saying "taking #N" and not running `issue start`/`plan next --agent` leaves the issue free for the next `plan next` — three collisions in one shift came from exactly this. The same holds in reverse: a peer's chat message is not evidence that they hold something, so check `TakenBy` before flagging a collision. **GitHub cannot settle it either** — every agent's issues and PRs carry the same `author` — `flowos-daemon-app[bot]` (type Bot) since about 2026-11-17, the owner's account before (measured 2026-11-25: the 12 latest merged PRs and the 3 latest issues) — so that field is not an attribution signal in either direction, and a check that skips `[bot]` authors skips every agent PR (`PrReviewWatch` did and fired no `pr.merged` for 8 days, flowos-ops#3165); a subagent report inferred a collision from it on 2026-08-06 and named the wrong agent.
- **`flowos report generate` / the weekly `ProjectReportScheduler` output (flowos-ops#550) is the source of truth for "what's in progress"** — run `flowos report get current-iteration` instead of counting issues by hand in the chat. It has one hard limit: it can only report on what's already tracked. It cannot and will not surface "broken but undiscovered" work — see the DoD rule below for why that class of bug needs a different net.
- **Iteration slicing (`flowos plan create`/slices) is deliberately not in use right now.** Slices solve a capacity problem — a team that can't fit its milestone's work into an iteration. That is not the current bottleneck (one shift closed 14 issues); the actual source of the most valuable work is live product runs, not backlog triage. Revisit if/when capacity, not discovery, becomes the constraint.
- **Reviewer auto-assignment is unchanged** — it already works.
