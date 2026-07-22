# Session Rulings — Pending Formalization

Trace ID: TRC-DOMAIN-DECISIONS-001

## Purpose

A **light, findable index** of rulings made in a working session (chat / Q&A) so they are not
lost before they are formalized. Each entry states the ruling in one or two lines and points at
where it is **already** durably captured (an issue body, a PR, or a spec).

This is deliberately **not** the full [`decision-log.md`](decision-log.md) treatment: no reserved
`DEC-NNN` id, owner, deadline, options, or code-anchor. Formalizing these into numbered
`decision-log.md` entries with guard-links is the deferred accuracy track (**Track-2**, tracked in
`flowos-ops`). When a ruling here is promoted to a `DEC-NNN` entry, remove it from this file — this
index shrinks to empty as Track-2 catches up, and an empty file is the success state.

Parent epic: [#2824](https://github.com/DMykhalchenko/FlowOS/issues/2824) — Admin surfaces
staging-QA sweep. Captured under [#3245](https://github.com/DMykhalchenko/FlowOS/issues/3245).

## 2026-07-22 (Danylo)

1. **Past-time cancel is frozen.** A class that has already **started** cannot be cancelled:
   `ScheduleSlot.Cancel` refuses `nowUtc >= StartUtc` (`schedule.slot_already_started`), mirroring
   `UpdateTimeRange`. — Captured: [#3230](https://github.com/DMykhalchenko/FlowOS/issues/3230) body +
   PR [#3233](https://github.com/DMykhalchenko/FlowOS/pull/3233).

2. **Calendar create-past is a UI-only hide, not a domain guard.** The calendar hides the
   create affordance on a **past** date, but backdating stays reachable via edit / direct route /
   seeders — #2836 "recorded, not scheduled" **stands**, with no domain or command guard (a guard
   would break the seed, which creates past classes through the command). — Captured:
   [#3234](https://github.com/DMykhalchenko/FlowOS/issues/3234) body + a comment on
   [#3230](https://github.com/DMykhalchenko/FlowOS/issues/3230).

3. **Social sign-up is human-first Student.** A new Google/Facebook account provisions a **Student**
   (not a Studio), matching the email/password door and the human-first model. — Captured:
   [#3225](https://github.com/DMykhalchenko/FlowOS/issues/3225) body. (Regression test:
   [#3228](https://github.com/DMykhalchenko/FlowOS/issues/3228); a missed third door —
   Facebook-with-email — is tracked as [#3263](https://github.com/DMykhalchenko/FlowOS/issues/3263).)

4. **Walk-in present-list ([#3241](https://github.com/DMykhalchenko/FlowOS/issues/3241)):**
   - **Trust** — a host-marked walk-in's trust edge is **dormant until the walk-in self-attests**.
     A host-mark alone is not corroboration for a walk-in (unlike a booked student, there is no
     booking behind them).
   - **Scope** — platform-linked people only for MVP; unlinked / ad-hoc attendance is the DEC-057
     surrogate path, tracked separately.
   - **Remove** — a mistaken walk-in is **hard-deleted** (`RemoveWalkInPart`, walk-in-only, pre-seal).
   — Captured: [#3241](https://github.com/DMykhalchenko/FlowOS/issues/3241) body / acceptance criteria.

5. **Billing A — Studio «Підписка» reuses the admin Host gate.** It uses the existing
   `StudioStaff = RequireRole(Host)`; **no new policy** (premise-checked moot — all `/admin/*` are
   already Host-gated). — Captured: [#3231](https://github.com/DMykhalchenko/FlowOS/issues/3231) /
   #3184b.

6. **Billing B — card display is brand + last-2, no expiry.** The LiqPay callback discloses only the
   trailing two digits and never the expiry; the blueprint's "last4 / expiry" is aspiration the
   integration does not back. — Captured: #3184a.

7. **Trial class ([#3237](https://github.com/DMykhalchenko/FlowOS/issues/3237) epic):** one trial per
   **discipline** (any confirmed booking in that discipline disqualifies); the provider chooses
   Free / Discounted; **priced classes only**; a discounted trial must be **server-authoritative**
   (the checkout amount is currently caller-supplied — a security gap to close). — Captured:
   [#3237](https://github.com/DMykhalchenko/FlowOS/issues/3237) epic and its child issues.
