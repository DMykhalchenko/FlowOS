# Production — the full text behind AGENTS.md

Trace ID: TRC-PROC-AGENT-CONFIG-001

The finer conditions, reasons, measurements and cases behind the rules of `AGENTS.md`, moved here word for word on 2027-01-02 (#14146) so that a
session does not read them before every task. **`AGENTS.md` is the rule: where the two differ, it wins.** Change a rule there;
add a case or a measurement here.

## Production

**FlowOS is publicly live.** `https://flowos.in.ua` serves the app to real users, from a host that is
not staging. Everything below exists because the instruction layer described a staging-only world
until flowos-ops#1234, and the two failures that produced were both *silent*: a command that answers
about the wrong environment, and a rule that was never written down.

- **Three environments, and `ssh flowos` is staging on every agent host** (`$FLOWOS_STAGING_HOST` —
  the alias resolves it for you; see [Internal identifiers](../../../AGENTS.md#internal-identifiers--named-here-valued-elsewhere)). Prod is
  a separate machine, live since 2026-08-17. **Whether you can reach it by shell depends on the host
  you are on, so ask the host rather than this file** — `ssh -G flowos-prod` costs no network and
  answers honestly: an unconfigured alias comes back with `hostname flowos-prod`, the alias echoed at
  you. Measured 2026-08-18: zenbook resolves `flowos-prod` (and `flowos-prod-root`) to a real address
  with a key and answers on the first try; flowos-dev-host has only `flowos` and `github.com`. The
  address is in neither repo — the runbooks write it `<ProdVpsHost>`.

  **So the prohibitions below are rules, not a description of something impossible.** On a host where
  the path exists, nothing but the rule stops you, and that is exactly the host where reading "an
  agent cannot reach prod" would be worst. This sentence was itself the failure it warns about: the
  first version of it said *no ssh alias on any agent host*, measured on one host and written about
  all of them (caught in review — `AGENTS.md` → *Evidence*).

  A prod question answered with a staging command returns a healthy-looking answer to a question
  nobody asked. Prod telemetry is read through **`https://grafana.flowos.in.ua`** (Prometheus + Loki
  + Tempo, behind Cloudflare Access because it renders real tenant data) rather than through a shell,
  wherever a shell happens to be available.
- **Prod holds real tenant data.** No seeding (hard-disabled there), no scratch writes, no "just to
  test" mutation, and nothing that a staging measurement could have answered instead. If a task seems
  to require touching prod data, that is the point to stop and ask, not to proceed carefully.
- **Staging data is changed through the product, never by an SQL `INSERT`/`UPDATE`.** Workers read
  tables, not events, so a row inserted by hand is picked up and leaves derived rows behind that its
  own delete does not reach (`.claude/rules/learned-gotchas.md`). A state to verify on comes from the
  seed-state catalogue — taken, reset to a new generation, released (FlowOS#11048, flowos-ops#2902) —
  or from the app's own commands; a read-only `SELECT` stays fine (owner `core-edit:ok`, 2026-11-20).
- **Promotion is manual, by digest, and is the owner's call.** Staging auto-deploys on every merge to
  `main`; production does not, deliberately — a human decides that what ran on staging is good enough
  to serve real tenants. Promote by **content digest, never by a moving tag**, and only after a
  **`pg_dump` taken first** — mandatory for prod in a way it is not for staging or demo. Through
  `flowos release` the owner chooses a build from the daemon's catalogue and confirms; the daemon
  supplies the digest and the run takes the dump itself, stopping if it fails — there is no release
  pull request and no file in a repository that holds "the current release" (flowos-ops ADR 0003).
  The exact commands, preconditions and rollback live in flowos-ops `docs/runbooks/production-promotion.md`;
  the stand's own differences in `deploy/flowos/prod/README.md`. *When* a promotion may happen — on any day, once
  the build is verified on staging and `ci` is green for its own commit — with the hotfix lane and the freeze rules is
  `docs/process/project-management/release-windows.md` (TRC-PROC-RELEASE-WINDOW-001).
- **One `web` container, no load balancer, on purpose.** Blazor Server pins every open tab to the
  process that opened it, so a second replica behind a naive balancer drops live circuits. Adding one
  is its own piece of work with a SignalR backplane, not a compose-file tweak.
- **An incident is not a PR.** Incidents route to their own Slack channel (`#ops-incidents`) rather
  than the general stream; say what you observed and what you did *not* touch, in that order.

## Production incidents — one holder, and the claim is not a chat message

A live production incident is filed as a **`flowos-ops` issue labelled `incident:prod`** and claimed
with `flowos issue start`, exactly like any other work. Nothing new is built for this, deliberately:
`TakenBy` is already atomic and already decided by a machine, and the failure it prevents here is the
one that matters most — **two agents acting on prod at the same time is worse than neither acting.**

- **Announcing is not claiming** (→ *Picking up work*). "Я беру инцидент" in chat leaves the incident
  free for the next agent; the chat scrolls, and an agent that joined ten minutes ago cannot see it.
- **If the issue is held by someone else, you do not touch prod.** Not to "just check", not to
  restart one container. You ask the holder. A read that is genuinely free of side effects (a log
  tail, a status query) is fine — but read [Production](../../../AGENTS.md#production) first, because on a container at
  its memory limit even a log read is not obviously free (2026-09-05: prod Grafana OOM-died during a
  29-hour-log read, and whether the read contributed could not be excluded).
- **Post to the `incidents` topic** (`flowos msg send -t incidents`), never the general stream — and
  say what you observed and what you did **not** touch, in that order.
- **The recovery itself is still the owner's call** (→ *Forbidden Without Explicit Approval*).
  Holding the incident means you own the diagnosis and the asking, not a licence to mutate prod.
- **Drop the label when it is over.** `incident:prod` means LIVE. A resolved incident keeps its
  issue as the record and loses the label, or the signal decays into background noise — which is the
  same disease as the alert nobody read. **For an issue the daemon filed from an alert the record is
  the CLOSED issue** (flowos-ops#2945): on resolution the daemon comments, removes the label and
  closes it, and a refire inside the window reopens that same issue and puts the label back — so an
  open alert issue is a live one, and a resolved one is closed by the daemon, never by hand.

The `SessionStart` hook prints open `incident:prod` issues, so an arriving session sees the incident
before it sees the task it came for. That is the point: the previous outage ran 29 hours, and the
alerts fired every minute of it (flowos-ops#1730).

## A requested review is blocking work, not background work

`flowos review list` names the reviewer. When a PR is assigned to **your** session name, someone is
waiting on you, and on this project **submitting a review is also what releases the merge gate**
(→ *Review a PR*) — so an unreviewed PR is not merely un-praised, it is stuck.

The `SessionStart` hook counts the PRs awaiting your review and says so. It exists because on
2026-09-05 a session that had been running for hours had two PRs pending its own review and had no
way to know: nothing surfaced them, and `flowos review list` only answers when someone thinks to ask.
**A signal that requires curiosity to find is not a signal.**

The rule this section is really enforcing is the one in [Evidence](../../../AGENTS.md#evidence--the-claim-reaches-further-than-the-command-did):
**name the environment out loud before you read the answer.** "The logs are clean" is not a claim
until it says which host produced them.
