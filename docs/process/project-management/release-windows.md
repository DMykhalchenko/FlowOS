# Releases to production

Trace ID: TRC-PROC-RELEASE-WINDOW-001

## Purpose

Say **when** a build may reach production and **what** it must have behind it, without slowing the work that builds it.

This is a policy, not a runbook. The commands live in flowos-ops `docs/runbooks/production-promotion.md`.

## The rule

**Production is released on any day, as often as the owner decides, when the build has both:**

1. **it was verified on staging**, and
2. **`ci` is green for its own commit on `main`.**

Owner decision, 2027-01-02. It replaces the weekly window (Thursday 14:00, cut-off 12:00) of 2026-10-04. The window was not
kept: of the last 40 releases none fell into it and some days had up to eleven, while only 5 of the 40 had a green `ci` of
their commit when they started. What protects users is the check of the build, not the day of the week. The file keeps its
name because many documents link to it.

### What "verified on staging" means

Not "it deployed to staging". The change's behaviour was exercised against the live staging database, a real click or a
real API call, per `definition-of-done.md`. *A screenshot shows a key that exists; it never shows a key that works.*
A change nobody confirmed there is not ready, however green its build.

### Who checks what

| Condition | Who holds it |
|---|---|
| `ci` is green for the build's commit | the daemon: `flowos release` refuses red, cancelled or unknown (flowos-ops#3535) |
| the staging deploy and its stand check passed | the daemon refuses a build that failed them |
| the changed behaviour was tried on staging | the person who made the change, before the owner is asked; the daemon cannot see it |
| this build is good enough for real tenants | **the owner**, each time (AGENTS.md → *Production*) |

### A change that is not ready does not hold a release

Merging stays continuous and staging deploys on every merge, so `main` always holds unfinished work. It ships **behind a
release flag, turned off** (policy: `../feature-flags.md`; mechanism: `docs/architecture/feature-flags.md`). Nobody plans
the contents of a release: it is whatever `main` holds at the chosen build.

### The path of a release

One path, every time, in this order. The commands, preconditions and rollback are in the flowos-ops runbook.

1. **Choose a build** from the catalogue that meets the rule above.
2. **Owner go.** The confirmation is the decision. Nobody else makes it.
3. **Backup first.** The run takes a fresh `pg_dump` and stops if it fails.
4. **By digest, never by a moving tag.** The daemon supplies the digest of the chosen build.
5. **Post-deploy check**: production serves that digest and is healthy.
6. **Rollback if needed**, per the runbook.

### Work that repeats weekly

Some work used to run "per window". It keeps its own weekly rhythm, by ISO week, whatever the number of releases in it:
the changelog (`changelog.md`), the help screenshots (`definition-of-done.md`) and the security walk
(`../pentest-runbook.md`). Where those documents say "window", read "week".

## The native shell next to a release (net11 3.11, #11876)

A release promotes **the server image, by digest**. The native shell (`src/App`, ADR-0032, the Android app of the net11 milestone) is **not in that image and not in a release**: it is outside `FlowOS.sln`, and no Dockerfile or compose file names `src/App` (checked 2026-12-22). What follows from that:

- **A shell build is never part of a release.** There is no digest to promote and no staging run that verifies it: staging verifies the *server* behaviour the shell calls. `.github/workflows/android.yml` builds the Android app when a change touches it, once a week and by hand (В6 of `docs/planning/milestone-net11-blazor-hybrid.md`, owner 2026-12-30), signed with a throwaway debug key: that build is a canary, never a release. A run by hand on `main` with `store` on makes the bundle for Google Play; the owner uploads it (`docs/product/store/google-play/release.md`, #13846). No shell build is released to anyone until a store account and a signing key exist (В5).
- **The server is released often and an installed shell stays as it was for weeks** (a store review, a person who does not update). So the API the shell reads (`/api/me/*`, ADR-0032) changes **additively only**: a field or an endpoint the shell reads is removed or changed incompatibly only after the shell that read it is no longer installed, and that is read in the store console, which does not exist before В5. A change that cannot be additive is a new path beside the old one, released first, and the old one removed in a later release.
- **Unfinished shell behaviour is dark, like any other.** The shell has no configuration to read a release flag from, so its gate (`ShellReleaseFlagGate`) answers *off* for every flag: the library's pages that check a flag (landing, partners, developer) show their off state in the app. Server behaviour the shell calls that is not ready is gated on the server, by the flag, and answers 404 while off (`feature-flags.md`); the owner's word turns it on there, and the shell needs no release for that. A flag that must be *on* in the shell needs the server to say so, which is its own change (an endpoint of the first-party API) and is not assumed here.
- **A hotfix reaches the shell through the server.** A server hotfix serves every installed shell at once; a shell fix waits for a store review, so a server-side mitigation is preferred for anything urgent, and a hotfix never depends on a flag (*The hotfix lane*).

## The hotfix lane

An ordinary release waits for `ci`. A **hotfix** may go without it, when waiting costs users more than the risk.

**A change qualifies when it is any of:**

- a **production** defect at `priority:P0` or `priority:P1` / `severity:S1`–`S2` (`label-taxonomy.md`);
- a **security** or **tenant-isolation** fix (`risk:security`, `risk:tenant-isolation`);
- a **data-integrity** fix: data is being lost, corrupted, or wrongly exposed;
- the remedy of a live **production incident** (`incident:prod`, AGENTS.md → *Production incidents*).

A planned hardening change with nothing wrong in production today is not a hotfix.

**How it ships:** `flowos release --build <commit> --hotfix "<why>"`. That clears the `ci` refusal and nothing else: the
staging check, the backup, the digest and the owner's decision stay. The reason is on the owner's approval card and in the
event log. Read the `ci` of that commit when it ends; if it is red, tell the owner at once.

**Who decides:** the owner.

## After a promotion — the public materials about the product

Help articles ship with the product (`definition-of-done.md`, the help-article item). Public materials about the
product do not: they live in the private marketing repository and go stale silently. So **after every promotion,
ordinary or hotfix, what changed is compared with what those materials show**. The procedure and its report live
with the materials (`process/release.md` there), not here.

It runs the other way too. A main user path that fails while such a material is being made is an ordinary
`type:bug` here, with `priority:P1` and the label `marketing-blocker`
([label-taxonomy.md](label-taxonomy.md) → *Cross-cutting*). The material waits until the fix is on production and
the path has been walked again — a closed issue alone does not release it.

## Freeze rules

A **freeze** suspends ordinary releases for a stated period. During a freeze, **only hotfix-lane changes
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

## Bugs before features

When choosing what to verify on staging first: bugs (`type:bug`, worst severity and priority first), then features and
tasks by `priority`. **A verified fix outranks an unverified feature.** Nothing is rushed through verification to make a release.

## References

- `delivery-lifecycle.md` — the delivery phases a release sits on top of (TRC-PROC-DELIVERY-001)
- `planning-cadence.md` — the continuous pull-based rhythm; the scheduler-not-ritual principle
- `label-taxonomy.md` — `type:*`, `priority:*`, `severity:*`, `risk:*` used by the hotfix criteria and
  prioritization
- `milestone-closure-runbook.md` — how a milestone is closed and tagged
- `../feature-flags.md` — feature-flag **policy**: what must be flag-gated and the flag lifecycle
- `docs/architecture/feature-flags.md` — feature-flag **mechanism** (scopes, provider conventions)
- AGENTS.md → *Production* — manual, by-digest, dump-first promotion; the owner's-call rule
- flowos-ops `docs/runbooks/production-promotion.md` — the promotion commands themselves
