# Practitioner schedule (`/practitioner/schedule`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/schedule` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/SchedulePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Desktop (multi-studio calendar) |
| **Board** | `canvas/Main.html`, `canvas/Calendar.html`, `canvas/MainAlarm.html`, `canvas/SlotPause.html`, `canvas/PauseSheet.html`, `canvas/Swipe.html`, `canvas/OnlineLive.html`, `canvas/ActualSubst.html`, `canvas/DeskSpace.html`, `canvas/DeskCalWeek.html`, `canvas/DeskSubst.html`, `canvas/SpaceEmpty.html`, `canvas/Subst.html`, `canvas/SwipeDays.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-CALENDAR-001, component-canon §5 |
| **Status** | live; kept as its own dedicated route — ratified design decision (#2329) |

## Purpose

**«Розклад студій» (Studio schedule).** A calendar of **every booking-open session at every studio the practitioner actively collaborates with**, regardless of who teaches it — Day/Week/Month views, colour-coded studio attribution. Its query (`GetPractitionerCalendarQuery` → `GetBookingOpenByTenantIdsAndDateRangeAsync`) is scoped by **tenant IDs only, with no instructor filter**, so it answers "what's happening at the studios I'm part of?" — a coordination/visibility question distinct from "what am I teaching?" (`/calendar`) and "what can I claim?" (#2322's «Простори»). Page title/copy renamed from "My schedule" to match (see Entry point below).

**#6473 — one narrower exclusion on top of #2329's "regardless of who teaches it":** a session where the viewing actor is themselves the booked PARTICIPANT (their student facet, at the same or another collaborating studio) is excluded, not shown. #2329's "regardless of instructor" is about seeing *colleagues'* classes for coordination — it never argued for showing the viewer their own student booking inside their teacher-facet coordination view; that is a role/facet leak, not the informational breadth #2329 ratified. `PractitionerScheduleClient.GetCalendarAsync` cross-references the returned slots against `IBookingRepository.GetBySlotIdsAsync` (any non-cancelled booking, subject resolved to a platform actor via `IClientRepository.GetByLinkedActorAcrossTenantsAsync`) and drops any slot where the viewer holds an active booking, before the existing booked-count enrichment.

## Entry point — ratified (#2329; supersedes the reopened #2321 pass)

Three overlapping "open slots" concepts exist in the codebase; #2329's domain-design pass verified each against its actual query/handler code and ratified that **all three stay distinct — no merge, no retirement**:

1. `TeacherCommitmentFeedSource`/`TeacherFeedSource` (used by `/calendar`) — **this practitioner's own** taught classes, already multi-tenant (spans every active collaboration, instructor-filtered).
2. `GetUnclaimedOpenSlotsQuery` (`#2322`'s «Простори» feed group) — slots with **no instructor assigned yet**, one studio at a time, actionable (next-move = «Зайняти»/claim).
3. `GetPractitionerCalendarQuery` (**this page**) — **every** booking-open slot at every collaborating studio, **regardless of instructor**. Informational, not actionable (no forced next-move) — a genuinely distinct dataset from (1) and (2), not a duplicate of either.

**Why distinct, not merged:** (3) is a strict superset of (1)∪(2) — the only real difference is the instructor predicate, not tenant scope. Folding it into `/calendar` (1) would silently drop other-instructors' sessions (caught by code review once already, #2321). Folding it into #2322's «Простори» (2) would break the feed-projection contract's "item = event + next-move" rule (page-canon.md §6), since a fully-staffed session has no claim action — reintroducing the same conflation one degree removed. `/practitioner/schedule` therefore **stays its own dedicated route**, canon-fixed in place (see Discrepancies below), rather than becoming a `/calendar` layer or a feed group — that kind of consolidation would require the feed/calendar projection contract to support non-actionable/informational items first (page-canon.md §7's known gap), which is ADR-level work, explicitly deferred, not decided by #2329.

A future direction where a teacher can temporarily take on host-like capabilities (e.g. running an outdoor/pop-up class) may make concept (3)'s whole-studio scope useful there too — noted as a plausible forward consideration, not a ratified requirement; the decision above stands independent of it on today's standalone coordination value.

**Not literally zero inbound links** — `SpacesPage.razor`'s "View schedule" button links here (`href="/practitioner/schedule"`), contrary to the #2311 audit's "zero inbound links" claim for this specific page. The wider point stands, though: this page, `/practitioner/spaces`, and `/practitioner/collaborations` form a closed loop that links to each other but is unreachable from the dock/nav/ring itself.

