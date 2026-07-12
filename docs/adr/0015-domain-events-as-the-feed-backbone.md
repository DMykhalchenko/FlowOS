# ADR-0015: Domain Events Are the Feed's Backbone — Transactional Outbox as the Event Log

- Status: Accepted
- Date: 2026-07-12
- Trace ID: TRC-ADR-0015
- Related: FlowOS#2544 (epic), FlowOS#2547 (this decision), FlowOS#2540 (`/admin/crm` — the fold this gap blocks), FlowOS#1904 (Web-layer composition, the workaround this replaces), ADR-0001 (modular monolith), ADR-0002 (shared PostgreSQL with `TenantId` isolation), page-canon §6 (the projection contract)

## Context

`AGENTS.md` has said, since the beginning: *"Aggregate roots raise domain events via a
`DomainEvents` collection; infrastructure dispatches them after persistence."*

**The second half was never true.** Measured on `main`, 2026-07-12:

- **108** domain event record types exist across the modules.
- **101** of them are referenced nowhere outside their own `Domain` project. They are
  constructed, appended to the aggregate's event list, and never read by anything.
- **No dispatch mechanism exists at all** — no dispatcher, no publisher, no event bus, no
  outbox, no `SaveChangesAsync` override. Every module's EF mapping declares
  `b.Ignore(x => x.DomainEvents)`, which is correct in itself and is also the whole story: the
  collection is excluded from persistence and read by no one.

So the aggregates raise events with care, and persistence explicitly discards them.

### The consequence is not "notifications don't arrive" — it is that the feed has no backbone

`page-canon` §6 states that domain modules are **projection providers, not standalone table
screens**. What it assumed they would provide **is events**: a feed item is a projection of
something that happened, in time. That is the correlation the code never made.

With no event delivery, **Стрічка — the core of the product — is assembled by polling
read-models instead of consuming the events it exists to project.** Every feed cell walks into
a module with its own query and hand-builds its projection: **23 feed sources**, **41 adapter
files**, one per cell, each free to filter, order, and omit as it sees fit.

That freedom is where the defects live, and they are quiet by construction:

- `GetPractitionersByDisciplineQuery` — written, wired, and **never executed once**.
- `.Where(x => x.InstructorId.HasValue)` inside one read handler — hiding **every draft class
  from the entire application**, visible nowhere but in that query's own body.

A hand-built projection can silently omit, and nothing anywhere says so. A projection derived
from an event log cannot: the event either exists or it does not.

### And facts the domain computes are thrown away

