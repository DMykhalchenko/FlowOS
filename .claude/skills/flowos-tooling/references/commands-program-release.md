# flowos CLI reference — program cadence, release and governance

Moved **verbatim** out of `SKILL.md` → *Primary CLI* (FlowOS#10807): the skill had grown to 25.5 KB, past the ~5k-token budget Claude Code re-attaches after a compaction, so the tail of it was silently lost (`compact-skill-guard`, #4713). The headings below are unchanged; `--help` still wins over this file.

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
