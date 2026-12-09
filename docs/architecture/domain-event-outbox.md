# Domain Event Outbox — what ships, and how to measure it

Trace ID: TRC-ARCH-OUTBOX-001

The delivery mechanism for domain events (#2544 / ADR-0015, shipped), and the census command for
answering *"who actually consumes this event?"*. Relocated here from `AGENTS.md` by #4709 — the
rules stayed there, the detail and the measurement live here, so they are read when they are needed
rather than loaded on every turn.

> **`eventing.md`'s "Domain Event Outbox Usage" section now points here too** (#4710) — it previously
> named Wolverine as the canonical messaging mechanism, but there are **zero** Wolverine references
> in `src/`, and this outbox is what actually runs. This file remains the detailed description; that
> one carries the summary and the pointer.

## What ships

`DomainEventOutboxInterceptor` (an `ISaveChangesInterceptor`) drains every tracked aggregate's
events into an outbox table **inside the same `SaveChanges` transaction** — so an event exists iff
its aggregate's commit did: atomic, no lost or phantom events. `OutboxDrainWorker` → `OutboxDrainer`
then dispatches each row to any `IOutboxEventHandler` registered for that event type.

**It is universal, not per-module.** The interceptor is registered open-generic
(`IDbContextOptionsConfiguration<>` → `OutboxOptionsConfiguration<>`), so EVERY `DbContext` has it
and a new one is covered the moment it exists.

**`b.Ignore(x => x.DomainEvents)` is NOT an opt-out.** It is required EF mapping hygiene (a
`List<object>` cannot be a column); the interceptor reads events off the aggregate INSTANCE via
`IHasDomainEvents` at runtime, so a context that `Ignore`s the collection still publishes every
event through it. Reading `Ignore(DomainEvents)` as "this module is disconnected" is a common and
wrong inference.

## The drain wakes on insert; the interval is the fallback (#7839, D24-A0-9)

The drain used to wake only on its five-second interval, so an event waited, on average, half a cycle before any
handler saw it. The live-signal measurement of A3 (#7452) put that at p50 3.11 s and p95 4.91 s, and D24-A0-5 says
above 2 s the drain is woken instead of the interval being shortened. Now:

- **A trigger on `flowos.outbox_messages`** (migration `AddOutboxNotifyTrigger` in the Platform context; statement-level,
  `AFTER INSERT`) calls `pg_notify('flowos_outbox', '')`. A trigger rather than a call after `SaveChanges`, so every
  write into the outbox is covered whichever `DbContext` or path made it, and because PostgreSQL delivers a notification
  only when the transaction **commits**, a rolled-back insert wakes nobody (tested, with a committed insert as the
  control). No payload: the drain reads the log, it does not read the notification.
- **`OutboxNotifyListener`** holds one `LISTEN` connection, outside the pool and with keep-alives, and calls
  `OutboxWake.Notify()`. `OutboxDrainWorker` overrides `PeriodicWorker.DelayAsync` to wait on that signal **or** the
  interval, whichever comes first. A wake that arrives while a drain runs is held (one, not a queue), so rows committed
  after the batch was read are drained next, not an interval later.
- **The interval stays the fallback and the heartbeat is still measured against it.** A lost `NOTIFY`, a down
  listener, a migration not yet applied, a restart: the drain ticks every `DrainInterval` exactly as before, so a dead
  listener costs **latency, never delivery**. The listener logs every drop (Warning, with the retry delay), retries
  every five seconds, and wakes the drain once on every successful (re)connect, because anything committed while nobody
  listened is waiting. Killing its backend is a tested case (the connection is restored and the drain keeps delivering
  meanwhile).

**A wake must never speed up a retry.** The drain has no time-based backoff of its own: a failed message is retried on
every drain and poisoned after `MaxAttempts` (5), so on the old five-second cadence a transient failure (a deadlock, a
dropped connection) had about twenty-five seconds to pass. A drain started by every insert would spend all five attempts in
milliseconds and an event that a second would have saved would never be delivered. So `OutboxDrainer.HadFailures` reports
that a drain recorded a failure (or the tick threw), and after such a tick the worker **ignores the wake and waits the whole
interval** — the healthy path keeps the latency win, a failing one keeps the old cadence. A wake also never starts a drain
sooner than `OutboxDrainWorker.MinimumGap` (50 ms) after the previous one started, so a steady stream of inserts does not
make the drain run back to back (without the floor, one second of a notify stream measured 882 drains). Both are tested
against a real PostgreSQL and the real worker (`OutboxDrainWorkerWakeTests`), each with the mutation that turns it red:
a failing message is not poisoned by a notify stream, and a healthy one is drained within 1.5 s of a wake.

**Where the trigger exists.** The trigger is created by the Platform migration, which also creates the table. A database
built any other way — `OutboxSchema.EnsureCreated` in a test, say — has the table and **no trigger**: the drain runs on its
interval there, which is the fallback working as designed, and a test that EXPECTS the wake has to build its database from
the migrations (the integration fixtures that use the full host do).

Measured on the A3 setup (real host, real worker, 30 samples, random phase): p50 0.01 s, p95 0.02 s, max 0.24 s,
down from 3.11 / 4.91 / 4.92 s. `LiveSignalLatencyTests` now asserts p95 ≤ 2 s.

## The gap is consumers, not delivery

Every module's events are raised, drained, and dispatched, but most event types have no
`IOutboxEventHandler`. The drainer marks an event type with no subscriber as
handled-with-no-subscriber — **deliberately, not as an error**, which is why the gap is silent.

That is a missing *consumer* per event type, not a missing dispatcher. Consequently some
cross-module reaction is still composed by DIRECT calls in the Web layer (#1904), and some feed
cells are still hand-built projections that query a module directly rather than projecting an
event. Those are migration debt onto the now-live event log, not evidence the mechanism is absent.

**To react to an event, register an `IOutboxEventHandler` for its type.** Do not add a
`SaveChangesAsync` override or an in-process post-commit dispatcher — that would fire on work that
may still roll back; the interceptor exists precisely so it cannot.

## Per-handler isolation, and what a retry still does

`OutboxDrainer` gives each subscriber of a message its own try/catch (#5262). A throwing handler no
longer denies the event to a co-subscriber registered after it, and no longer depends on registration
order for that reason — three hand-written warning comments in `Program.cs` and one self-catching
handler existed only to work around this and are gone.

**What did NOT change: `Attempts`/`LastError` still live on the message row, not on a
(message, handler) pair.** The schema-cost alternative — per-handler attempt tracking — was considered
and deliberately not built for this task; it stays available if the cost below proves too high in
practice. Two consequences follow from the message-level row:

- **A retry re-invokes every subscriber for that message, including ones that already succeeded on an
  earlier attempt.** This is not a new hazard: `IOutboxEventHandler` already contracts every handler to
  be idempotent under at-least-once delivery (ADR-0015), specifically because a worker can crash after
  handling and before stamping. A handler that cannot tolerate seeing the same event twice was already
  broken before #5262 — this only makes the "twice" case reachable by a co-subscriber's failure, not
  only by a crash.
- **After `MaxAttempts`, the row is skipped for every subscriber of that message, not only the one that
  kept failing.** A handler that succeeds on every attempt but shares a message with a permanently
  failing sibling is retried and re-marked failed `MaxAttempts` times anyway, then stops being invoked at
  all — even though it never itself failed. Its own successful work already happened (idempotently) on
  an earlier attempt, so nothing is lost, but it will not be told about this message again.

## Two drains at once: the batch is claimed, and the subscribers are idempotent anyway (#7756)

`OutboxDrainer.DrainAsync` is called by the background worker **and inline** (a booking registration, a self-service checkout, the demo seed), so two drains can overlap. Until #7756 both read the same first batch with a plain `ToListAsync`, and every message in it was delivered twice — which surfaced as a `23505` in `LeasedHostGrantOnLeaseActivatedHandler` (a Find, then an Add) and in the trial-policy audit, on the one CI node whose timing made the overlap likely.

Two mechanisms, deliberately both, because neither covers the other's case:

1. **The claim.** On PostgreSQL the batch is read `FOR UPDATE SKIP LOCKED` inside a transaction that lasts until the rows are stamped, so overlapping drains take **different** rows. Providers that cannot lock rows (SQLite in the fast gate) keep the plain read. This prevents the duplicate delivery in the ordinary case.
2. **Idempotent subscribers.** Delivery stays **at least once** — a crash after a handler ran and before the stamp commits redelivers — so a subscriber that loses an insert to a concurrent delivery of the same message must end where the winner ended. The two that failed now do: `ILeasedHostGrantRepository.TryAddAsync` answers `false` on the duplicate key (the loser then applies its change to the winner's row), and `TrialPolicyChangeAuditWriter` treats the unique index on the source message as «already recorded». **The other subscribers were not re-audited here**; the census above (#6019) is where a non-idempotent one is found.

**What the claim costs.** «In commit order» now holds **within a batch**, not across two concurrent drains: drain B may hold later rows while drain A is still handling earlier ones. Two events of one aggregate come from one transaction and land in one batch in the ordinary case; a handler that needs the strict global order must not assume it.

**What it costs the inline drains — and who must wait.** A drain no longer guarantees «my rows are handled when I return»: if the background worker holds a row (it is claimed), `DrainAsync` skips it and returns without it. Three production callers drain inline precisely because the browser's redirect can arrive before the worker's next tick (#6354) — `PublicBookingGuestRegisterEndpoints`, `SelfServiceBookingCheckout`, `EventDetailClient.RegisterAsync` — and the window in which the worker holds their row is small but real. **That is an open decision for the owner** (a bounded wait inside `DrainAsync` for rows claimed by another drain, or accepting the window), recorded on #7756; it is not made by this change. The one caller that must not guess is the seed: `DemoPeople.DrainOutboxAsync` told «no progress» from «nobody tried» by whether the rows' `Attempts` moved, and waits (bounded, 25 × 200 ms) for rows another drain holds instead of declaring itself done before the projection it needs exists.

Tests: `OutboxDrainerTests` (two overlapping drains deliver each message once; a drain that finds every row claimed handles and stamps nothing) and `RedeliveryIdempotencyTests` (the lost race against PostgreSQL's own unique violation), each red when its mechanism is removed.

## A message that reaches MaxAttempts is reported, once (#6006)

`OutboxDrainer.MaxAttempts` used to end in silence: the row stayed unhandled with `Attempts`/`LastError`
and nobody was told the event would never reach its consumers. The attempt that **crosses** the ceiling now
emits two signals, and only that attempt — a row at `MaxAttempts` is never selected again, so it is one
alert per message, not one per drain tick:

- a **`LogCritical`** naming the event type, sequence, consuming handlers, **tenant** (`platform` when the
  message has none) and the last error — the Loki-visible half, and the one a chat alert routes from;
- the counter **`flowos.outbox.poisoned`** on meter `FlowOS.Outbox`, tagged by `event_type` only (a tenant
  tag would be unbounded cardinality) — the Grafana-visible half, exported through the existing OTLP metrics
  pipeline.

The application itself does not post to the team chat; routing the log line or the counter to the
incidents/attention topic is an alert rule on the observability side. Requeueing a poisoned message is
out of scope here (#5987).

## Requeue safety — idempotency census (#6019) and the notification dedup fix (#6053)

ADR-0015 contracts every `IOutboxEventHandler` to be idempotent under at-least-once delivery, but
nobody had checked that per handler before #5987 (operator requeue of a stuck message) was designed.
#6019 read all 79 registered handlers' source (not names) and classified each. **39 are pure/internal**
(mutate this system's own aggregates only) and every one carries an explicit idempotency guard — a
unique index, an aggregate status check, or a documented no-op-on-redelivery. **40 are external-effect**
(email/SMS/Telegram/push send, or a third-party API call — Google Calendar, IndexNow); of those, **9 are
fully idempotent** (the Google/Practitioner Calendar sync handlers, the IndexNow handlers,
`AddEmailNudgeOnBookingHandler`'s InApp leg, `BeginDataExportPackageAssemblyHandler`) and **31 are not,
or only partially**.

**The dominant finding was one shared mechanism, not 31 unrelated bugs.** `NotificationRepository`'s
dedup (`ExistsForCorrelationAsync` + the `ux_notification_requests_pending_correlation` filtered unique
index) only suppresses a duplicate `NotificationRequest` while the first request for a
`(tenant, recipient, correlation, channel, template)` is still `Requested`. Once it reaches a terminal
state (`Sent`/`Failed`) the guard no longer applies — `PlatformAdminAlerter.cs:104-107` states this is
an accepted at-least-once-delivery cost ("a duplicate email, never a lost alert") for an *ordinary*
retry, where the race window is seconds wide. An **operator-initiated requeue** removes that window
entirely: it deliberately replays a handler whose row is now certainly `Sent`, often hours or days
later, turning a probabilistic duplicate into a certain one. 31 of the 79 handlers funnelled through
this one mechanism or its siblings (`RequestNotificationHandler`, `PlatformAdminAlerter`,
`OverSettledOrderHostAlertHandler`, `PaymentHostNotificationHandler`,
`SubscriptionSubjectNotificationHandler`, `PrivacyRequestResolvedNotificationHandler`). `InApp` and the
`OneShotReminderTemplates` keys were structurally exempt already (status-agnostic unique index /
sweeper-driven, not event-driven) and were never part of this gap.

**#6053 closed all 31 with one fix, shipped ahead of #5987 (which does not exist yet):**

- `OutboxMessage` gained a `WasRequeued` flag, set only by `MarkRequeued()` — a method #5987 will call
  when it resets a stuck message's `Attempts`/`HandledAtUtc` for another drain. Never set by the
  ordinary at-least-once retry path, so ordinary retry behaviour is unchanged.
- `INotificationRepository.ExistsAnyStatusForCorrelationAsync` is a status-agnostic sibling of
  `ExistsForCorrelationAsync` — mirrors what `InApp` and `OneShotReminderTemplates` already had.
- `RequestNotificationCommand.IsRequeue` (default `false`) threads the caller's intent into
  `RequestNotificationHandler`, which picks the status-agnostic check only when `IsRequeue` is true.
- All 31 handlers now pass `IsRequeue: message.WasRequeued` — directly, or through the shared
  `PlatformAdminAlerter`/`PrivacyRequestAdminAlerter`/`SubscriptionSubjectNotificationHandler` plumbing.

**A second, independent risk, now fixed (#6054):** the five `StudioAnnouncementHandlerBase`-family
Telegram handlers (`src/Web/FlowOS.Web/Telegram/` — `BookingCancelledStudioAnnouncementHandler`,
`BookingOpenedStudioAnnouncementHandler`, `ScheduleUpdatedStudioAnnouncementHandler`,
`ClassCancelledStudioAnnouncementHandler`, `SlotSeriesOpenedStudioAnnouncementHandler`) carried **no
dedup key at all** — not even the pending-only guard #6053 fixed. They re-broadcast to a studio's
Telegram group unconditionally, gated only by incidental business state (capacity, slot status) that a
requeue does not disturb. Unlike the 31 handlers above, none of them route through
`NotificationRequest` — the fan-out (`StudioAnnouncementFanOut`) calls Telegram directly — so #6053's
fix could not be extended to cover them; they needed an idempotency key from scratch, keyed on the
**outbox message id** rather than `(tenant, slot, event type)`: the message id is unique per real
event, so a second `HandleAsync` for the same id is always a replay (an ordinary at-least-once retry
or an operator requeue), while two different genuine edits of the same slot get their own ids and both
still announce. `ITelegramAnnouncementDeduplicationStore` (Telegram module, mirroring the inbound
`ITelegramDeduplicationStore`/`TelegramProcessedUpdate` shape) records one row per already-announced
message; `StudioAnnouncementFanOut.AnnounceAsync`/`AnnounceSeriesAsync` check it before doing anything
and record it right before the send loop — matching the handlers' existing catch-log-continue contract,
where "attempted" and "sent" are already the same fact (a Telegram failure is swallowed, never retried
at this level).

**#6053 and #6054 both close the gap #5987 (operator requeue) depends on** (#6054 in review as of this
writing — check its own status before relying on it being live). Full per-handler table (all 79, with
the specific guard or gap cited per handler) is recorded on #6019's own report; not duplicated here to
avoid a second copy going stale.

Not independently verified in the census: `OperatorAuditTrail`'s own write path on replay (low risk —
append-only audit log, not a customer-facing send) and the downstream email/SMS/Telegram send workers'
own send-once guarantee below the `NotificationRequest` row (the analysis relies on the row itself
being the unit of "did we send", which is what the outbox handlers' own code asserts but was not
independently traced past that point).

## Measure, do not read

**Do not trust a count written anywhere, including here.** Run the census. The figure has been
wrong in this project more than once, and it does not decay slowly: it more than doubled overnight
(2026-08-11) while #3847 wired the payment outcomes.

**Superseded — a historical figure, do not quote it.** No count is kept in this document; run the census command above for a current one. The runs below are kept for their method and their controls only.

Last run 2026-11-10 (#9975): **231 consumers over 110 event types** (controls held: 231 rows against 231
registrations, nothing `UNRESOLVED`; the count is about 150 above the 2026-09-21 run's, and this run did not
investigate why, so do not read a trend into the two numbers). The reason for the run:
`SubjectHidingChanged`, which had a producer and **no consumer** (baseline G3), now has **two** — Practitioner and
Scheduling (`SubjectHidingChangedPractitionerHandler`, `SubjectHidingChangedSchedulingHandler`, each feeding its own
local hidden-actors projection, `docs/domain/read-models.md`). **The control caught a defect on the way:** the first
version registered both handlers by factory (`AddScoped<IOutboxEventHandler>(sp => …)`), and the census read **229
rows against 231 registrations** with no `SubjectHidingChanged` row — the command starts from the two-argument form
and cannot see a handler registered any other way. They are now registered in the form it counts. **A consumer
registered by factory is one this census cannot count**, so register in the two-argument form, or extend the command
first.

Last run 2026-09-21 (#5971): **79 consumers over 45 event types** (controls held: 79 rows against 79
registrations, nothing `UNRESOLVED`). The defined-event-type count and the per-module split were **not**
re-measured in that run; the 2026-09-14 figures below remain the last full measurement. #5971 added two of the
consumers — `LegalDocumentPublishedAuditHandler` and `PractitionerProfileSuspendedAuditHandler` (the latter retired with the status, #12185), both Web-layer
bridges that turn an operator's change in another module into an operator audit trail entry.

Previous full run 2026-09-14 (#5633): **70 consumers over 38 event types**, and **38 of the 187** event types
defined under `src/Modules/*/**/Domain/**/Events/` are consumed — still roughly four in five reach the
outbox and are acted on by nobody. By source module: Payments 26, Platform 14, Scheduling 11, Booking
9, Practitioner 3, Notifications 2, Leasing 2, Attendance 2, Memberships 1. The prior run (2026-08-29,
#4701) read 68 consumers over 191 defined types — consumers grew by 2 (Payments +1, Booking +1) and
the defined-type count dropped by 4 between the two runs; neither is investigated here, both are
exactly what the census exists to catch rather than let stand. Payments spans every terminal outcome
(`PaymentCompleted`/`Accepted`/`Failed`/`Expired`, their Monobank and POS twins, `OrderVoided`,
`PaymentAbandonmentLapsed`); the busiest single event is still `ScheduleCreated` at 5 consumers.
Platform events have consumers at all only since #3727 (`ConversionLeadCaptured`) and #3883 (the four
privacy events, the first pair addressed to *a role* rather than to a person).

```bash
# Start from the REGISTRATIONS, not from the files: an abstract base (MembershipPurchaseCancellationHandler)
# declares EventType without answering it, and a file that merely mentions IOutboxEventHandler in a comment
# is not a consumer. Reading files instead printed a blank for both and ran the next name onto the same line.
grep -oP 'AddScoped<IOutboxEventHandler,\s*\K[^>]+' src/Web/FlowOS.Web/Program.cs | sed 's/.*\.//' |
  while read -r c; do
    f=$(grep -rl "class $c\b" src/Web --include=*.cs | head -1)
    # tr: the declaration may wrap across two lines. Both forms: typeof(X).FullName! and the older "literal".
    et=$(tr '\n' ' ' < "$f" | grep -oP 'EventType\s*=>\s*(?:typeof\(\K[^)]+|"\K[^"]+)' | head -1)
    printf '%-56s %s\n' "$c" "${et##*.}"          # short name; drop ##*. to see the full namespace
    [ -z "$et" ] && printf '%-56s UNRESOLVED\n' "$c" >&2
  done | sort -k2
# Controls, both of which must hold before you trust the output:
#   no row is blank and nothing is written to stderr  ->  the extraction still matches the code
#   row count == grep -c 'AddScoped<IOutboxEventHandler' src/Web/FlowOS.Web/Program.cs
```

Swap the extraction for `typeof\(FlowOS\.Modules\.\K[A-Za-z]+` to get the per-module split.

### Why the command prints `UNRESOLVED` (#4701)

Its first version extracted the event type from a string literal, `EventType => "…"`. Handlers
migrated to `EventType => typeof(…).FullName!` and the literal form reached **zero** occurrences —
at which point the command still ran, still exited 0, and still printed one row per handler, with an
**empty** second column for all 68.

A blank column is not a small defect here: it is the *stale number* the census exists to prevent,
produced by the instrument written to prevent it. So the version above matches both forms, joins the
file onto one line (four `Subscription*NotificationHandler` classes wrap `EventType =>` and its
`typeof(…)` across two lines), and — the part that actually matters — prints `UNRESOLVED` instead of
a blank. **If any row says `UNRESOLVED`, the finding is that the command is broken**, not that a
handler lacks an event type.

## The search that finds nothing

**`IOutboxEventHandler` is NOT generic.** It declares a `string EventType`, so a search for
`IOutboxEventHandler<T>` finds nothing — and that zero looks exactly like "no subscribers exist".
It cost three people a false start on #3639. Enumerate the implementers and read their `EventType`.