`Client.Create()` raises `ClientCreated(..., DateTimeOffset.UtcNow)`. The moment a person
became a studio's client **is known** — at exactly that instant — and is then discarded: no
field on the aggregate, no column, no subscriber. This is why `/admin/crm` cannot be folded
into a feed cell (#2540): a registry with no axis of time. It is not a CRM quirk. It is this
defect, seen from one module.

### Cross-module communication has no sanctioned path either

`AGENTS.md` forbids one module from referencing another's internals and names domain events as
the alternative. With no dispatcher, that alternative **does not exist** — so the only way to
make two modules cooperate is to compose them in the Web layer, which is exactly what we do
(#1904). A rule standing on a mechanism that was never built.

## Decision

**A transactional outbox is the event log, and the event log is the feed's backbone.**

1. **The event is written in the same transaction as the aggregate.** An aggregate's
   `DomainEvents` are drained at `SaveChangesAsync` into an outbox table inside the *same*
   database transaction. If the aggregate commits, the event commits; if the aggregate rolls
   back, no event exists. Nothing is dispatched from memory, so nothing is lost to a crash
   between commit and delivery.
2. **A worker drains the log.** Handlers are invoked from the durable log, not from the
   request that produced the event, so a slow or failing subscriber cannot fail the user's
   command.
3. **Both consumers ride on the same log.** *Feed projections* and *notifications* are two
   readers of one event stream — not two mechanisms.
4. **A feed item is a projection of a domain event.** This is what retires the hand-built feed
   source: a cell stops asking a module "give me your rows" and starts consuming "what
   happened, in time" — which is the only definition under which the feed's window law, its
   ordering, and its «зараз» axis mean anything.

### Guarantees this mechanism must hold

- **Atomicity** — event and aggregate commit together, or neither does.
- **Ordering** — events are consumed in the order they were committed, per aggregate. Two
  events about one aggregate may never be applied out of order.
- **Tenancy** — every event carries its `TenantId` (they already do), and a projection may
  never read across tenants. This is a hard invariant, not a filter.
- **Idempotency** — a handler may see the same event twice (a worker crash after handling and
  before marking). Handling must be idempotent; delivery is at-least-once, never
  exactly-once.
- **Replay** — a projection can be rebuilt from the log. This is the property that makes a
  silently-omitting projection *detectable*: the truth is the log, not the read model.

## Alternatives considered

### In-process dispatch after `SaveChanges` (rejected)

Drain `DomainEvents` after a successful `SaveChangesAsync` and invoke handlers synchronously,
in memory.

It is cheaper, and it would fix **notifications**. It does **not** fix the feed, and the feed
is the reason this decision exists: an in-memory event is **gone** the moment the request ends,
and the feed's job is to show **the past**. A cell rendering last month's payments cannot
consume an event that was dispatched and forgotten in March — so every feed source would stay
exactly as hand-built as it is today, and all 23 of them would remain free to omit in silence.
It also loses events to a crash between commit and dispatch, and it makes a slow subscriber
part of the user's request latency.

Rejecting it is the whole point of writing this ADR before writing code: the cheap mechanism
answers the smaller question ("why don't notifications arrive?") and leaves the real one
untouched.

### A message broker (rejected for now)

Out of scope of a modular monolith and forbidden without explicit approval (`AGENTS.md` →
*Forbidden Without Explicit Approval*). The outbox lives in the database we already run
(ADR-0002) and requires no new infrastructure. If FlowOS ever splits a module out of the
monolith, the outbox is exactly the seam a broker would attach to — so this decision does not
foreclose that one.

### Leave it as it is (rejected)

The status quo is not "no events" — it is **events that look implemented**. 108 event types,
raised faithfully, discarded silently, with a rule in `AGENTS.md` telling every agent they are
delivered. That is worse than having none, because a missing mechanism makes you check and a
believed-in one does not.

## Consequences

**Good.**

- The feed gets a spine: one stream, one projection contract, instead of 23 hand-written
  sources each able to hide what it likes.
- Cross-module reaction gets its sanctioned path, and the `AGENTS.md` rule forbidding direct
  module references finally stands on something.
- Notifications become a *reader*, not a special case — and `WaitlistPromoted`,
  `MembershipExpired`, `PaymentFailed` can finally reach a human.
- Timestamps the domain already computes (`ClientCreated`'s instant) stop being thrown away.

**Costs, stated plainly.**

- Real infrastructure: an outbox table per module, a drain worker, idempotent handlers, and
  the operational surface that comes with them (a stuck worker is now a way for the product to
  go quiet).
- At-least-once delivery pushes idempotency onto every handler. That is a permanent tax on
  every subscriber we ever write, and it is the price of not losing events.
- Migrating a feed source from "query the module" to "project the event stream" is a
  per-cell change, not a flip. This ADR does not schedule it; it makes it possible.

**Explicitly not decided here.** Which of the 108 events deserve to be feed items, and which
deserve a notification, is **product** work — one decision per event, in the children of
#2544. This ADR decides only how an event reaches anyone at all.

## Corrections this ADR forces

`AGENTS.md` §Architecture Rules currently asserts that infrastructure dispatches domain events
after persistence. It does not. The line is corrected in the same change that lands this ADR —
not at the end of the epic — because every day it stands, another agent designs against a
dispatcher that is not there.
