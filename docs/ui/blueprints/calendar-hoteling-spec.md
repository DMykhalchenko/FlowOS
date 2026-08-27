# Calendar & Hoteling UX Spec

Trace ID: TRC-UI-CALENDAR-001
Related: TRC-BOOKING-BACKEND-001, TRC-PRACTITIONER-FIRST-001, TRC-UI-SYSTEM-001
Depends on: scheduling-booking-blueprint.md, booking-flow-waitlist-availability.md

---

## Scope note (#4553) — this "hoteling" is not DEC-094's

**DEC-094** (`docs/domain/decision-log.md`) later ratified a different, unrelated sense of the same
word: the practitioner as customer, the event's owner (not the venue) taking the payment, and rent as
a fixed per-slot charge between two parties. This document predates that decision (last touched by
#3810) and never uses "hoteling" in that sense — across its 243 lines, event ownership, payment, rent
and grants appear zero times. It is scoped to the **calendar-tile** sense only: a grid of studio
tiles in a calendar view. For DEC-094's ownership model as it reaches the UI, see
`docs/ui/pages/admin/schedule/new/spec.md` (event ownership, rule 2), the public booking page spec
(seller/PRRO, rule 6), and `docs/ui/pages/practitioner/settings/spec.md` (entitlement subject, rule 7).
Do not read this document as describing who owns an event or who gets paid.

**Rule 5 (hall rent) has NO UI surface, in this milestone or any other planned one, and this is a
statement, not a gap left open.** DEC-094 rule 5 makes rent a fixed per-slot charge between the event
owner and the venue that FlowOS "merely records" — a real bounded context (teacher→studio settlement
for hall time), and a sweep of `src/Modules` for it returns nothing (decision log, item 5). Epic
#4542's own #4547 designs the domain context with **no UI slice at all**, and no other child of that
epic claims one either. So: no page, no component, no mockup exists or is proposed for rent by this
Feature — a future Feature that gives rent a surface starts from the domain design in #4547 and its
own canon spec, not from anything in this document, which has never modelled money.

## Purpose

Define the calendar (day/week/month) and the hoteling space-tile view for both
the studio admin and the practitioner, with navigation to participant detail and
participant interaction.

Two endpoints, two domains, one shared component language:
- **`/admin/schedule`** — studio, tenant-scoped: all sessions in the studio's space.
- **`/practitioner/schedule`** — practitioner, platform-scoped, cross-studio: the
  practitioner's own sessions across every studio they collaborate with.

---

## Domain grounding (do not invent entities)

From `scheduling-booking-blueprint.md` and `invariants.md`:
- Entities that exist: `ClassType`, `Schedule`, `ScheduleSlot` (start/end,
  capacity, instructor), `Booking`, `WaitlistEntry`, `AttendanceRecord`.
- `Calendar Projection` is the defined read model for date-range views — it backs
  all three calendar views.
- Instructor↔slot link exists; `scheduling.slot_time_conflict` proves the system
  tracks instructor occupancy across slots → basis for the cross-studio
  practitioner calendar.
- `StudioCollaboration` (practitioner-infrastructure-spec) links a practitioner
  to studios → basis for hoteling tiles.

**There is NO `Room`/`Space` entity.** Hoteling operates at the **studio + slot**
level, not physical rooms. A tile = a studio (a container of slots), not a set of
rooms. If a `Room` aggregate is added later, the tile extends; this spec must not
require it.

---

## Part A — Hoteling space tiles

### Concept

A grid of equal tiles, one per studio the actor relates to. Studios and
practitioners are **partners, not a hierarchy** — tiles are structurally
identical for all roles; only the **indicators and quick actions differ by role**
(role-scoped query fills the same component). This honors the Constitution
(practitioner-first re: lock-in and ownership) without diminishing studio owners
in the UI.

### Where it lives

| Actor | Route | What the tile grid means |
|-------|-------|--------------------------|
| Practitioner | `/practitioner/spaces` | Studios I collaborate with — where I can take/teach slots |
| Studio owner/admin | `/admin/spaces` (or admin home) | My space(s) and their utilization |
| Student | `/classes` (discovery) | Studios with classes; tiles lead to practitioners, not the studio |

Discovery for students keeps the practitioner accent: a studio tile lists/leads to
the practitioners teaching there; clicking surfaces people, not the venue.

### SpaceTile — one component, role-aware slots

Identical structure for every role. Each region is filled by a role-scoped query.

```
┌────────────────────────────────┐
│ [studio mark]  Studio Name      │   ← title (same for all)
│                location · type  │
├────────────────────────────────┤
│ [availability indicator]        │   ← slot 1: availability
│ [people / load indicator]       │   ← slot 2: people metric
│ [role-specific metric]          │   ← slot 3: role metric
├────────────────────────────────┤
│ [quick action]  [quick action]  │   ← role quick actions
└────────────────────────────────┘
```

Role-aware fill:

| Tile region | Practitioner sees | Studio owner sees | Student sees |
|-------------|-------------------|-------------------|--------------|
| Availability | open slots I can take/teach | overall space utilization | are there classes |
| People metric | how many booked on my sessions here | total bookings/load across all sessions | spots free |
| Role metric | my occupancy / earnings here (private) | utilization %, who teaches here | featured practitioners |
| Quick actions | "View my schedule", "Take a slot" | "Open schedule", "Manage slots" | "See classes", "View practitioners" |

Indicator rules (washi, ui-system-spec §3.2):
- Availability/load = text + colour, never colour alone. `--take` available,
  `--ouchre` filling up, `--sumi-3` none/closed.
- People metric uses `--num` font.
- Private practitioner metrics (earnings) never shown to other roles — §7-style
  privacy: each actor sees only their own private numbers.

### Quick actions

Per the chosen set:
- Practitioner: **View my schedule** (→ `/practitioner/schedule` filtered to studio),
  **Take a slot** (open available slot → booking/instructor-assignment flow).
- Studio: **Open schedule** (→ `/admin/schedule`), **Manage slots** (create/publish).
- Student: **See classes** (→ studio's class list), **View practitioners** (people).

Notifications are a planned extension point on tiles/participant actions (e.g.
"notify booked clients"), not implemented now — leave the affordance slot.

---

## Part B — Calendar (day / week / month)

Both `/admin/schedule` and `/practitioner/schedule` provide all three views.
Backed by `GetCalendarProjectionQuery` (date-range read model).

### View switcher
Segmented control (FlowSegmentedControl): Day · Week · Month. Plus a list
fallback (the existing slot-list). Default: Week on desktop, Day on mobile.

### Day view
- Time-axis column, slots as blocks positioned by start/end.
- Each block: class name, time, instructor (studio view) or studio (practitioner
  view), capacity indicator (booked/total), availability colour.
- Tap/click block → slot detail (Part C).

### Week view
- 7 day columns × time axis. Slot blocks per day.
- Compact block: class name + capacity dot. Hover/tap reveals detail affordance.
- Cross-studio (practitioner): blocks colour-keyed or labelled by studio so the
  practitioner sees where each session is.

### Month view
- Calendar grid; each day cell shows count + load summary (e.g. "3 classes ·
  28 booked") and a density indicator, not full blocks.
- Tap day → Day view for that date.

### Scoping
- `/admin/schedule`: tenant-scoped, all instructors in the studio. Studio roles
  (Owner/Admin/Receptionist/Instructor) per existing blueprint. Instructor may
  default-filter to own sessions.
- `/practitioner/schedule`: platform-scoped, the practitioner's sessions across
  all collaborating studios. No tenant chrome; studio shown per block.

### States
loading (shell + calendar skeleton); empty (range has no sessions; studio admins
get "create session"); partial failure (render loaded slots, mark others
unavailable); forbidden (permission-safe, no data); tenant unavailable (studio
view blocks mutation).

---

## Part C — Slot detail & participant interaction

Reuses the slot-detail surface from `booking-flow-waitlist-availability.md`
(Admin archetype). Entry from any calendar view or hoteling quick action.

Route: `/admin/schedule/{slotId}` (studio) ·
`/practitioner/schedule/{slotId}` (practitioner, own sessions only).

### Shows
- Slot summary: class, time, studio (practitioner view), instructor (studio view),
  capacity (booked/total), availability state.
- **Participant roster**: confirmed bookings — client name, attendance state,
  contact affordance, membership-eligibility note where relevant.
- Waitlist queue: FIFO, position, eligibility (read; promote via contract).

### Participant interaction (current scope)
View + operations:
- Mark attendance (`AttendanceRecord`; INV-ATT-001/002 respected).
- Cancel a participant's booking (reason + cancellation-window context;
  INV-BKG-004).
- Promote first eligible waitlist entry (through application contract; INV-BKG-005).
- Remove waitlist entry (confirmation naming client + class).

Permission: studio roles act on studio sessions; practitioner acts on **own**
sessions. Server is final authority; UI hides/disables unauthorized actions.

### Participant interaction (planned — Notifications, not now)
Leave affordance slots for: message a participant, message the whole roster
(class-wide notice). These route through the Notifications module when built
(context-map: CRM/Booking → Notifications). Do not implement messaging here;
reserve the UI placement and label.

---

## Cross-cutting

### Archetypes
- `/admin/*` calendar & detail → Admin archetype (ui-system-spec §4.3),
  desktop-first, must not break on tablet/mobile (drawer, day-view default).
- `/practitioner/*` → Admin-variant archetype, tablet/laptop primary.
- `/classes` hoteling discovery (student) → Tenant-Mobile (§4.1).

### Accessibility / responsive
- Calendar blocks: availability via text + colour. Keyboard navigable
  (arrow between slots, enter to open).
- Month density readable by screen reader as a sentence ("June 14, 3 classes,
  28 booked").
- Mobile: day view default; week/month collapse to scrollable/agenda list.
- Touch targets ≥ 44px; quick actions visible without hover.
- Reduced-motion: no view-transition animation.

### Domain boundaries
- Calendar reads `Calendar Projection` only; never joins Scheduling↔Booking at DB.
- Practitioner cross-studio view is a platform-scoped projection; no tenant filter
  on practitioner-owned data, studio shown as label not via tenant chrome.
- Participant operations go through existing application contracts (commands), not
  direct aggregate access.

---

## New routes introduced (reconcile into IA + page map)

| Route | Owner | Note |
|-------|-------|------|
| `/practitioner/schedule` | practitioner | NEW — cross-studio calendar |
| `/practitioner/schedule/{slotId}` | practitioner | NEW — own slot detail |
| `/practitioner/spaces` | practitioner | NEW — hoteling tiles |
| `/admin/spaces` | studio | NEW (or fold into admin home) — space tiles |

Add these to `ui-page-map-and-plan.md` (Practitioner + Admin epics) and reconcile
`information-architecture.md`.

---

## Follow-up tasks
- Add `GetSpaceTilesQuery` (role-scoped) read model for hoteling tiles.
- Add practitioner cross-studio calendar projection (or extend Calendar Projection
  with platform-scoped practitioner filter).
- Build SpaceTile component (one component, role-scoped data).
- Build calendar views (day/week/month) over Calendar Projection.
- Wire slot detail participant operations to existing commands.
- Reserve Notifications affordances (message participant / roster) — no impl.

---

## References
- `docs/architecture/domain/scheduling-booking-blueprint.md` — entities, workflows, events
- `docs/domain/invariants.md` — INV-SCH/BKG/ATT rules
- `docs/domain/context-map.md` — Scheduling→Booking→Attendance contracts
- `docs/ui/blueprints/booking-flow-waitlist-availability.md` — slot detail, roster, waitlist UX
- `docs/ui/archetypes.md` — archetypes, SpaceTile sits with Cards (§3.3)
- `docs/product/design-concept.md` — washi indicators (take/ouchre)
- `docs/product/product-constitution.md` — practitioner-first / partner balance
