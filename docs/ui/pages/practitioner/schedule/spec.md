# Practitioner schedule (`/practitioner/schedule`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/schedule` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/SchedulePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Desktop (multi-studio calendar) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-CALENDAR-001, component-canon §5 |
| **Status** | live; entry-point question re-opened (#2321, tracked as #2329) — do not retire without re-verifying its data against a replacement first |

## Purpose

A calendar of **every booking-open session at every studio the practitioner actively collaborates with** — Day/Week/Month views, colour-coded studio attribution. **Corrected understanding (#2321, was previously mis-described):** this is *not* "the teacher's own classes" despite its title/purpose text below — its query (`GetPractitionerCalendarQuery` → `GetBookingOpenByTenantIdsAndDateRangeAsync`) is scoped by **tenant IDs only, with no instructor filter at all**, so it shows booking-open sessions taught by *any* instructor at those studios, not just the ones this practitioner personally teaches.

## Entry point — reopened, not resolved (#2321 → tracked as #2329; supersedes an incorrect #2315/#2321-in-progress pass on this file)

An earlier pass on this issue assumed this page was a pure duplicate of the dock's Календар (`/calendar`) and planned to retire it as a redirect. Verified against the live data sources instead, three distinct queries exist and were being conflated:

1. `TeacherCommitmentFeedSource`/`TeacherFeedSource` (used by `/calendar`, actor/instructor-scoped) — **this practitioner's own** taught classes.
2. `GetUnclaimedOpenSlotsQuery` (`SpacesPage`'s "Take slot") — slots at one studio with **no instructor assigned yet**.
3. `GetPractitionerCalendarQuery` (**this page**) — **every** booking-open slot at every collaborating studio, **regardless of instructor**.

(3) doesn't exist anywhere else in the codebase — retiring this page into a `/calendar` redirect would have silently dropped real data (caught by code review before it shipped). This page's entry-point resolution is **reopened**, not resolved, and tracked as **#2329**; do not fold it into `/calendar` or `#2322`'s «Простори» feed group (which per that issue's current scope is about *unclaimed* slots specifically, source (2) above, not "everything bookable regardless of instructor") without re-verifying which of these three concepts the ratified design actually wants to keep, merge, or retire.

**Product context for whoever picks this up:** a future direction exists where a teacher can temporarily take on host-like capabilities (e.g. running an outdoor/pop-up class) — this page's "everything bookable at studios I'm part of, any instructor" scope may be closer to what that needs than either of the other two sources; worth checking before assuming (2)/#2322 alone supersedes it.

**Not literally zero inbound links** — `SpacesPage.razor`'s "View schedule" button links here (`href="/practitioner/schedule"`), contrary to the #2311 audit's "zero inbound links" claim for this specific page. The wider point stands, though: this page, `/practitioner/spaces`, and `/practitioner/collaborations` form a closed loop that links to each other but is unreachable from the dock/nav/ring itself.

## Component inventory

Hand-rolled calendar grid/week-columns/day-list — **does not use the canon `FlowCalendar` component** (component-canon §5). View switcher is a custom `.sc-view-btn` tri-state control, not the canon `Segment` (component-canon §2: "state = moving line (spring), not a filled pill"). `FlowIcon` (empty-state icon only).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | 5 skeleton blocks (`.sc-skeleton-block`) + a disabled-looking view switcher skeleton. |
| empty (no active collaborations) | Dedicated empty panel — icon + title + hint + a link to `/practitioner/collaborations` (the only route where the practitioner can gain a studio relationship). |
| empty (day/week/month has no sessions) | Per-slot-list "no sessions" text inline within the view, distinct from the top-level no-collaborations empty state. |
| partial / total failure | **Not handled** — `CollaborationClient`/`ScheduleClient` calls are unguarded; an exception during `OnParametersSetAsync` propagates to the shell's `ErrorBoundary` rather than a page-owned retry panel. |
| forbidden (403) | Not handled by this page — relies entirely on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | If the actor id can't be resolved from the auth state, silently `NavigationManager.NavigateTo("/")` — no forbidden/error message shown. |

## Behaviour

- On param-set: resolves the actor, fetches their **active** collaborations (`Status == "Active"`), and if none exist shows the `NoCollaborations` empty state instead of an empty calendar.
- Loads a rolling window (−1 month to +3 months from today) across every active studio tenant in one call, cached client-side in `_days`.
- **Day** view: prev/next day nav + a flat list of session cards (time · title · studio label · capacity), colour-varied by status class.
- **Week** view: 7 columns (today highlighted), each cell a stack of studio-colour-coded session buttons; clicking a session drills into that day's Day view.
- **Month** view: a grid of day cells, today + has-sessions states highlighted, session count badge per cell; clicking a cell drills into Day view.
- Studio attribution is anonymised to a letter (`StudioLabel` → "Studio A/B/…") keyed by first-seen order of the actor's active tenant ids, not the real studio name.
- Week navigation is clamped to −52 weeks in the past (`disabled="@(_weekOffset <= -52)"`); no forward clamp.

## Discrepancies / backlog

- **Bespoke calendar implementation, not `FlowCalendar`** — page-canon §5/component-canon §5 specify a canon month-grid (fixed day-number baseline, ≤5 event lines + `+N`, today lifted by tone). This page reimplements month/week/day grids independently; drift risk between this and the canon `FlowCalendar` used elsewhere (e.g. `/calendar`, `/discover`).
- **View switcher is a custom tri-state control**, not the canon `Segment` (moving-line state, centre hairline divider) — visually and behaviourally its own thing.
- **No partial-failure or retry UI** — any exception loading collaborations or the calendar bubbles to the shell `ErrorBoundary` instead of a page-scoped error+retry per page-canon §8.
- **`StudioLabel` shows an anonymised letter, not the real studio name** — likely intentional (multi-tenant client-side rendering without a cross-tenant name lookup), but worth confirming with the domain owner; a teacher probably wants to see the actual studio name they're teaching at.
- **Purpose/title framing is misleading** — the page and its resx strings (`PractitionerSchedule.Title` = "My schedule") imply "my own classes," but the query has no instructor filter at all (see Entry point above) — it shows every instructor's booking-open sessions at the practitioner's collaborating studios. Either the copy or the query is wrong; not assumed which without a domain-owner decision.
