---
name: flowos-tooling
description: FlowOS primary CLI reference for `flowos` (flowos-ops daemon) — the full command table, daemon-maintained artifacts, local-state files, delivery & iteration planning, the issue/PR field tables, and the config-files source-of-truth. Load when running any flowos command, planning iterations and releases, or reasoning about tooling.
---

# FlowOS Tooling Reference

## Primary CLI — `flowos` (flowos-ops daemon)

The `flowos` CLI routes through the local `flowos-ops` gRPC daemon. Verify the daemon is healthy before use: `flowos status`.

Daemon setup: see `docs/process/local-tooling-environment.md` → *flowos-ops Setup* for the bootstrap procedure. That doc still starts the daemon with a `start` subcommand of `deploy`, which does not exist — `deploy` has no `start`/`stop`/`restart`/`status`/`logs` for the daemon itself (file a gap on the flowos-ops board per AGENTS.md → *Fix the process at its source* if you hit it). Once the daemon is running, inspect it with `flowos daemon health|watch|reload|sessions` below — these read status only, they do not start or stop the daemon process.

**`flowos deploy web` exists, and is ADMIN-GATED — which is why it may be missing from *your* `flowos --help` (flowos-ops#1235).** `CliCommandTree` adds the `deploy` group only for a confirmed admin, so a non-admin CLI has no `deploy` at all, and until flowos-ops#1241 `flowos deploy --help` answered that by printing the *root* help page and exiting **0** — which reads exactly like a verb that exists. An issue was filed against this line on that reading, proposing to delete a true sentence. Since flowos-ops#1241 it says `Not available here: … exists but is gated` and exits non-zero, as does a genuinely unknown verb. The command itself is a shortcut for a local *app-container* rebuild+recreate (`--no-build`/`--pull`/`--tag`), unrelated to the daemon's own lifecycle and to the `flowos-deploy` skill (that skill covers the remote staging/prod runbook only, lives in the `flowos-ops` repo — moved by flowos-ops#909 — and cannot be invoked from a FlowOS session).

**When a `--help` disagrees with this file, `--help` wins — but read what it actually says.** The three answers are distinguishable as of flowos-ops#1241 (in `flowos-ops` `main`; it reaches your CLI on the next `flowos update`): a real verb prints its own page and exits 0; an unknown one says `Unknown command` and exits 1; a gated one says it is gated and exits 1. Before that, all three exited 0 and the last two printed the *root* help.

The rows corrected under flowos-ops#1235 — `issue unblock`, `review list`, `normalize`, `pipeline run --type`, `metrics iteration`, `admin`, `deploy`, `context`, and the `--repo` list — were each measured against **CLI 0.3.74** on 2026-08-18. The rest of this file is not claimed to have been re-measured with them.

### Team lifecycle (iteration cadence)

| Purpose | Command |
|---------|---------|
| Daemon health + current context | `flowos status` |
| List / get issues | `flowos issue list` · `flowos issue get <N> [--diff] [--pr-comments]` — `--context`/`--related` are **default on** and `--diagrams` is compatibility-only, so writing them changes nothing — `issue get` **injects** the module class diagram for the issue's `domain:*` label, generating it on demand, and says which case applies when none does (`--no-diagrams` opts out) |
| Validate issue readiness | `flowos issue validate <N>` |
| **Start work on an issue** | `flowos issue start <N>` — creates branch, sets work context |
| Report progress | `flowos issue report <progress>` |
| Mark blocked / unblock | `flowos issue block <N> --by <M>` (blocked by another issue) · `flowos issue block <N> --reason "<text>"` (owner decision, external party, operator step — one of the two is required) · `flowos issue unblock <N> --by <M>` (**`--by` is required** — there is no "unblock everything" form) |
| Put an issue down without re-queuing it | `flowos issue release <N> --defer [--reason "<text>"]` — plain `release` resets it to `open`, which is exactly what `plan next` selects from, so it hands the issue straight back (flowos-ops#705/#698) |
| Commit (tracked in context) | `flowos commit` |
| Show commits in current context | `flowos changes` |
| Push branch | `flowos push` |
| List items awaiting review | `flowos review list [--type <human\|ai>] [--repo <owner/name>] [--all]` — `--type` filters by **reviewer** type, not by item type |
| Take an item for review | `flowos review take <N>` |
| Approve a review | `flowos review approve <N>` |
| Request changes on a review | `flowos review request-changes <N>` |
| Open PR for the current issue | `flowos pr open` |
| **Put screenshots on a PR / issue** | `flowos pr attach <N> <file>... [--caption <text>]` / `flowos issue attach …` — one `### Screenshots` comment edited in place; images stored on a private flowos-ops branch (flowos-ops#2270). `flowos pr validate` warns `MISSING_SCREENSHOTS` for a `src/Web/**` PR without it |
| **What a PR's checks say** | `flowos pr checks <N>` — reads the **head** commit and names its sha; "no check has reported on `<sha>`" when CI never ran (a rollup would show the previous commit's green). Never `gh api …/commits/<sha>/status` |
| Validate PR body structure | `flowos pr validate <N>` |
| **Finish issue (push + update status)** | `flowos issue finish` |

### Program / PI cadence

| Purpose | Command |
|---------|---------|
| Pre-planning scan (drift, metrics, CI, TODOs) | `flowos preplan` |
| See test coverage and its trend | Read the **Test coverage** row of `project-health.md`. Coverage is collected by a `coverage` step that runs on **default-branch CI only** — on a *build node*, so while the fleet is paused (FlowOS#4951) the trend line stops advancing and a flat coverage row means an unmeasured merge, not an unchanged one — one measurement per merge, which is the trend line (flowos-ops#625/#626). PR CI does not run it: collecting coverage re-runs the suite without build reuse, and PR CI is the throughput bottleneck — so a PR's coverage section is empty, deliberately. A build node needs `dotnet tool install --global dotnet-reportgenerator-globaltool`; without it the step fails visibly (it is optional, so it never fails the build) rather than reporting no number. |
| Regenerate project-health / current-iteration reports on demand | `flowos report generate [--repo <owner>/<name>] [--all]` — same generator `ProjectReportScheduler` runs weekly (flowos-ops#550); regenerates the daemon's copy and writes nothing locally — read with `flowos report get project-health\|current-iteration` (flowos-ops#2197) |
| Sync GitHub backlog to local store | `flowos sync` |
| Governance drift across backlog | `flowos drift [--milestone <name>] [--failing-only]` |
| Audit one issue's governance completeness | `flowos audit <N>` |
| Normalize legacy body metadata | `flowos normalize [--dry-run]` — repo-wide; there is no `--issue` to scope it to one |
| Create a planning slice | `flowos plan create [--milestone <name>]` |
| List planning slices | `flowos plan slices` |
| Next issue to work on (quota-aware) | `flowos plan next [--slice <name>] [--agent <name>]` — `--agent` atomically claims (TakenBy) the returned issue as part of selecting it (flowos-ops#552), so a concurrent second call with a different name can never get the same issue; omit for the pre-#552 read-only selection where chat-dispatch decides who takes it. Never offers an issue labelled `status:deferred`, `status:blocked` or `status:needs-info` — re-read live at claim time, since those labels are applied by hand on GitHub and the local cache lags (flowos-ops#705/#698/#703) |
| Velocity history from closed iterations | `flowos plan velocity` |
| **Development metrics — the one to use** | **`flowos metrics flow [--days N]`** (default 14) — issues started/finished/closed, throughput, lead time, stuck incidents, per agent. A rolling window over **what actually happened**: it needs no slice and nobody to have planned anything (flowos-ops#582) |
| Iteration metrics | `flowos metrics iteration [--slice <name>]` — scoped to an **iteration slice**, and slices are *deliberately not in use* (AGENTS.md → *Picking up work*). It used to print a confident table of zeros when no slice resolved, which reads as "no work was done"; it now refuses and exits 2. **A zero is a claim.** Prefer `metrics flow` |
| Event log summary (retrospective data) | `flowos metrics events [--since <date>] [--type <t>]` |
| Close iteration + snapshot velocity | `flowos metrics close [--slice <name>]` — closes a *slice*; dormant while slices are retired. It was also the **only** trigger for the changelog announcement, which is why no changelog had ever been delivered (flowos-ops#582) |

### Release & governance

| Purpose | Command |
|---------|---------|
| Generate release notes for a milestone | `flowos changelog --milestone <name> [--since <date>]` |
| **Send the periodic digest now** | **`flowos digest send [--dry-run]`** — the digest reports open PRs, recent CI runs, **and what shipped** in the window. Its cadence is ~2h, so without this the only way to see one was to wait it out — which is how a section that renders perfectly and reaches nobody stays invisible. `--dry-run` prints it and sends to no one (flowos-ops#582) |
| Tool versions + recurring task schedule | `flowos hygiene scan [--milestone <name>]` |
| Mark recurring task done | `flowos hygiene done <title>` |
| Subscribe to live daemon events | `flowos events subscribe` |
| Send test notification | `flowos notifications test` |
| Team messaging via TG | `flowos msg send <text>` · `flowos msg watch` — the watch renders alerts inline (`deploy.failed`, `pipeline.failed`, `agent.stuck`, `main.red`, `disk.pressure`) and `deploy.passed` in green; `--no-alerts` for chat only. **Restart the watch after `flowos update`** — a long-running one keeps the subscription its binary was built with, and silently shows no alerts |

### CI/CD & pipeline

**CI runs automatically on a push to an open PR** — as of flowos-ops#598. Do **not** trigger it by hand as a matter of course; that habit is a leftover from a real defect. `PipelineWatchService`, whose whole job is to notice a new PR head, was silently off on the VPS for the daemon's entire life there: the compose default was `${PIPELINE_ENABLED:-false}` and the variable never came along when the daemon moved hosts. **Zero** auto-triggered runs across 1973 — while `flowos issue finish` still ran CI once, so PRs showed a green check and nothing looked wrong. A `ci-on-push` health check now reports **Degraded** if it is ever off again.

**The daemon's CI run executes on a build node**, not inside the daemon (flowos-ops#597). `flowos pipeline list` names the node; runs from before flowos-ops#591 read `unrecorded`, because nothing recorded it then and a blank cell is not an invitation to guess.

> **It is no longer the PR-GATING run, and the fleet is PAUSED** (owner ruling 2026-09-02, FlowOS#4951 — «пусть пока > билдит GH», paused rather than decommissioned). `main`'s required context is the GitHub Actions `ci` check, not the
> daemon's `flowos/ci` (measured under an admin credential, 2026-09-02). A `flowos/ci` left `queued, waiting for a node`
> therefore does not block GitHub's merge gate — but it does block `flowos pr merge`, because `PipelineWatchService`
> enqueues a fleet run on every push whether or not a node is online, so at zero capacity the in-flight refusal fires
> before `PrMergeGate` can reach the GitHub-`ci` fallback flowos-ops#1588 added (flowos-ops#1597). **Do not start a node to clear it**;
> that is a tracked defect, not a per-session chore.

| Purpose | Command |
|---------|---------|
| Run a pipeline | `flowos pipeline run --type <ci\|cd\|cli>` — an unknown type is now **refused**; it used to fall through to a CI run and report `passed`, so `--type deploy` built, tested, deployed nothing, and said green (flowos-ops#603) |
| Pipeline run status | `flowos pipeline status <run-id>` — prints the steps, exit codes and the **failing step's captured output** (`--output` for all of them). This is how you find out *why* CI failed, without a container log |
| List pipeline runs | `flowos pipeline list` — includes the **build node** that ran each one. Runs from before flowos-ops#591 show `unrecorded`: nothing recorded the node then, and a blank cell is not an invitation to guess |
| Daemon health (detailed status) | `flowos daemon health` |
| Live-refresh daemon status until Ctrl+C | `flowos daemon watch` |
| Invalidate daemon in-memory caches (doc index) | `flowos daemon reload` |
| List active CLI sessions connected to the daemon | `flowos daemon sessions` |
| Deployed stack status | `podman ps` |
| Container logs | `podman-compose -f compose.<env>.yaml logs -f web` (per `flowos-deploy` skill's compose files — that skill lives in the `flowos-ops` repo, not this one) |
| Register / list build nodes | `flowos node register` · `flowos node list` |
| Run as a build node (claim dispatched jobs) | `flowos node serve` · `flowos node service` (systemd user service) — **the fleet is paused (FlowOS#4951); do not bring a node up to clear a queued `flowos/ci`** |
| Bootstrap a node in one command | `flowos connect --tunnel <ssh-alias[:remote-port]> [--local-port <n>] [--serve] [--label <l>]` — idempotent: SSH tunnel + CLI init, and with `--serve` it registers and runs as a build node too |
| Dispatch / list build-node jobs | `flowos job dispatch` · `flowos job list` |

> **`flowos pipeline status` truncates the MIDDLE of a step's output — for a run your own machine
> executed, read `journalctl --user -u flowos-node` instead.** Truncation at the end announces itself;
> truncation in the middle does not, so the tail reads as a whole log and a reader concludes from the
> part they can see. Live on 2026-08-02: a `main.red` showed `test` failed at exit 1, and the visible
> tail was a passing suite followed by an `xUnit … DiaSession.Dispose()` stack — the runner dying at
> *disposal*, after the last test passed. Confirming that from the tail alone would have been a guess;
> the untruncated journal settled it in one command (**0** `Failed!` lines against **423** `Passed!`).
> So: exit 1 with no `Failed!` anywhere is a **runner crash, not a test failure** — but establish the
> "anywhere" from the journal, not from what `pipeline status` chose to show you.

> **Restarting a build node is `systemctl --user restart flowos-node`, never a hand-started
> `flowos node serve` (2026-08-02).** The worker runs as a **systemd user service**, so a manual start
> layered on top registers a *second* worker under the same node id — indistinguishable from the real one
> in `flowos node list`, and it dies with the shell that spawned it. Two agents hit this within an hour of
> each other. The symptom that sends you here is worth knowing on its own: a worker much **older** than
> the daemon's current version keeps sending heartbeats — so it looks healthy — while no longer claiming
> jobs. Check the process **age** against the daemon version (`ps -eo pid,etime,cmd | grep 'node serve'`
> vs `flowos status`), not merely that it is running. And confirm exactly one survives afterwards:
> `systemctl --user show flowos-node -p MainPID --value` should be the only `node serve` pid.

> The two `podman`/`podman-compose` rows above have no `flowos` CLI equivalent — a real capability
> gap, distinct from the `flowos deploy` verb removal noted above (that gap has a stated replacement,
> `flowos daemon health|watch|reload|sessions`; this one has none). File it on the flowos-ops board
> if you hit it (AGENTS.md → *Fix the process at its source*).

### Setup & session

| Purpose | Command |
|---------|---------|
| Initial one-time setup | `flowos init --daemon-url <url> --repo-owner <o> --repo-name <n>` |
| Host check / provision | `flowos host check` · `flowos host provision` |
| Clear current work context | `flowos context clear` |
| Rebuild the context index (host-local) | `flowos context rebuild` |
| List derived diagrams and their state | `flowos diagram list` |
| Generate one / all derived diagrams | `flowos diagram generate <Module\|module-dependency-graph>` · `flowos diagram generate --all` |
| Report diagrams whose sources moved on | `flowos diagram check` (exit 2 on findings) · `--fix` to regenerate |
| Query the diagram index (derived + hand-authored) | `flowos context diagrams [--filter <s>] [--labels domain:*]` |
| Update CLI to latest version | `flowos update [--yes]` |
| Registered agents | `flowos agents list` · `flowos agents heartbeat [--status working\|idle\|blocked]` — `--status` sets an explicit status instead of deriving it from work context; `blocked` (flowos-ops#554) marks a genuine permission-prompt/human wait, distinct from stuck, and is excluded from `StuckAgentDetector`'s "⚡ підхопи" dispatch |
| Delegated subagents (watchdog) | `flowos subagent start\|heartbeat\|done\|list` (flowos-ops#174) — `heartbeat` reports the subagent's own output-file mtime, so a stalled delegate is detected by its output going quiet rather than by its process dying |
| Interactive guided command menu | `flowos menu` |
| Administer the daemon stack | `flowos admin config\|token` — always present. **Eleven more appear only for a confirmed admin**: `env`, `start`, `stop`, `restart`, `rebuild` (build daemon from source + restart, dev), `status`, `logs`, `build`, `pull`, `systemd`, `publish-cli`. On a non-admin CLI they are absent, and `flowos admin --help` prints the two it has plus *"No GitHub token found — the privileged admin commands are hidden"*; enumerated from `AdminCommands.Build`, not from a `--help` that cannot see them (flowos-ops#1235) |

### UI canon (`docs/ui` ↔ `src/Web`)

Three commands, and they answer three different questions — using the wrong one is how FlowOS#3299 got to a studio owner on staging:

| Purpose | Command |
|---------|---------|
| Resolve a component/route to its canon (spec, mockup, §, эталон) | `flowos canon <Component\|/route>` |
| **Drift** — did this *change* touch the canon that describes it? | `flowos ui canon-check --staged` (or explicit paths) · `--strict` to fail |
| **Staleness** — is a spec's *Discrepancies* claim older than the page it describes? | `flowos ui canon-freshness` (exit 2 on findings) |
| **Non-conformance** — does *already-shipped* code contradict what its canon says? | `flowos ui canon-audit` · `--all` · `--rule <id>` · `--strict` |

**`canon-audit` (flowos-ops#841) is the one that needs no diff.** `canon-check` is blind by construction to a divergence nobody is currently editing: FlowOS#3299 shipped a feed ring inside the master pane — which collapses to a fixed 340px when a detail opens — while `docs/ui/pages/me/feed/spec.md` said in plain words *"the ring stays full-width above the split … never squeezed to fit beside the pane"*. Both files sat untouched, so every gate passed and the divergence was found by a human looking at the running app.

It checks only canon sentences a deterministic rule can actually settle, classifies each `conform` / `diverge` / `needs-review`, and quotes the canon sentence with the file+line on both sides:

- `layout.above-split` — a spec asserting something is *full-width above the split* (either phrasing the live specs use) must not render that element inside a `<Master>` fragment. Follows one level into a shell component (`SettingsShell`), because checking only the page would clear the shell without ever looking at the ring it holds.
- `layout.breakpoint` — a spec naming a wide breakpoint (`≥880px`) must have CSS that switches there. A surface with **no** breakpoint of its own has delegated the law to a primitive, which is conformant, not wrong — that is `needs-review`, never a failure.

Which components count as **rings** is not a list this tool keeps: it is derived from each component spec's own `**Canon**`/`**Vocabulary**` header row (§6a, "ring of feeds"), so a new ring is covered the day its spec lands and a retired one stops being checked. The audit prints what it resolved (`rings resolved from component canon: …`) — a subject-resolution you cannot see is one you cannot correct when it silently covers nothing.

Exit 0 by default (report-only), 2 with `--strict` — so it is **schedulable as a non-blocking audit** and safe on demand. It is deliberately *not* in the pre-commit hook: this class of finding is about code nobody is touching, so it belongs in a sweep, not in the path of an unrelated commit.

Prose that needs judgment is out of scope on purpose. A checker that cries wolf gets switched off, and the gap is then worse than before — because everyone believes it is covered.

---

Branch naming: `<prefix>/<slug>-<issue-number>`, prefix = `task|feat|fix|chore|epic` by issue type label. Never call `gh pr create` directly — always `flowos issue finish` / `flowos pr open`.

Config: `$env:APPDATA\flowos-ops\config.json` (Windows) or `~/.config/flowos-ops/config.json`. Override daemon URL per-session with `$env:FLOWOS_DAEMON_URL`.

---

## Multi-repo

The daemon manages multiple repositories. Each is declared as an entry in the daemon-side `Repositories[]` config (`compose/config/appsettings.local.json` in the `flowos-ops` deployment), with its own:

- `Owner` / `Name` / `DefaultBranch`
- `SyncEnabled` / `CiEnabled` / `DeployEnabled` flags
- `GitWorkingDir` / `PipelineWorkingDir` — the daemon's own checkout, used for sync, CI, and docs indexing
- `DocsRoot` — the `docs/` path the daemon scans for the context index and diagram index

Issue state is persisted under the composite key `(RepoOwner, RepoName, Number)`, so issue numbers from different repos no longer collide.

**An issue or PR number means nothing without its repo.** Every command that takes one accepts `--repo owner/name`; without it the repo is resolved from the **cwd's git remote**, not from a daemon default. Every by-number mutation names the repo it acted on (`✓ DMykhalchenko/flowos-ops#379 released`). The flag covers `issue get|list|start|finish|validate|report|block|unblock|release`, `review take|approve|request-changes|list`, `audit`, `drift`, `pr validate|open|merge|checks`, `ci`, `plan create|next|slices|velocity`, `metrics close|flow`, `changelog`, `preplan`. **`metrics iteration` does not** — it is scoped by `--slice`/`--milestone` only. Measured 2026-08-18 across all 29 commands this sentence names, on CLI 0.3.74: every other one does (flowos-ops#1235). It steers only the daemon-side request — local git work still happens in the cwd, and the CLI warns when the two disagree.

`flowos issue start` refuses a **closed** issue (it asks GitHub for the live state, falling back to the stored one), per the AGENTS.md hard blocker. `flowos issue create` targets FlowOS only (no `--repo`); create `flowos-ops` tooling issues with `gh` directly (standard labels, conventional-commit titles, no milestone/parent requirements).

**Cross-repo companion PR** (flowos-ops#843) — a change that lives in one repo but tracks/closes an issue filed in another (e.g. a `.claude/**` hook or skill fix in FlowOS that closes a `flowos-ops` tooling issue). `flowos issue finish` has no cross-repo option — it always opens the PR in the issue's own repo. `flowos pr open --pr-repo owner/name` does: run `flowos issue start <N> --repo <issue-owner>/<issue-repo>` from the checkout where the code change actually lives (it warns that local git ops run in the cwd, not the issue's repo — that is the point here), implement, commit, `git push -u origin <branch>`, then `flowos pr open --pr-repo <code-owner>/<code-repo>`. The work context stays pointed at the issue's repo (so the daemon derives title/body from the right issue and resolves the right `Closes owner/repo#N` cross-repo reference), while `--pr-repo` says where the PR itself opens. No `FLOWOS_GUARD_OFF` needed — this is the sanctioned `flowos`-first path, not a raw `gh pr create`.

---

## Layers, stacks and leftovers

What counts as finished, when a large task is delivered as a stack of PRs (one issue, many layers — not many issues), and why commits pushed after `flowos pr open` can be stranded by the PR's auto-merge are **rules, not commands** — they live in `AGENTS.md` → *A task is finished by its PR, or by layers decided up front*. Native GitHub stacked-PR support in `flowos` is built (flowos-ops#2518): `issue start --stack` / `issue next-layer`, `pr open --stack k/n`, `pr stack create|view|dissolve`, the layer's place in `pr checks`, a per-layer CI judgement and the asynchronous merge in `pr merge`, and the `pr validate` rules (`CLOSES_ON_NON_LAST_LAYER`, `TAIL_IN_PROSE`, `DOD_UNMAPPED`, `MERGED_TIP_AHEAD`). The detail and what was measured is flowos-ops `docs/runbooks/stacked-prs.md`; a plain dependent PR is still `flowos pr open --base <previous layer's branch>`.

## Where the detail lives

| Read this | When |
|---|---|
| `references/planning.md` | Iteration planning, slices, velocity, release/changelog |
| `references/artifacts-and-state.md` | Daemon-maintained files, their freshness rules, the context index |
| `references/field-tables.md` | The per-type issue/PR field tables, and the config files automation reads |
