# Booking Flow, Waitlist, and Availability UX

Trace IDs: TRC-UI-BOOKING-FLOW-001, TRC-UI-BLUEPRINT-001
Related: #335, #426, #427, #435, #437, #441, #444
Figma: https://www.figma.com/design/2Q2PW4VChiai9KmyzdfquK

---

## ⚠ Reconciliation — 2026-08-10 (#3660)

**Every `/app/…` route named below was never built.** This blueprint predates the feed-first IA (page-canon §6; feed-is-home #2230) and the master-detail sheet pattern, so it models each client booking step as its own route. FlowOS shipped them as **detail sheets over the feed**, not as pages. A task taken from a route in this document builds a route that does not exist.

The route names have been corrected in place below. The mapping, measured against `@page` directives in `src/Web` on 2026-08-10:

| This blueprint said | What shipped |
|---|---|
| `/book`, `/app/bookings/new` | `/me/feed` (authenticated discovery) and `/discover`; `/s/{Slug}/classes` is the anonymous public list |
| `/app/bookings/confirm` | No confirmation page. `EventDetail` sheet at `/me/event/{SlotId}` books in one tap with a pay-timing choice; `/s/{Slug}/book/{SlotId}` is the public entry |
| `/app/bookings` | `/me/bookings` |
| `/app/bookings/{bookingId}/cancel` | No route. `BookingDetail` sheet inside `/me/feed`; cancel is a danger dock key that asks for the reason (#2520) |
| `/app/bookings/waitlist/{entryId}` | No route. `WaitlistDetail` sheet inside `/me/feed`; joining is `JoinWaitlistSheet` |
| `/app/bookings/waitlist/{entryId}/promotion` | No route and no confirm/decline step. Promotion is automatic on cancellation (`WaitlistPromotionOnCancellationHandler`) and the person is notified (`telegram.waitlist.promoted`, #2559) |
| `/admin/bookings/slots/{slotId}`, `/admin/schedule/{slotId}` | `/admin/schedule/{SlotId:guid}/edit` for the slot itself; roster and queue live at `/admin/bookings` and `/admin/bookings/waitlist` |

**What survives:** the availability/full/waitlist-open state semantics, the cancellation-window messaging rules, and the tenant rules. Those are behaviour contracts and are not route-dependent. **What is superseded:** the step-per-route decomposition and the Figma Screen Set table below, which is retained as the historical design record only.

## Purpose

Define the Web UX contract for booking availability, class booking, waitlist recovery, booking history, and cancellation messaging before the Blazor implementation tasks consume it.

This document covers:
- tenant admin booking management surfaces;
- client-facing booking surfaces;
- public-to-client booking handoff states;
- waitlist and cancellation state messaging.

Public storefront discovery and SEO remain owned by #335. Backend waitlist lifecycle remains owned by #435. Blazor implementation tasks #426, #427, and #441 consume this design.

## Domain Mapping

| Area | Definition |
|---|---|
| Bounded contexts | Scheduling owns schedule slots, capacity, and published availability. Booking owns confirmed bookings, cancellation, and waitlist entries. Notifications consumes booking/waitlist events for client reminders and promotion notices. |
| Workflows | Browse slots, book class, join waitlist, view waitlist position, leave waitlist, promote from waitlist, cancel booking, manage roster, manage waitlist queue. |
| Aggregate roots | `ScheduleSlot`, `Booking`, `WaitlistEntry`. |
| Entities and value objects | `AttendanceRecord`, `SlotId`, `BookingId`, `WaitlistEntryId`, `ClientId`, `TenantId`, cancellation reason code. |
| Commands | `CreateBookingCommand`, `CancelBookingCommand`, `JoinWaitlistCommand`, `LeaveWaitlistCommand`, `PromoteFromWaitlistCommand`, `OpenSlotForBookingCommand`, `CancelSlotCommand`. |
| Queries | `GetAvailableSlotsQuery`, `GetCalendarProjectionQuery`, `GetClassAvailabilityQuery`, `GetClientBookingsQuery`, `GetSlotBookingsQuery`, `GetClientWaitlistEntryQuery`, `GetWaitlistPositionQuery`, `GetAttendanceBySlotQuery`. |
| Events affected | `BookingCreated`, `BookingConfirmed`, `BookingCancelled`, `WaitlistEntryCreated`, `WaitlistPromoted`, `SlotCapacityChanged`. |
| Invariants covered | `INV-BKG-001`, `INV-BKG-003`, `INV-BKG-004`, `INV-BKG-005`, `INV-SCH-002`, `INV-TEN-002`. |
| Tenant rules | Every admin/client route is tenant-scoped. Public slot reads resolve tenant by slug or host. Client area shows only the signed-in client's bookings/waitlist entries. Admin routes require tenant role permissions and must not infer cross-tenant data from client-side state. |

## Figma Screen Set

| Screen | Surface | Purpose |
|---|---|---|
| Admin schedule - capacity overview | `/admin/schedule` | Date-range schedule with capacity indicators and roster entry points. |
| Admin slot detail - roster and waitlist | `/admin/schedule/{slotId}` or `/admin/bookings/slots/{slotId}` | Slot detail with confirmed roster, attendance state, waitlist queue, and slot actions. |
| Client booking - slot browser | `/book`, `/app/bookings/new` | Client slot list with availability, full, and waitlist-open states. |
| Client booking - confirmation | `/app/bookings/confirm` | Review selected class and cancellation policy before creating a booking. |
| Client booking - waitlist position | `/app/bookings/waitlist/{entryId}` | Show queue position, leave waitlist, and alternate class recovery. |
| Client booking - promoted from waitlist | `/app/bookings/waitlist/{entryId}/promotion` | Confirm or decline promoted spot before expiry. |
| Client booking - cancellation window | `/app/bookings/{bookingId}/cancel` | Policy-aware cancellation messaging and disabled state after window close. |
| Cover - issue 444 UX contract | Figma only | Summary frame for design review. |

## Admin Surface

### Schedule Calendar and Slot List

Route: `/admin/schedule`

Primary roles: StudioOwner, StudioAdmin, Receptionist, Instructor.

Purpose:
- give operators a date-range view of published sessions;
- surface availability without opening each slot;
- route full or waitlisted slots to queue management.

Data dependencies:
- `GetCalendarProjectionQuery` for date-range layout;
- `GetTenantScheduleQuery` for slot list fallback;
- `GetClassAvailabilityQuery` for capacity state;
- active tenant context and role permissions.

Primary actions:
- create session;
- open slot detail;
- open booking flow for selected slot;
- cancel slot with reason when authorized.

Availability indicators:
- `Available`: show spots remaining and primary booking action.
- `Low availability`: show spots remaining with warning style when capacity threshold is near full.
- `Full`: show no spots available and route to waitlist actions when policy allows.
- `Waitlist open`: show queued count when available.
- `Cancelled`: disable booking and waitlist actions.

States:
- loading: preserve shell and show list skeleton;
- empty: show date range has no sessions and offer create session for authorized admins;
- partial failure: keep loaded slots and mark availability as unavailable per slot;
- forbidden: show permission-safe message without slot data;
- tenant unavailable: block schedule mutation and link to support/setup state.

### Slot Detail, Roster, and Waitlist Queue

Surface: `/admin/schedule/{SlotId:guid}/edit` (the slot); `/admin/bookings` and `/admin/bookings/waitlist` (roster and queue)

Purpose:
- combine slot summary, confirmed roster, attendance state, and waitlist queue for operational decisions;
- avoid forcing receptionists to jump between booking, schedule, and attendance pages for one class.

Data dependencies:
- `GetSlotDetailQuery` or `GetClassAvailabilityQuery`;
- `GetSlotBookingsQuery`;
- `GetAttendanceBySlotQuery`;
- waitlist queue read model from `GetWaitlistBySlot` or successor query when exposed.

Primary actions:
- confirm booking for a client when capacity exists;
- cancel a booking with reason and cancellation window context;
- remove a waitlist entry when requested by client or admin policy;
- promote first eligible waitlist entry only through application contract.

Waitlist queue behavior:
- display queue position, client name, request time, and eligibility status if available;
- keep FIFO ordering visually explicit;
- show skipped membership eligibility as "needs membership review" without removing the queue entry;
- manual removal requires confirmation copy naming the client and class.

## Client-Facing Surface

### Slot Browser

Surface: `/me/feed` and `/discover` (authenticated); `/s/{Slug}/classes` (public)

Purpose:
- help the client choose a class without dead-ending on full slots;
- preserve intent across public, auth, membership, and payment recovery.

Data dependencies:
- public route: `GET /public/{tenantSlug}/slots`, `GET /public/{tenantSlug}/calendar`;
- authenticated route: `GetAvailableSlotsQuery`, `GetClassAvailabilityQuery`, `GetClientWaitlistEntryQuery`.

Primary actions:
- book available class;
- join waitlist for full class;
- view existing waitlist position;
- choose another class.

State rules:
- available slot: show `Book`.
- full slot with waitlist allowed: show `Join waitlist`.
- already booked: show `Booked` and link to booking detail.
- already waitlisted: show position and link to waitlist detail.
- unpublished/cancelled: do not expose as bookable.

### Booking Confirmation

Surface: `EventDetail` sheet — `/me/event/{SlotId:guid}`; `/s/{Slug}/book/{SlotId:guid}` (public). There is no separate confirmation page

Purpose:
- confirm class details and policy messaging before `CreateBookingCommand`.

The confirmation page must show:
- class name, instructor, date/time, location;
- membership/payment requirement if unresolved;
- cancellation window copy;
- capacity state at the time of review;
- final action that is disabled while mutation is pending.

Mutation behavior:
- pessimistic mutation;
- re-check availability on submit;
- handle `booking.class_is_full` by offering waitlist instead of showing a dead end;
- handle `booking.duplicate_active_booking` by linking to the existing booking;
- handle membership errors with recovery to membership purchase or studio contact.

### Waitlist Position and Leave Flow

Surface: `WaitlistDetail` sheet inside `/me/feed`

Purpose:
- give the client confidence that the waitlist entry exists;
- make queue position and next action clear.

The page must show:
- "You are #N in the queue";
- class details and promotion notification expectation;
- leave waitlist action;
- alternate class search action.

Leave waitlist:
- uses `LeaveWaitlistCommand`;
- requires confirmation because queue position may be lost;
- success returns to booking list or slot browser with updated state.

### Promotion From Waitlist

Surface: none. Promotion is automatic on cancellation and notified, not confirmed by the client

Purpose:
- let a promoted client accept or decline the newly available spot.

The promotion state must show:
- class details;
- confirmation deadline when available;
- membership/payment eligibility status;
- primary accept action;
- decline action that releases the spot to the next eligible entry.

Notification handoff:
- notifications bring the client to this route with tenant and entry context;
- if the promotion expired, show the expired state and return to slot browser.

### Booking History and Upcoming Bookings

Surface: `/me/bookings`

Purpose:
- show upcoming bookings, waitlist entries, completed visits, and cancelled bookings.

List groups:
- upcoming confirmed bookings;
- active waitlist entries;
- past bookings;
- cancelled bookings.

Each row/card must show:
- class name;
- date/time;
- status;
- cancellation availability;
- detail action.

## Cancellation Window Messaging

Surface: `BookingDetail` sheet inside `/me/feed` — cancel is a danger dock key, not a route

Purpose:
- explain cancellation policy before `CancelBookingCommand`;
- prevent surprise penalties or confusing disabled actions.

States:
- window open: show free cancellation deadline and enable `Cancel booking`;
- window closing soon: show warning copy and exact deadline;
- window closed: disable online cancellation and show studio contact or support path;
- admin override: show privileged action with audit-aware confirmation copy.

Copy examples:
- Window open: `You can cancel until 4 hours before class without penalty.`
- Closing soon: `Free cancellation ends at 16:30 today.`
- Closed: `Online cancellation is no longer available for this class. Contact the studio if you need help.`
- Waitlist leave: `Leaving the waitlist removes your queue position for this class.`

## Accessibility and Responsive Rules

- Availability state must use text plus color, never color alone.
- Queue position must be readable by screen readers as a complete sentence.
- Destructive actions require confirmation copy tied to the resource.
- Mobile slot rows become booking cards with primary action visible without hover.
- Admin roster and waitlist tables may use horizontal scroll on narrow tablet, but critical actions remain visible.
- Focus order follows: date/filter controls, slot list, slot detail/roster, waitlist actions.
- Public booking keeps tenant brand but does not use Radzen components.
- Admin/client surfaces use FlowOS-wrapped Radzen components.

## Follow-Up Implementation Tasks

- #426: add schedule availability badges and slot detail entry point.
- #427: add booking confirmation, cancellation policy messaging, and booking history states.
- #441: replace lookup-style waitlist UI with slot/client contextual waitlist states.
- Add a waitlist queue read model/query for admin slot detail if not available when #441 starts.
- Add component tests for availability state rendering, waitlist position display, and cancellation-window disabled state.
- Add responsive screenshots for mobile client booking and desktop admin roster during UI verification.
