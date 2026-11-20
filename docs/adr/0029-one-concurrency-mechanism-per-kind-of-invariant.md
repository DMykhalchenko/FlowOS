# ADR-0029: One Concurrency Mechanism per Kind of Invariant — Constraint, Advisory Lock, Row Version; No Pessimistic Row Lock

Trace ID: TRC-ADR-0029
Status: Proposed (research of #8715, for owner ratification)
Related: DEC-383, #8715, #8594, #8652 (xmin on `ActOccurrence`), #6234 (xmin on `SessionInterestRequest`), #7756 (outbox claim),
`docs/architecture/domain-event-outbox.md`, `docs/architecture/data-access.md`

## Context

The owner asked (team chat, 2026-10-26) whether the high-concurrency writes should get a PostgreSQL exclusion constraint plus a blocking
read (`SELECT … FOR NO KEY UPDATE`), and — if so — everywhere at once rather than one aggregate at a time. Today each module chose its own
answer when its own race was found: an xmin token with a retry (`ActOccurrence`, `SessionInterestRequest`), a transaction-scoped advisory lock
(slot capacity, orders, hall rentals, rental terms), a unique index translated to a domain error by its name (bookings, waitlist, action items),
`FOR UPDATE SKIP LOCKED` (the outbox claim) — and, in two places, nothing.

Everything below was measured on PostgreSQL 16.14 (`postgres:16-alpine`, the version `compose.yaml` and `SharedPostgresContainer` pin).
The experiments are plain SQL with two sessions and a `pg_sleep` between the check and the write, i.e. the exact statement order EF Core
issues for «load, decide in the domain, save».

## The write paths

«Held by» says how the invariant is held in `main` today. «Evidence» is either **measured** (an experiment below, run on PG 16.14, or a query on
staging) or **read** (the code was read; no run). A **read** row is not a claim that the race is absent or present — it is a claim about what the
code does.

| # | Place | Invariant | Held by today | Reachable race | Evidence | Mechanism chosen |
|---|---|---|---|---|---|---|
| 1 | `ActOccurrence` seal / timeout seal / ledger edges | one seal per occurrence; events of a loser never reach the outbox | xmin row version + `ActOccurrenceConflict.RunAsync` retry (#8652) | none left after #8652 | read; #8652's own tests | **keep** (row version) |
| 2 | Slot capacity — booking seats | `count(active bookings) < capacity` | `pg_advisory_xact_lock(class, hashtext(slot))` around the count and the insert (`BookingRepository`) | none by design; a hash collision only serialises two slots | read | **keep** (advisory lock — there is no row to lock) |
| 3 | One active booking per client and slot | no duplicate active booking | `ux_bookings_active_client_slot`, `ux_bookings_active_actor_slot`, translated by constraint name | none: the index refuses it | read | **keep** (unique index) |
| 4 | Waitlist: queued-per-client, position, promotion | one queued entry per client; unique position; one promotion per booking | three unique indexes, translated by name; a failed promotion reloads the entity | none: the index refuses it | read | **keep** (unique index) |
| 5 | **Membership visit counting across two different attendances** (`ConsumeVisitHandler`) | a visit is consumed at most `VisitsRemaining` times | **nothing** on the count — load, `TryConsumeVisit`, save (the per-attendance index of 5b does not see two attendances) | two consumes of different attendances load the same row, both decide, both write | **measured** B1: both sessions saw `left_visits=1`, both `UPDATE` landed | **row version (xmin) + retry** — layer 2 |
| 5b | Membership visit consumed twice **for one attendance**; membership granted twice for one purchase | the same attendance cannot draw twice | unique index `ux_membership_consumed_visits_attendance` (translation missing: the loser surfaces as a raw `DbUpdateException`, #8679); grant-once: no token and no unique index on `membership_purchases.membership_id` (#8679) | the second attendance draw is refused by the index; the purchase grant can double when two drains hold two events of one purchase | read (#8679's audit, `MembershipsDbContext`); **measured 2026-11-20 (#10937 L3): both saves of two handlers of one purchase went through** | **row version on the purchase row** (`membership_purchases`, xmin, #10937 L3) — **amends the first reading** («take the index, not a token»): a unique index on `membership_purchases.membership_id` cannot see two grants, because each writer stores a DIFFERENT new membership id, so nothing collides; the invariant is «this one purchase row completes once», and a row that both writers write is exactly what a row version versions. The per-attendance index of the visit half stays owned by **#8679** (translation by name) |
| 6 | **Overlapping slots of one hall / one instructor** (`SlotAvailabilityGuard` ← create, series, edit, materialise, open, confirm-hosting) | no two non-cancelled slots of one tenant overlap in one hall, nor for one instructor | **nothing** — `GetOverlappingAsync` read, then insert/update | two creates both read «no overlap», both insert | **measured** A1: 2 overlapping rows for one hall | **exclusion constraint**, one per resource — layer 3 |
| 7 | Hall window: rental request vs rental request | one confirmed rental per hall window | `pg_advisory_xact_lock(hashtextextended('hall-rental:{tenant}:{hall}'))` before the overlap read (`LockHallAsync`) | none between rentals | read | **keep**, key becomes shared (below) |
| 8 | **Hall window: rental confirmation vs a class slot** (`HallWindowAvailability`, Web) | a confirmed rental window and a class never share a hall | the rental side locks; `SlotAvailabilityGuard` takes **no** lock, and the two rows live in two tables of two modules | rental confirmation and slot create read at the same moment, both pass | read; mechanism of A1 applies | **one shared hall lock key**, taken by both sides — layer 4 (a constraint cannot span two tables) |
| 9 | Rental terms; order subject | one decision about a studio's hall rules; one order per subject | advisory locks keyed `rentable-halls:{tenant}` / `order-subject:{tenant}:{subject}` | none between holders of the lock | read | **keep** |
| 10 | Unique keys over `NULLS NOT DISTINCT` (ActionItem, NotificationRequest, `ActOccurrence`, Gamification: achievements, point transactions, reward grants) | redelivery of an at-least-once event writes one row | unique index. `ActionItemRepository` catches 23505 and returns «already there»; `ActOccurrence` and the notification keys were not read for a catch site; **Gamification has no 23505 handling in the module** | the index holds; the losing writer of a Gamification grant throws out of the outbox handler and is retried by the drain | read (index definitions and catch sites) | **keep** the index as the floor; every one needs a translation or a declared retry — layer 5 |
| 11 | Outbox drain | a row is delivered by one drain at a time | `FOR UPDATE SKIP LOCKED` claim inside the batch transaction (#7756); handlers idempotent | delivery stays at-least-once | read | **keep** — the only place a row lock is right: a queue claim |
| 12 | `SessionInterestRequest`, `TelegramLinkCode` and the other token-carrying aggregates | one transition per aggregate version | xmin / concurrency token (#6234; Telegram link codes and adoption codes carry their own token) | none | read | **keep** (row version) |

Rows 5, 6 and 8 are the three places where the invariant is not held at all. Everything else already has a mechanism; the research is mostly about
choosing a rule so the next race gets the same answer, not another invention.

## Measurements

All on PG 16.14, two sessions, 1 s between check and write. The harness is a scratch script (no tenant data); the statements are in the rows below, so the run can be repeated by hand.

| Experiment | Result |
|---|---|
| A1 overlap, status quo (read, then insert) | both inserted → **2 overlapping rows** for hall 1 |
| A2 `EXCLUDE USING gist (hall_id WITH =, tstzrange(s,e) WITH &&)` | first commits; second fails at insert with `conflicting key value violates exclusion constraint` (SQLSTATE 23P01) → **1 row** |
| A2b same, with `tenant WITH =` and `WHERE (status <> 'Cancelled')` | a **cancelled** slot never conflicts; **abutting** windows (end = next start) do not conflict; two slots with **NULL hall** do not conflict (NULL = NULL is not true) — which is exactly the reading `SlotAvailabilityGuard` has had since #6978 for online classes; an **edit** moving a window into another is refused too |
| A3 `FOR NO KEY UPDATE` on the parent `hall` row, then the same check | the second session **waits**, then reads the first's row (`count=1` vs `0`) — it holds the invariant, but only if every writer takes the lock first, and only in application code |
| A4 lock footprint on the parent row | an FK insert into `slots` while a session holds `FOR NO KEY UPDATE` on `hall`: **0.11 s** (not blocked). Under `FOR UPDATE`: **1.66 s** (blocked until the holder committed) |
| A5 cost of the gist exclusion on 100 000 rows (200 halls) | insert **0.17 s → 2.7 s** in one batch (≈ 27 µs a row); index **14 MB** next to an 8 MB table; adding it to a populated table **2.2 s** |
| B1 membership consume, status quo | both sessions read `left_visits=1`, both wrote → **two visits consumed from one** |
| B2 membership consume, `FOR NO KEY UPDATE` | second waits, reads `0`, domain refuses → correct, but the lock is held across the whole handler |
| B3 membership consume, xmin token (`UPDATE … WHERE id=… AND xmin=<seen>`) | second `UPDATE` touches **0 rows** → EF raises `DbUpdateConcurrencyException`, the shared retry reloads and the domain refuses → correct, nothing held |
| Staging data (read-only `SELECT`, 373 slots) | **0** overlapping pairs by hall, **0** by instructor, **0** slots with a null/inverted window, **0** slots on the all-zero hall id → the constraints can be added to staging without a clean-up. **Production was not queried** (AGENTS.md → Production): the precondition is in layer 3 |

## Decision

1. **The mechanism follows the kind of invariant — not the module that found the race.**

   | Kind of invariant | Mechanism | Why |
   |---|---|---|
   | Rows of one table must not collide (equal key, overlapping interval) | a **database constraint** — unique index, or `EXCLUDE USING gist` for an interval — as the floor, translated to the domain error **by constraint name** in the repository | the database refuses it for every writer, including a future one that forgets; no lock to take; 23P01 and 23505 are both «the other writer won» |
   | A decision over *several* rows or *several tables* (a count against a capacity, a window shared by two modules) | a **transaction-scoped advisory lock** on a named resource key, taken before the read | there is no single row to lock; already the convention in 4 places (slot capacity, orders, hall rentals, rental terms) |
   | A transition of **one aggregate's own state** (a counter, a state machine, a one-shot seal) | an **xmin row version** (`IsRowVersion` on a shadow property mapped to `xmin`) and the **shared conflict retry** | nothing is held while the handler runs I/O; a loser re-reads and the domain decides again; this is #8652's choice and is not reopened |
   | Claiming rows of a queue | `FOR UPDATE SKIP LOCKED` in the claim transaction | the one place where waiting on a row is wrong and skipping it is right (#7756) |

2. **`SELECT … FOR NO KEY UPDATE` is not adopted as a general mechanism.** It is correct in B2 and A3, but (a) it holds a lock across a handler that
   may do I/O (the seal handlers send notifications), (b) it cannot be written with EF's query API — `FromSql` per site, so each author must
   remember it (the failure this ADR is about), (c) two resources (a hall *and* an instructor) mean two locks and a lock order to keep, and (d) it
   still needs a retry or a refusal for the loser. Where it would be used, an xmin token or a constraint does the same job with no lock held.
   The decision is therefore *to consolidate on three mechanisms*, not to add a fourth one.

3. **#8652 stays optimistic.** `ActOccurrence` is a single-aggregate transition: xmin + retry, as shipped. Nothing here moves it to a lock.

4. **Exclusion constraints on `scheduling.schedule_slots`**, one for the hall and one for the instructor, both
   `(tenant_id WITH =, <resource> WITH =, tstzrange(start_utc, end_utc) WITH &&) WHERE (status <> Cancelled)` (the ordinal `2`, written out in the
   migration). Requires `btree_gist`. A slot with a null hall or a null instructor never conflicts on that resource, which is today's rule. A
   venue-less slot (null tenant, #4952) stays outside — a null tenant never equals itself — so that known gap is not closed here and is not made worse.
   `SlotAvailabilityGuard` stays: it gives the nice error early; the constraint is the floor.

   **Amended by DEC-384 item 3 (#7345, owner 2026-10-28): the INSTRUCTOR constraint no longer sits on `schedule_slots`.** A class is now a list of parts, and a person is
   committed for the window of THEIR part, not for the whole class (a leader of only the last half hour is free before it). The instructor exclusion moved to
   `scheduling.slot_leader_windows` — one row per led part, one row for a class of one part — with
   `ex_slot_leader_windows_no_overlap EXCLUDE USING gist (tenant_id WITH =, instructor_id WITH =, tstzrange(start_utc, end_utc) WITH &&)`; the rows are a projection of
   `ScheduleSlot.EffectiveParts`, rewritten with the slot in one transaction by `SchedulingDbContext.SaveChangesAsync`, so a cancelled class, a class with no studio or no
   leader has no row and conflicts with nobody. `ex_schedule_slots_instructor_no_overlap` is dropped in the same migration (the rule has one mechanism, not two); the hall
   constraint stays on the slot. 23P01 on the new constraint is translated to `schedule.instructor_unavailable` by its name, as before.

5. **One shared hall lock key.** The key string currently private to Leasing (`hall-rental:{tenant}:{hall}`) moves to a named helper in
   `BuildingBlocks` and is taken by **both** the Leasing confirmation and the Scheduling slot writes that name a hall. An exclusion constraint
   cannot span `leasing` and `scheduling` tables, so the lock is what holds row 8; the constraint holds row 6.

6. **Convention, enforced by a guard.** An aggregate whose command is *load → mutate → save* and is reachable by two writers must declare how it is
   protected: a row version, a constraint named in its configuration, or an advisory lock named in its repository. A new architecture test lists the
   aggregates that declare none, with a reviewed allowlist that may only shrink — the same shape as `WebClientScopeIsolationGuardTests`.

## Consequences

- Five layers (below), each naming the rows it covers, filed as one plan under #8594. `Closes` only on the last.
- `btree_gist` becomes a required extension; the migration issues `CREATE EXTENSION IF NOT EXISTS btree_gist`. It ships with the PostgreSQL contrib
  set in the pinned image; whether the managed/production role may create it is a precondition checked in layer 3, not assumed.
- A constraint violation is a *committed-nothing* failure: the loser's transaction rolls back whole, including its outbox rows (the interceptor
  drains inside the same `SaveChanges`), so a refused slot raises no event.
- Cost, measured: ≈ 27 µs a slot insert and 14 MB per 100 000 slots. At this product's scale (hundreds to thousands of slots a tenant) it is not a
  design input.
- Not decided here, on purpose: the venue-less slot guard (#4952), and the `Gamification` handler's translation — the latter is a layer-5 item.

## Layers (one plan, under #8594)

| Layer | Covers rows | Content |
|---|---|---|
| 1/5 · #8797 | 1, 5, 12 | A shared `OptimisticConflict.RunAsync` in `BuildingBlocks.Application` generalising `ActOccurrenceConflict`; `ActOccurrence` moves onto it with no behaviour change |
| 2/5 · #8798 | 5 | `Membership` row version + retry in `ConsumeVisitHandler` and the other membership mutators; a failing-first test with two concurrent consumes on a real PostgreSQL |
| 3/5 · #8795 | 6 | Migration: `btree_gist` + two exclusion constraints on `schedule_slots`; 23P01 translated to `schedule.hall_unavailable` / `schedule.instructor_unavailable` by constraint name; precondition query for prod in the PR body for the owner to run; failing-first test with two concurrent creates |
| 4/5 · #8799 | 7, 8 | The hall lock key as one named helper; the slot writes that name a hall take it before `SlotAvailabilityGuard`; test: a rental confirmation and a slot create racing on one hall |
| 5/5 · #8796 | 10, 6 | The guard of Decision 6 with the allowlist; Gamification grants translate 23505 into «already granted» |

## Alternatives considered

- **`FOR NO KEY UPDATE` everywhere.** Rejected in Decision 2.
- **`SERIALIZABLE` on the contexts.** Not measured here and not proposed: it turns every conflicting pair into a 40001 retry across the whole
  context, a far larger change than the three gaps need.
- **A constraint only, no hall lock.** Holds row 6, cannot hold row 8 (two tables, two modules).
- **Status quo for rows 5 and 6.** B1 and A1 show both races produce a wrong state with no error, and nothing in the app notices.
