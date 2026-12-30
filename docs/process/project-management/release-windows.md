# Release Windows

Trace ID: TRC-PROC-RELEASE-WINDOW-001

## Purpose

Give users and the owner a **predictable weekly rhythm** for when changes reach production, without
slowing the continuous flow that builds them — and without a planning ceremony to decide what ships.

This document is a **policy**, not a runbook. The commands that promote an image to production live in
flowos-ops `docs/runbooks/production-promotion.md`; the rules for *when* and *what* live here.

## What the window governs — and what it does not

**The window governs promotion to production. It does not touch how work is merged.**

The two must not be confused, because conflating them is how a cadence turns back into a ritual:

- **Merging to `main` stays continuous and pull-based** — unchanged from `planning-cadence.md`. Pull an
  issue, implement, verify against a live database, open a PR, merge on green. There is no weekly merge
  gate, no "code freeze for the sprint", nothing to synchronise at the point of merge.
- **Staging auto-deploys on every merge to `main`** (`MainBranchDeployService`, AGENTS.md → *Production*).
  Every merged change is live on staging within minutes, as it always has been.
- **Production is promoted on the window, manually, by digest** — this is the only thing the window adds.
  The owner promotes the staging build to production by content digest, after a `pg_dump`, exactly as
  AGENTS.md → *Production* already requires — the owner chooses the build and confirms; the daemon supplies
  the digest and the release run takes the dump (flowos-ops ADR 0003). The window decides *which day that button is pressed*, not
  *who presses it* (always the owner) or *how* (unchanged).

So the window is a **promotion cadence**, laid over an unchanged continuous-delivery flow. Users see
changes arrive on a schedule; engineering never waits for one.

## The weekly window

| | |
|---|---|
| **Promotion day/time** | **Thursday, 14:00 Europe/Kyiv** |
| **Cut-off** | **Thursday, 12:00 Europe/Kyiv** (two hours before promotion) |
| **"In the window"** | merged to `main` **and** verified on staging **before the cut-off** |

