# Feedback Triage

Trace ID: TRC-FEEDBACK-001, TRC-PROC-RELEASE-WINDOW-001

## Purpose

A message a user sends through `/feedback` or `/me/feedback` must reach one of three honest ends: it is
**shipped**, it is **declined with a reason**, or it is **answered as not needing a change**. This
document says who looks at new messages, how fast, and how a message becomes work that the weekly
release window (`release-windows.md`) can ship.

It is a **policy**. The queue itself (`/platform/feedback`, `docs/ui/pages/platform/feedback/spec.md`)
and the statuses `New → In progress → Resolved` already exist (#5981); this adds the rhythm around
them and the link to the work they produce.

## Who triages

The **platform admin on duty** (`PlatformAdmin` / `PlatformOwner`, the roster that already receives the
capture alert). There is no separate triage role: DEC-138 grades Support/Operator, but those graded roles
are not in code yet (#5977), so this policy names the role that can act today.

## Cadence and SLA

| Step | Target | Clock starts | Done when |
|---|---|---|---|
| First response | 2 working days | submission | status leaves `New` (taken into work, or resolved with a reply) |
| Decision | 5 working days | submission | the message is `Resolved`, **and** is either linked to an issue or marked as needing no change |

- The SLA is a **target, not an alarm**. There is no overdue treatment and no re-alert sweep, which is
  the standing ruling on the queue (#5966): a message has no legal deadline and an invented urgency is
  worse than none. The age line on each row is what keeps it visible.
- The admin looks at the queue **at least once per working day**; the capture alert is the prompt.

## From message to work

1. **Take it into work** (`New → In progress`).
2. **Decide.** One of:
   - **Needs a change** → file a FlowOS issue the normal way (`flowos issue create`, with the template's
     required fields) and **link** it to the message (below).
   - **Needs no change** (question, praise, already possible) → reply to the sender where an email exists,
     then `Resolve`.
   - **Will not do** → reply with the reason, then `Resolve`.
3. **Link.** The operator enters the issue **number** on the message (the repo is always the product repo, so no
   repo is stored). The link is a nullable, operator-entered field on the submission, set from the queue
   row while the message is still open.

**No automatic issue creation.** Creating an issue from every message would put spam and noise straight
onto the board, and would make the application an outbound GitHub client holding a write token. Issue
creation stays a deliberate act through `flowos`; only the *link* is stored.

## When is a message "released"

**Released is derived, never stored as a status.** A message is released when its linked issue appears in
a **published changelog entry** (`release-windows.md` → changelog per window). The changelog file is the
single source; the queue reads it, so there is no second place that can disagree with what actually
shipped.

Consequences worth stating:

- `Resolved` is the *triage* terminal and does **not** mean shipped: a message is routinely `Resolved`
  weeks before its fix reaches production.
- A sender who asked to be told is told **at release**, not at `Resolved` (#6977). Any per-sender
  reference kept for that notification must therefore be cleared at **Released or Declined**, never at
  `Resolved`, or it disappears before the notification it exists for. The clear happens **inside the
  release-notification handler** (notify the opted-in submitters whose linked issue is in the window, then
  clear their references, in one flow) — never in a separate terminal-status sweep that could run ahead of
  the notify. `Resolved` does not touch the reference.
- A message linked to an issue that is closed without being shipped (won't-do) is **Declined**, and the
  sender is told so.

## What this policy does not decide

- Whether a submission records who sent it — governed by the submitter-attribution ruling on `/me/feedback`
  (`docs/ui/pages/me/feedback/spec.md`) and decided with #6975/#6977, not here.
- Reopening: a `Resolved` message stays terminal; a message that matters again is a new message.
- Where the changelog is stored — decided on #6974 (repo file plus a thin release marker).

## Related

- `docs/ui/pages/platform/feedback/spec.md` — the operator queue.
- `docs/ui/pages/me/feedback/spec.md` — the authenticated submission form.
- `release-windows.md` — the weekly window and the changelog this derives "released" from.
