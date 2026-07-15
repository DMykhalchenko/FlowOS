# Scheduling Wizard & Event Calendar Experience

Trace IDs: TRC-SCHEDULING-UX-001, TRC-EVENT-CALENDAR-001
Related: #351, #321, #335
Depends on: `docs/architecture/domain/scheduling-booking-blueprint.md`, `docs/ui/blueprints/booking-flow-waitlist-availability.md`, `docs/ui/blueprints/calendar-hoteling-spec.md`, `docs/ui/blueprints/telegram-experience.md`

---

## ⚠ Reconciliation — 2026-07-16 (epic #2845)

This blueprint predates the **feed-first IA** (page-canon §6; feed-is-home #2230) and its domain tables predate the scheduling domain's growth. A plan-first reconciliation against current code found most of Part A superseded. Read this before treating any section below as buildable:

- **Part A — the guided 8-step wizard is SUPERSEDED. Do NOT build it.** The authenticated discovery→book journey shipped as the **feed**: `/me/feed` → `EventDetail` sheet (`/me/event/{slotId}`) → one-tap book with a pay-timing choice. A step-sequenced discovery→service→instructor→…→confirm wizard would *contradict* the shipped canon, not extend it. Part A is retained below as the historical UX record only.
- **The domain tables (§ Domain grounding) are STALE.** `ScheduleSlot` now carries `HallId` (required — the Room/Space equivalent, #2530/#2534), `InstructorId` (+ a `StudioInstructor` roster, #2825), `RecurrenceGroupId`, `Discipline` (required, #2507), `PriceKopecks`, `Description`, `CoverImageUrl`. Only `ClassType` is genuinely absent. The "wizard degrades to date/time+capacity" premise is obsolete.
- **Telegram diverged.** Booking is native **in-channel** (`TelegramBookingAdapter`), not a deep-link into a Web wizard. §B.4's handoff contract describes a path that was not taken.
- **Open question O-1 (routes) is settled by the feed canon** — the authenticated surface is `/me/feed` + `/discover` + `/me/event/{slotId}`; `/s/{slug}/…` remains the *public/marketing* surface only.

**What survives as live, unbuilt value** (scoped under epic #2845):
1. **Part B — the public event calendar** (#2846). `/s/{slug}/classes` (`StudioClassesPage`) is still a flat date-grouped list; upgrading it to agenda/week/month tenant-branded discovery is real and does not conflict with the feed (it is the anonymous public surface).
2. **Reschedule** (#2847) — A.5's cancel-then-rebook orchestration; never built, genuine user value.

## Purpose

Define the **guided scheduling wizard** (the client-facing, step-sequenced flow that takes a visitor from "I want to attend something" to a confirmed booking) and the **public event calendar** (the discovery surface that lets a visitor browse what is on) for FlowOS.

This document is a UX contract that downstream Blazor implementation tasks consume. It defines step order, branching, state persistence, availability behaviour, calendar views, mobile behaviour, and the Telegram → Web handoff. It does **not** restate booking/waitlist state messaging or the admin/practitioner calendars — those are owned elsewhere (see the seam below).

### Scope seam — what this doc owns vs. defers

| Concern | Owner |
|---|---|
| **Wizard step sequencing, branching, back-navigation, state persistence** | **This doc** |
| **Public/student event calendar (discovery)** | **This doc** |
| **Rescheduling flow (cancel + rebook composite)** | **This doc** |
| **Telegram → Web handoff into the wizard** | **This doc** (contract); conversational UX in `telegram-experience.md` |
| Booking / waitlist / cancellation **state messaging and copy** | `booking-flow-waitlist-availability.md` (TRC-UI-BOOKING-FLOW-001) |
| Admin & practitioner **internal calendars**, hoteling tiles, slot detail/roster | `calendar-hoteling-spec.md` (TRC-UI-CALENDAR-001) |
| Backend contracts (commands, queries, events, invariants) | `scheduling-booking-blueprint.md` (TRC-BOOKING-BACKEND-001) |

When a wizard step needs a booking/waitlist/cancellation state, it **references** the booking doc's surface rather than re-specifying it.

---

## Domain grounding (do not invent entities)

The wizard and calendar read only existing application-layer contracts. The table separates what the **code implements today** from what the **backend blueprint plans** — the wizard must degrade gracefully across that line.

### Implemented today (`src/Modules/Scheduling`, `src/Modules/Booking`)

> **⚠ STALE (see Reconciliation banner).** The tables below are as-written for #351. Current reality: `ScheduleSlot` also has `HallId` (required), `InstructorId`, `RecurrenceGroupId`, `Discipline` (required), `PriceKopecks`, `Description`, `CoverImageUrl`; the command/query set is much larger (feed queries, recurring schedules, halls, cross-tenant client bookings). Only `ClassType` remains genuinely absent from the "Planned" table.

| Element | Detail |
|---|---|
| Aggregate `ScheduleSlot` | Fields: `Title` (≤120), `TimeRange(StartUtc,EndUtc)`, `Capacity` (>0), `Status` ∈ {`Draft`,`BookingOpen`,`Cancelled`}. **No** class-type, instructor, or location field. |
| Aggregate `Booking` | `Status` ∈ {`Requested`,`Confirmed`,`Cancelled`}; cancellation-window enforced. |
| Aggregate `WaitlistEntry` | `Status` ∈ {`Queued`,`Promoted`,`Removed`}; FIFO `Position`. |
| Commands | `CreateScheduleSlotCommand`, `OpenSlotForBookingCommand`, `CancelSlotCommand`, `CreateBookingCommand`, `CancelBookingCommand`, `JoinWaitlistCommand`, `LeaveWaitlistCommand`, `PromoteFromWaitlistCommand`. |
| Queries | `GetAvailableSlotsQuery`, `GetCalendarProjectionQuery`, `GetClassAvailabilityQuery`, `GetPractitionerCalendarQuery`, `GetTenantScheduleQuery`, `GetClientBookingsQuery`, `GetClientWaitlistEntryQuery`, `GetWaitlistPositionQuery`. |
| Events | `ScheduleCreated`, `BookingOpened`, `ClassCancelled`, `BookingCreated`, `BookingConfirmed`, `BookingCancelled`, `WaitlistEntryCreated`, `WaitlistPromoted`. |
| Public read endpoints | `GET /public/{tenantSlug}/slots?from&to`, `GET /public/{tenantSlug}/slots/{id}`, `GET /public/{tenantSlug}/calendar?from&to`, `POST /public/{tenantSlug}/book/{slotId}` (auth). |
| Error keys | `schedule.capacity_invalid`, `schedule.class_cancelled`, `booking.class_is_full`, `booking.duplicate_active_booking`, `booking.cancellation_window_expired`, `booking.not_found`, `tenant.suspended`. |

### Planned (blueprinted, not yet in code)

| Element | Source | Wizard impact |
|---|---|---|
| `ClassType` (named studio activity) | blueprint §Ubiquitous Language, §10 `ClassTypeId` | Backs the **Service** step. Absent today → step skipped. |
| Instructor as a first-class, selectable entity on a slot | blueprint §10 `InstructorId`; `scheduling.slot_time_conflict` | Backs the **Instructor** step. The slot has no instructor field in code yet. |
| `Room`/`Space` / location | blueprint §6 ("Instructor or room already booked"); `calendar-hoteling-spec.md` explicitly states **no `Room` entity** | Backs the **Location** step. Absent today → step skipped; hoteling is at studio+slot level only. |
| Recurring events (`RecurrenceGroupId`) | blueprint §2.1 | Calendar may show a recurring badge later; not required now. |

**Rule:** every wizard step declares whether it is backed by an implemented contract. Steps backed only by planned domain are specified here for forward-compatibility but render **only** when the backing data exists — the wizard never shows an empty or fake selector.

### Tenant rules

All wizard and calendar reads are tenant-scoped. Public surfaces resolve the tenant by slug/host before any read (`/public/{tenantSlug}/…`). The authenticated booking action carries client identity. Cross-tenant slot/booking access is forbidden (blueprint §7).

---

## Part A — The guided scheduling wizard

> **⚠ SUPERSEDED — do not build (see Reconciliation banner above).** The feed-first model replaced this wizard: `/me/feed` → `EventDetail` → one-tap book. This part is kept as the historical UX record; the reschedule sub-flow (A.5) is the one piece carried forward, as #2847.

### A.1 Principles

1. **Linear but skippable.** The wizard presents a canonical step order, but any step whose backing data is absent or whose choice is unambiguous (one option) is auto-resolved and skipped. The user never confirms a single-option selector.
2. **Filter-narrowing, not branching paths.** Each selection step narrows the candidate slot set; it does not change which steps follow. Reaching availability is always possible by skipping optional filters.
3. **Intent preserved across auth.** A visitor can build a selection while anonymous; the booking action triggers sign-in/registration (see `authentication-authorization.md`) and returns to the **same** wizard state. Selection survives the auth round-trip.
4. **Back-navigation is non-destructive.** Moving back keeps later selections where still valid; an invalidated later selection is cleared with a visible notice, never silently.
5. **Server is the authority.** Availability and capacity are re-checked at the confirmation step; the wizard treats its earlier reads as hints, not guarantees (the booking doc owns the `booking.class_is_full` → waitlist recovery).
6. **Graceful degradation.** With only today's domain, the wizard collapses to: discover → pick a slot (date/time + capacity) → confirm. As `ClassType`/`Instructor`/`Room` land, the corresponding steps light up with no redesign.

### A.2 Step model

| # | Step | Purpose | Backed by | Status | Skip rule |
|---|------|---------|-----------|--------|-----------|
| 0 | **Discovery / entry** | Land the visitor in the flow from calendar, class list, deep link, or Telegram | `GetCalendarProjectionQuery`, public calendar/slots | Implemented | n/a (always present) |
| 1 | **Service (class type)** | Choose what activity | `ClassType` + filtered `GetAvailableSlotsQuery` | Planned | Skipped while no `ClassType`; or when only one type matches |
| 2 | **Instructor** | Choose who teaches | Instructor-on-slot + availability | Planned | Skipped while slots have no instructor; or single match |
| 3 | **Location** | Choose where | `Room`/studio + availability | Planned | Skipped (no `Room` entity); single studio context |
| 4 | **Date / date range** | Choose when | `GetCalendarProjectionQuery`, `GetAvailableSlotsQuery(from,to)` | Implemented | Defaults to "next available"; never blocks |
| 5 | **Availability search** | Show matching open slots | `GetAvailableSlotsQuery`, `GetClassAvailabilityQuery` | Implemented | n/a |
| 6 | **Capacity display** | Show spots-left / full / waitlist state per candidate | `GetClassAvailabilityQuery` (`Capacity`,`BookedCount`,`IsOpen`) | Implemented | n/a |
| 7 | **Book / waitlist branch** | Reserve a spot or join the queue | `CreateBookingCommand` / `JoinWaitlistCommand` | Implemented | n/a |
| 8 | **Confirmation** | Review + commit; re-check availability | booking doc's confirmation surface | Implemented | n/a |

Cancellation and rescheduling are **post-booking** flows (A.5), entered from booking history/detail, not part of the forward wizard.

### A.3 Flow

```
        ┌──────────────┐
        │ 0 Discovery  │  (calendar · class list · deep link · Telegram)
        └──────┬───────┘
               │
   ┌───────────▼─────────────── optional filters (auto-skip when unbacked/single) ┐
   │  1 Service → 2 Instructor → 3 Location → 4 Date                               │
   └───────────┬──────────────────────────────────────────────────────────────────┘
               │ (narrowed candidate set)
        ┌──────▼───────┐
        │ 5 Availability│  list/agenda of matching open slots
        └──────┬───────┘
        ┌──────▼───────┐
        │ 6 Capacity   │  per slot: spots-left │ full │ waitlist-open │ cancelled
        └──────┬───────┘
        ┌──────▼───────────────┐
        │ 7 Book ── full? ──────┼─▶ Join waitlist ─▶ waitlist position (booking doc)
        └──────┬────────────────┘
        ┌──────▼───────┐
        │ 8 Confirm    │  re-check → CreateBookingCommand → confirmed
        └──────────────┘   (errors: class_is_full → waitlist; duplicate → existing booking;
                            membership/payment recovery → booking doc)
```

### A.4 Wizard state

- **State shape:** `{ classTypeId?, instructorId?, locationId?, dateRange?, slotId? }` — all optional; only `slotId` is required to reach confirmation.
- **Persistence:** held in the navigation/session layer so it survives the sign-in round-trip and a single refresh. Not persisted server-side (no aggregate); abandoning the wizard creates nothing.
- **Resumption:** a deep link may pre-seed any subset (e.g. Telegram passes `slotId`; a class-list card passes `classTypeId`). Pre-seeded steps render as confirmed-but-editable summaries.
- **Validation on resume/back:** if a pre-seeded or earlier selection no longer yields open slots (slot cancelled, now full, range empty), the wizard surfaces a non-blocking notice and drops to the nearest valid step.

### A.5 Cancellation and rescheduling

**Cancellation** entry: booking detail/history (`/me/bookings`). The window messaging, disabled states, and copy are owned by `booking-flow-waitlist-availability.md` (Cancellation Window Messaging). This doc only places the entry point and the post-cancel return (back to calendar/history with updated state).

**Rescheduling** is a composite, not a domain command — there is no `RescheduleBookingCommand`. Define it as an orchestrated **cancel-then-rebook**:

1. From a confirmed booking, "Reschedule" opens the wizard **pre-seeded** with the original slot's filters (class type/instructor/location when available) and the **booking held**.
2. The user selects a new slot through steps 4–6.
3. On confirm: `CreateBookingCommand` for the new slot **first**; only on success, `CancelBookingCommand` on the original (ordering avoids losing the spot if the new booking fails).
4. If the new slot is full, offer waitlist for it **without** cancelling the original; the user keeps the original until a real new booking exists.
5. Failure of the new booking leaves the original intact and surfaces recovery.

> Open question (O-2): whether rescheduling should bypass the cancellation window for the original. Pending policy decision — see Open Questions.

---

## Part B — Event calendar experience

The **internal** (admin/practitioner) calendars — day/week/month, hoteling tiles, slot detail — are fully specified in `calendar-hoteling-spec.md` and are **not** re-specified here. This part defines the **public/student event calendar**, which that doc leaves to discovery.

### B.1 Public event calendar (discovery)

Route: `/s/{slug}/classes` (existing `StudioClassesPage`) — extended from a flat list into a calendar-capable discovery surface.

Backed by `GET /public/{tenantSlug}/calendar?from&to` (and `…/slots` for the list fallback). Anonymous, tenant-resolved by slug. No mutation.

| View | Content | Notes |
|---|---|---|
| **Agenda / list** (default) | Chronological open slots: title, date/time, capacity indicator, book affordance | Default on mobile and as the no-JS-heavy fallback |
| **Week** | 7-day columns, slot blocks with capacity dot | Default on desktop |
| **Month** | Day cells with count + load summary ("3 classes"), density indicator; tap day → that day's agenda | Mirrors the internal month view's density model for consistency |

Shared component language with the internal calendar (`calendar-hoteling-spec.md` Part B), but **public-branded** (tenant brand, no Radzen, no admin chrome). A slot block/card is the wizard's **step 0 → 5 entry**: selecting it deep-links into the wizard pre-seeded with that `slotId`.

Capacity indicator states (text + colour, never colour alone): `Spots left`, `Filling up`, `Full · join waitlist`, `Cancelled` (not bookable).

### B.2 Relationship to internal calendars

| Calendar | Route | Scope | Owner |
|---|---|---|---|
| Public event calendar | `/s/{slug}/classes` | Tenant (by slug), anonymous | **This doc** |
| Studio internal | `/admin/schedule` | Tenant, role-gated | `calendar-hoteling-spec.md` |
| Practitioner cross-studio | `/practitioner/schedule` | Platform, own sessions | `calendar-hoteling-spec.md` |

All three read `GetCalendarProjectionQuery` / public calendar projection — one read model, three scopes. Public exposure of "view calendar" is unauthenticated per blueprint §9.

### B.3 Mobile behaviour

- Public calendar defaults to **agenda/list**; week/month collapse to scrollable agenda.
- Slot card shows the primary book affordance without hover; touch targets ≥ 44px.
- The wizard is single-step-per-screen on mobile with a visible progress indicator and a persistent "candidates: N" count; skipped steps don't appear.
- Reduced-motion: no view-transition or step-slide animation (consistent with `accessibility-responsive.md` and the landing page's reduced-motion stance).

### B.4 Telegram handoff

Telegram is a client channel adapter (`docs/architecture/telegram-bot-runtime.md`); conversational UX lives in `telegram-experience.md`. This doc defines the **handoff contract** into the Web wizard:

- Commands like `/today` and class browsing list open slots via the same queries (`GetAvailableSlotsQuery`, `GetClassAvailabilityQuery`).
- A "Book" affordance in Telegram **deep-links to the Web wizard** pre-seeded with `slotId` (and tenant context), landing the user at **step 6/7** (capacity → book) rather than re-walking discovery.
- Multi-step, auth-sensitive, or payment/membership-gated actions **always** hand off to Web (per `telegram-experience.md`); Telegram does not host the confirmation step.
- After Web confirmation, the client returns to Telegram via the existing notification path (booking confirmation), not a custom redirect.

---

## Cross-cutting

### Accessibility & responsive

- Availability/capacity uses text + colour, never colour alone; queue position reads as a full sentence (defer to `booking-flow-waitlist-availability.md` and `accessibility-responsive.md`).
- Wizard steps are keyboard-navigable; focus moves to the new step heading on advance; the progress indicator is announced.
- Month-cell density is screen-reader-readable as a sentence ("June 14, 3 classes").
- Every CTA leads somewhere — a full slot offers waitlist, never a dead end (mirrors the landing/blueprint no-dead-end rule).

### Domain boundaries

- Calendar and wizard read projections/queries only; they never join Scheduling↔Booking at the database (blueprint §8).
- The wizard issues existing application commands; it never touches aggregates directly and adds no business rules (UI calls contracts).
- Rescheduling is orchestration over existing commands, not a new domain operation.

---

## New / changed routes (reconcile into IA + page map)

| Route | Change | Note |
|---|---|---|
| `/s/{slug}/classes` | Extend | Flat list → calendar-capable public discovery (agenda/week/month) |
| `/s/{slug}/book/{slotId}` | Reframe | Becomes the wizard's confirmation surface (step 8), pre-seeded by `slotId` |
| Wizard container | New (within public/client area) | Holds steps 1–8; exact path to reconcile with `ui-page-map-and-plan.md` and `information-architecture.md` |

Reconcile these with `docs/ui/ui-page-map-and-plan.md` and `docs/product/information-architecture.md`. Note the route divergence between `booking-flow-waitlist-availability.md` (`/book`, `/app/bookings/*`) and the implemented public routes (`/s/{slug}/…`); a single canonical route set should be settled when implementation starts (Open question O-1).

---

## Follow-up implementation tasks (derivable)

1. **Public calendar views** over `GET /public/{tenantSlug}/calendar` — agenda (default), week, month; tenant-branded, no Radzen.
2. **Wizard container + step framework** (state shape A.4, skip rules A.2) with single-step-per-screen mobile mode and progress indicator.
3. **Capacity/availability step** binding `GetClassAvailabilityQuery` with the text+colour indicator set.
4. **Book/waitlist branch + confirmation** reusing the booking doc's confirmation surface and error recovery (`class_is_full` → waitlist, `duplicate_active_booking` → existing booking).
5. **Rescheduling orchestration** (cancel-then-rebook, new-booking-first ordering) — pending policy O-2.
6. **Telegram deep-link handoff** into the wizard at step 6/7 with `slotId` + tenant context.
7. **Domain extensions to light up filter steps** (separate Scheduling tasks, gated on product priority):
   - Add `ClassType` to Scheduling → enables the Service step.
   - Add instructor reference on `ScheduleSlot` → enables the Instructor step and `scheduling.slot_time_conflict`.
   - Add `Room`/location (if pursued) → enables the Location step.
8. **Component tests**: step skip/auto-resolve logic, intent-survives-auth, back-nav invalidation notice, capacity state rendering, reschedule new-first ordering, reduced-motion.
9. **IA/page-map reconciliation** of routes (O-1).

---

## Open questions

- **O-1 (routes):** Canonical public/client route set — `/s/{slug}/…` (implemented) vs. `/book`, `/app/bookings/*` (booking doc). Settle before wizard implementation.
- **O-2 (reschedule policy):** Does rescheduling waive the original booking's cancellation window? Policy decision needed (Booking context, `policies.md`).
- **O-3 (filter steps priority):** Product priority/order for landing `ClassType`, instructor-on-slot, and `Room` — these gate steps 1–3 and several discovery filters.
- **O-4 (recurrence):** Whether the public calendar surfaces recurring-event grouping (`RecurrenceGroupId`) in the first implementation or treats occurrences independently.

---

## References

- `docs/architecture/domain/scheduling-booking-blueprint.md` — backend contracts, workflows, planned `ClassType`/`InstructorId`/`Room`
- `docs/ui/blueprints/booking-flow-waitlist-availability.md` — booking/waitlist/cancellation surfaces and copy
- `docs/ui/blueprints/calendar-hoteling-spec.md` — admin/practitioner calendars, hoteling, slot detail
- `docs/ui/blueprints/telegram-experience.md` — Telegram conversational UX and handoff stance
- `docs/ui/contracts/accessibility-responsive.md` — accessibility & responsive baseline
- `docs/domain/invariants.md` — INV-SCH/BKG rules
- `docs/product/information-architecture.md`, `docs/ui/ui-page-map-and-plan.md` — route reconciliation targets
