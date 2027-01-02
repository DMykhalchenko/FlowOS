# Planning Cadence

Trace ID: TRC-PROC-PLANNING-CADENCE-001

## Purpose

Describe the rhythm FlowOS work actually has — and, just as importantly, the rhythm it does **not** have, so that nobody goes looking for a ceremony that does not exist.

## The rhythm is the flow, not the calendar

FlowOS is built by **two agents and one human**, working continuously: pull an issue, implement it, verify it against a live database, open a PR, merge on green. There is no sprint boundary, because there is nothing that a sprint boundary would synchronise.

**Work is pulled, not dispatched.** `flowos plan next --agent <your-session-name>` atomically claims the issue it hands you (flowos-ops#552), so two agents can never take the same one. Chat-dispatch («⚡ підхопи #N») is not the routine path — it is reserved for what it is genuinely good for: something urgent, something targeted, a collision flag, or *"I found a hole, whoever is closer take it."*

## The one real cadence: the weekly report

`ProjectReportScheduler` regenerates `project-health.md` and `current-iteration.md` once a week (flowos-ops#550) on the daemon host. Read them with `flowos report get project-health|current-iteration` (flowos-ops#2197); `flowos report generate` regenerates the daemon's copy on demand.

**It has no human owner, and that is the feature, not the gap.** The previous version of this document prescribed a human "Iteration Closeout" that would produce those reports. It never once happened, and the reports sat at 2026-06-10 saying **"M0 Quality Gates"** while the project was on M5. A report nobody triggers is worse than no report: it does not merely fail to inform, **it reassures**.

So the rule is: *anything that must happen on a cadence has a scheduler, not a ritual.* If it needs a human to remember it, assume it will not happen — because that is what the record shows.

## What this document used to say, and why it is gone

It prescribed four calendar ceremonies: **Quarterly Planning**, **Monthly Refinement** (*"output: refined backlog"*), **Iteration Planning** (every two weeks) and **Iteration Closeout** (*"output: done/carry-over/deferred report"*).

**Not one of them ever took place** — verifiable in the issue history and in the reports they were supposed to produce. They described the rituals of a human team that does not exist. Keeping them would have left two contradictory processes in `docs/`: the one we run, and the one a new agent would read and dutifully go looking for.

They are removed rather than "scheduled". Deciding is not doing, and a plan nobody executes is not a plan — it is a lie with a heading.

## Where the work actually comes from — and this changes how to plan

There are **two intake streams**, and the process used to pretend there was one.

**Stream A — planned.** Features, epics, debt. This is what a backlog is for, and it genuinely benefits from being thought about before it is built: design first, then code (see `delivery-lifecycle.md` → *Design*).

**Stream B — discovered by running the product.** This is where the most valuable work of the project has come from, and **no amount of refinement would ever have found it**, because it did not exist as a thought until someone launched the app and pressed a key. From a single shift:

- the demo seed was **broken in 6 of 10 scenarios** — the build was green, the tests were green, and the only environment anyone looks at had no schedule in it at all;
- the product's only trust form had **no inbound link anywhere** — reachable solely by typing a GUID;
- `main` went red **for one hour every week**, deterministically, and passed the rest of the time;
- GDPR erasure **left the person's encrypted card token in place** while reporting `isErased: true`;
- a UI fold nearly **deleted the client card** — every test stayed green; only clicking the row against a live database revealed the door led nowhere.

None of these is visible in an issue, a diagram, a screenshot, or a green suite. **They are visible only by running the thing and pressing the key.**

So planning is not primarily backlog triage. **Reserve time to run the product as a real user, in a real role, against real data** — that is a planning activity, not a testing chore, and it out-produces refinement by a wide margin. It is also why the Definition of Done now requires a live-database run with the actual action taken, never a screenshot: *a screenshot shows a key that exists; it never shows a key that works.*

## References

- `docs/process/project-management/delivery-lifecycle.md` — the phases that are real
- `docs/process/project-management/release-windows.md` — when a build may reach production. The weekly
  release window stood from 2026-10-04 to 2027-01-02 and was not kept: one more ritual without a scheduler
- `docs/process/definition-of-done.md` — the live-run requirement
- `AGENTS.md` → *How to Start Any Task*