*Why Thursday 14:00 (owner decision, 2026-10-04):* a mid-week promotion leaves **Friday as a staffed buffer
day** to catch and fix fallout while people are still at their desks. It avoids a Monday promotion (which
would carry the weekend's unreviewed backlog) and the classic Friday-afternoon promote-then-leave.

### What "verified on staging" means

Not "it deployed to staging." **Verified** means the change's actual behaviour was exercised against the
live staging database — a real click, a real API call — per the Definition of Done
(`definition-of-done.md`: the live-database-run requirement). A change that merged but whose behaviour
nobody confirmed on staging is **not in the window**,
however green its build. *A screenshot shows a key that exists; it never shows a key that works.*

### The window takes whatever is ready — there is no inclusion meeting

The set promoted on Thursday is defined **mechanically**: everything merged to `main` and staging-verified
before Thursday 12:00. Nobody convenes to decide "what goes in this week's release." A feature that is
staging-verified by the cut-off is in; one that is not waits for next Thursday. This is deliberate — see
*Backlog formation* below — and it is why the window is a cadence and not a ceremony: the cut-off and the
staging-verified state **are** the decision.

### A change that is not ready does not hold the window

A half-built feature must never block the week's promotion. Unfinished work ships to `main` and to staging
**behind a feature flag, turned off** (policy: `../feature-flags.md`; mechanism: `docs/architecture/feature-flags.md`) — so the code
can be present and promoted while the behaviour stays dark until it is complete and verified. An incomplete
feature is therefore never a reason to delay, skip, or scramble a window.

### The promotion path — one path, per window

When the window opens, promotion to production follows **one documented path, end to end**, in this order.
The steps are policy; the exact commands, preconditions and rollback live in the flowos-ops runbook
`docs/runbooks/production-promotion.md` (flowos-ops#2250), and **none of its guarantees changes** for the
window — the window decides only *which day* the path runs.

1. **Staging soak** — the candidate has run on staging long enough to trust, and its behaviour was
   verified there (above). Work that misses the Thursday 12:00 cut-off waits for next Thursday.
2. **Owner go** — the owner decides this staging image is good enough for real tenants. Promotion is and
   stays **the owner's call** (AGENTS.md → *Production*, *Forbidden Without Explicit Approval*); the window
   is a cadence for that decision, not a replacement for it.
3. **`pg_dump` first** — a fresh production backup is taken before anything is touched. Mandatory for prod.
   The release run takes it and stops the release if it fails; nobody takes one beforehand and reports it.
4. **Promote by digest** — by the pinned content digest, **never a moving tag**, so the artifact promoted
   is exactly the one verified on staging. The digest comes from the daemon's builds catalogue for the
   build the owner chose, and the run verifies the image it started; it is not typed or recorded in a PR.
5. **Post-deploy check** — confirm production is serving the promoted digest and is healthy.
6. **Rollback if needed** — to the previously recorded digest, per the runbook.

The two load-bearing guarantees — **promote by digest, not tag** and **`pg_dump` first** — are not window
conveniences that may be skipped to make a cut-off; they hold on every promotion, window or hotfix.

## The native shell next to the window (net11 3.11, #11876)

The window promotes **the server image, by digest**. The native shell (`src/App`, ADR-0032, the Android app of the net11 milestone) is **not in that image and not in the window**: it is outside `FlowOS.sln`, and no Dockerfile or compose file names `src/App` (checked 2026-12-22). What follows from that:

- **A shell build never rides the window.** There is no digest to promote and no staging run that verifies it: staging verifies the *server* behaviour the shell calls. `.github/workflows/android.yml` builds the Android app when a change touches it, once a week and by hand (В6 of `docs/planning/milestone-net11-blazor-hybrid.md`, owner 2026-12-30), signed with a throwaway debug key: that build is a canary, never a release. A run by hand on `main` with `store` on makes the bundle for Google Play; the owner uploads it (`docs/product/store/google-play/release.md`, #13846). No shell build is released to anyone until a store account and a signing key exist (В5).
- **The server is promoted weekly and an installed shell stays as it was for weeks** (a store review, a person who does not update). So the API the shell reads (`/api/me/*`, ADR-0032) changes **additively only**: a field or an endpoint the shell reads is removed or changed incompatibly only after the shell that read it is no longer installed, and that is read in the store console, which does not exist before В5. A change that cannot be additive is a new path beside the old one, promoted in one window and the old one removed in a later window.
- **Unfinished shell behaviour is dark, like any other.** The shell has no configuration to read a release flag from, so its gate (`ShellReleaseFlagGate`) answers *off* for every flag: the library's pages that check a flag (landing, partners, developer) show their off state in the app. Server behaviour the shell calls that is not ready is gated on the server, by the flag, and answers 404 while off (`feature-flags.md`); the owner's word turns it on there, and the shell needs no release for that. A flag that must be *on* in the shell needs the server to say so, which is its own change (an endpoint of the first-party API) and is not assumed here.
- **A hotfix reaches the shell through the server.** A server hotfix serves every installed shell at once; a shell fix waits for a store review, so a server-side mitigation is preferred for anything urgent, and a hotfix never depends on a flag (*The hotfix lane*).

## The hotfix lane

A fix that cannot wait for Thursday ships **outside** the window, on its own.

**Criteria — a change qualifies for the hotfix lane when it is any of:**

- a **production** defect at `priority:P0` or `priority:P1` / `severity:S1`–`S2` (AGENTS.md classifies a
  reproducible wrong-behaviour-today change as `type:bug`; see `label-taxonomy.md`);
- a **security** or **tenant-isolation** fix (`risk:security`, `risk:tenant-isolation`);
- a **data-integrity** fix — data is being lost, corrupted, or wrongly exposed;
- a live **production incident** remedy (an incident is held as a `flowos-ops` issue labelled
  `incident:prod`, AGENTS.md → *Production incidents*).

A planned hardening change with no wrong behaviour in production today is **not** a hotfix — it is ordinary
`type:task` work and rides the next window.

**Who decides:** the **owner**. Production promotion is always the owner's call (AGENTS.md → *Forbidden
Without Explicit Approval*, *Production*), and the hotfix lane is still a production promotion — the only
thing that changes is that it does not wait for Thursday.

**How it ships:** identically to a window promotion — manual, by digest, after a `pg_dump`. The lane is a
*timing* exception, never a *process* exception. It does not skip staging verification, the dump, or the
by-digest promote. If an incident is so severe that even those steps are in question, that is an incident
decision (`#ops-incidents`), not a release-policy one.

## After a promotion — the public materials about the product

Help articles ship with the product (`definition-of-done.md`, the help-article item). Public materials about the
product do not: they live in the private marketing repository and go stale silently. So **after every promotion,
window or hotfix, what changed is compared with what those materials show**. The procedure and its report live
with the materials (`process/release.md` there), not here.

It runs the other way too. A main user path that fails while such a material is being made is an ordinary
`type:bug` here, with `priority:P1` and the label `marketing-blocker`
([label-taxonomy.md](label-taxonomy.md) → *Cross-cutting*). The material waits until the fix is on production and
the path has been walked again — a closed issue alone does not release it.

## Freeze rules

A **freeze** suspends window promotions for a stated period. During a freeze, **only hotfix-lane changes
reach production**; everything else accumulates on staging and promotes when the freeze lifts.

Declare a freeze when:

- the owner is away and cannot run a promotion or respond to fallout;
- `main` or staging is known-unstable and the cause is not yet fixed;
- a large or risky migration is mid-flight and a half-applied state must not reach production;
- a known high-traffic or high-stakes period (a launch, a public event) where a routine change is not
  worth the risk.

**Who declares and lifts a freeze:** the **owner**. A freeze is announced in the team chat
(`flowos msg send`) and, while active, stated at the top of the current-iteration context so an arriving
agent sees it. A freeze is **not** a merge freeze: work continues to merge and deploy to staging as normal
— it only holds the production promotion.

Merging during a freeze still requires unfinished work to sit behind an off feature flag, exactly as
outside one — the freeze is about promotion timing, not about what may land on `main`.

## Bug-vs-feature prioritization within a window

When the window cannot take everything that is ready — or when deciding what to verify first before the
cut-off — order is:

1. **Hotfix-lane changes** already shipped (they are in production before the window by definition).
2. **Bugs** — `type:bug`, worst `severity`/`priority` first. A user-visible defect that is fixed and
   staging-verified should not wait a week behind a feature.
3. **Features and tasks** — `type:feature` / `type:task`, by `priority`.

The rule in one line: **a verified fix outranks an unverified feature.** If a feature is not staging-verified
by the cut-off, it does not scramble for inclusion — it waits for next Thursday, dark behind its flag if
partly built. Nothing is ever rushed through verification to make a window; an unverified change is not in
the window, full stop.

## Backlog formation against windows

The backlog is **not** organised into per-window batches, and no one plans "the contents of next week's
release." That would reintroduce the exact ceremony `planning-cadence.md` removed — a batch nobody is
obliged to assemble will sit stale, and a batch someone is obliged to assemble is a ritual.

Instead:

- Work is **pulled continuously** (`flowos plan next --agent <session-name>`), prioritised by
  `priority`/`severity`, independent of any window.
- The window's contents are the **emergent** set of what happens to be merged-and-verified at the cut-off.
  The cadence lives in the *promotion*, not in the *planning*.
- The only backlog-shaping obligation the window creates is the **flag discipline** above: anything that
  might be mid-flight at a cut-off must be flag-gated, so the window is never forced to choose between
  promoting broken behaviour and slipping.

This keeps one source of truth for "what is in progress" — the weekly report
(`flowos report get current-iteration`) — rather than a parallel per-window plan that
would drift from it.

## Current automation state — honest note

The policy above is the target state. Its **cadence must eventually be carried by a scheduler, not by a
human remembering it is Thursday** — the principle `planning-cadence.md` states plainly: *anything that
must happen on a cadence has a scheduler, not a ritual; if it needs a human to remember it, assume it will
not happen.*

That scheduling and the simplified one-command promotion are **not built yet** — they are the sibling tasks
this one blocks:

- **#6967** — simplified promotion process for the weekly window (the one-command, by-digest, dump-first
  promote).
- **#6968** — instruction-layer and hook updates (surfacing an open window and what is ready, in the team
  chat / session context, so the window announces itself).

Until those land, the window is run **manually by the owner**, guided by this policy. This note exists so
no reader mistakes the policy for an automation that is already in place — and so it is deleted the moment
#6968 makes it false.

## References

- `delivery-lifecycle.md` — the delivery phases the window sits on top of (TRC-PROC-DELIVERY-001)
- `planning-cadence.md` — the continuous pull-based rhythm; the scheduler-not-ritual principle
- `label-taxonomy.md` — `type:*`, `priority:*`, `severity:*`, `risk:*` used by the hotfix criteria and
  prioritization
- `milestone-closure-runbook.md` — how a milestone's accumulated windows are closed and tagged
- `../feature-flags.md` — feature-flag **policy**: what must be flag-gated and the flag lifecycle
- `docs/architecture/feature-flags.md` — feature-flag **mechanism** (scopes, provider conventions)
- AGENTS.md → *Production* — manual, by-digest, dump-first promotion; the owner's-call rule
- flowos-ops `docs/runbooks/production-promotion.md` — the promotion commands themselves