## Component inventory

**Canon-fixed (#2329).** Uses the shared `FlowCalendar` component (component-canon §5, `Components/Shared/FlowCalendar.razor`) — the same component `/calendar` and `/discover` render — which embeds the canon `Segment` (`FlowSegmented`) for its own Week/Month toggle (component-canon §2: "state = moving line (spring), not a filled pill"). `FlowIcon` (empty-state icon only). Items render as read-only `FlowCard` rows (no `OnItemSelected` wired — informational, no per-item next-move, see Entry point above).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading (collaborations) | 5 skeleton blocks (`.sc-skeleton-block`). |
| initial loading (calendar items) | Handled internally by `FlowCalendar` (its own skeleton grid/rows). |
| empty (no active collaborations) | Dedicated empty panel — icon + title + hint + a link to `/practitioner/collaborations` (the only route where the practitioner can gain a studio relationship). |
| empty (window has no sessions) | `FlowCalendar`'s own empty note, via its `EmptyMessage` parameter. |
| partial / total failure (collaborations load) | **Fixed (#2329)** — a page-owned error message + `.sc-retry` retry button (`SchedulePageState.Error`), same pattern as `PaymentsPage`. |
| partial / total failure (calendar items load) | Handled internally by `FlowCalendar` (its own error state + retry, since `LoadItems` is called directly by the component). |
| forbidden (403) | Not handled by this page — relies entirely on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | If the actor id can't be resolved from the auth state, silently `NavigationManager.NavigateTo("/")` — no forbidden/error message shown. |

## Behaviour

- On param-set: resolves the actor, fetches their **active** collaborations (`Status == "Active"`) via `CollaborationClient.GetOwnCollaborationsAsync` (which already batch-resolves each tenant's real name into `CollaborationDto.TenantName`), and if none exist shows the `NoCollaborations` empty state instead of a calendar.
- `FlowCalendar`'s `LoadItems` callback maps `ScheduleClient.GetCalendarAsync`'s `PractitionerCalendarSlotDto` rows into `IEventFeedItem` (`FeedEventItemDto`, `Web/Feed/`), using the already-resolved tenant→name dictionary for `StudioName` — no backend/query change needed, since `GetOwnCollaborationsAsync` already carries the real name.
- Windowing (which date range loads) is now driven entirely by `FlowCalendar` itself, paged per its own Week/Month navigation — the old fixed −1/+3-month rolling window and the −52-week-past clamp are both gone; navigation is unbounded in both directions, matching `/calendar`'s own established behaviour.
- **Dropped by design, not silently**: the old per-studio colour-coded week slots (`--series-N` swatches keyed by first-seen tenant order) are gone. `FlowCalendar`'s line/card colour is reserved for feed-TYPE/discipline signal (component-canon §5) — every item here is `FeedItemKind.Schedule`, so they render with a single consistent accent. The real studio **name** (previously not shown at all — only an anonymised letter) now renders as text on every item instead, which disambiguates without repurposing the colour channel for an unbounded per-instance dimension canon doesn't sanction.
- Day-panel assist role (month mode) is `CalendarRole.Consumer` ("Знайти заняття" → `/discover`), not `Creator` — `Creator`'s assist targets `/admin/schedule/new`, which is single-tenant, but this view spans every active collaboration with no one "current" tenant to attribute a create action to.

## Discrepancies / backlog — resolved (#2329)

All four ratified fixes below are implemented; nothing outstanding.

- ~~Bespoke calendar implementation, not `FlowCalendar`~~ — now uses the shared `FlowCalendar` component.
- ~~View switcher is a custom tri-state control~~ — now uses `FlowCalendar`'s embedded `Segment` (Week/Month; the old Day view has no `FlowCalendar` equivalent and is dropped — its purpose is covered by `FlowCalendar`'s month-mode day-panel).
- ~~No partial-failure or retry UI~~ — page-owned retry panel for the collaborations load; `FlowCalendar` handles its own calendar-items retry internally.
- ~~`StudioLabel` shows an anonymised letter~~ — real studio name via `CollaborationDto.TenantName`.
- ~~Purpose/title framing was misleading~~ — renamed "My schedule" → "Studio schedule" / «Розклад студій» (`PractitionerSchedule.Title`/`.PageTitle`).
