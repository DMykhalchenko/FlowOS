# Стрічка (`/me/feed`) — page spec

| field | value |
|---|---|
| **Route** | `/me/feed` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — **SHELL-tier**: `FacetRoutes.Home` maps the Student facet here (`Student → /me/feed`, the default). This *is* the Стрічка dock destination described at length in page-canon §6/§6a — the heaviest-canon page in this facet. |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-FEED-PROJECTION-001 · TRC-FEED-VOCAB-001 |
| **Status** | spec — **feed-IA model (#2061, smith-confirmed 2026-07-06)**; code follows |

## Purpose

The single entry point for "what's actual right now" (page-canon §6). **«Стрічка» is a ring of flow-feed cells** (`FeedGroupPolicy`-resolved per the **active role**) above a vertical drum of feed items for the active cell — see **Feed model** below for the smith-confirmed IA (Стрічка = the ring itself; cells = role-scoped commitment feeds; Актуальне = the default aggregate; Історія = scroll-back → calendar). `FeedGroupPolicy.Resolve` currently yields Актуальне (all) + Розклад/Нові-учні (Teacher) + Студія (Host) (code-verified 2026-07-02); the **feed-IA pass (#2061) extends this** — the student «Обране» (Favorites) follow-lens (#2412), role-scoping, commitment semantics, and Актуальне's past-week scroll-back. See Feed model + Discrepancies.

## Feed model (feed-IA — #2061, smith-confirmed 2026-07-06)

**«Стрічка» is the ring itself** (`FlowRing`) — the collective ribbon («полоса», the word means *strip/band*) of feeds, opened by the Стрічка dock button. It is **not** one feed; its **cells are individual feeds**. Exactly one feed is active (centred); switching cells **rotates the ring** (flat, §6a motion — see `components/FlowRing`).

**Feeds are role-scoped; roles never mix.** One set of feed cells per active role; the **role switch is the only separator** — every cell's content is scoped to the active role's actor context. Student, teacher, and studio each see *their* feeds; no cross-role blending inside a cell.

**«Актуальне» — the default, aggregate feed.** A collective feed of events **specific to the active role** and tied to it by a **commitment** — either an **own commitment** or a **tracked/followed commitment**. Ordered on a time axis around **«зараз»**:

- **future commitments above** «зараз» — e.g. a student's upcoming **bookings** (a booking *is* a commitment);
- **the past week below** «зараз» — scrolling back surfaces events that already happened over the last ~week; **this scroll-back _is_ «Історія»**, not a separate tab;
- the past tail ends in a **«в календар» terminus** (`FlowFeedTerminus`) → transition into the **Calendar**. This is *why* the calendar entry lives inside Актуальне. The terminus is **count-gated** — it appears only once the feed holds **≥ 15 items** (a short, fully-visible list needs no forward cap; #2244, mirrors the search count-gate).

Teacher and studio see the same shape scoped to *their* role + commitments (#2100, smith-confirmed 2026-07-06): in the **teacher facet** Актуальне = the teacher's **own led classes** (slots they instruct), past + future, non-cancelled, on the «зараз» axis; in the **host facet** Актуальне = the **studio's own scheduled events** (its non-cancelled slots), past + future. These are **own-commitments only** — no tracked follows in the practitioner facets (roles never mix; the follow lenses are student-facet). The active facet is the separator: switching to the teacher/host facet swaps Актуальне's content to that role's commitments (student bookings never show there, and vice-versa). «Розклад»/«Студія» remain their own forward-only "upcoming open slots" cells alongside Актуальне.

**Other cells = narrower role-scoped lenses.** Student: **«Обране»** (Favorites) — a single lens over everything the student follows: the followed teachers' AND followed studios' upcoming public slots, merged and deduped by slot (#2412 consolidated the former separate «Мої вчителі»/«Мої студії» lenses into one Favorites feed). Teacher/Host: their role feeds (Розклад · Нові учні · Студія — existing).

**«Простори»** (#2315 canon decision, shipped #2322) — unclaimed open slots (no instructor assigned) across the teacher's active studio collaborations, each with **«Зайняти»** (claim) as its next-move action; folded `/practitioner/spaces`'s stubbed "Take slot" card grid into a real projection. A kind-specific card list outside the generic `FlowCard`/`OpenItem` drill-in (`.fd-sp-*` classes, `FeedPage.razor`) — same pattern as the `NewStudents` cell below, since the next-move here is an immediate claim action, not navigation into a detail view; claiming removes the item from the list in place (see Discrepancies for why this isn't a formal `IFeedItem` next-move member yet). Sourced by `SpacesFeedSource`, aggregating `GetUnclaimedOpenSlotsQuery` per active collaboration (guarded per-tenant so one studio's failure doesn't blank the rest).

**«Оплати»** (#2315 canon decision, shipped #2326) — the teacher/host's pending client payments (`GetPendingPaymentsForHost`, sourced by `PaymentsFeedSource`), reusing the existing `PaymentFeedItem`/`FlowCard` building blocks already proven read-only in `Admin/Payments/PaymentListPage`; folded the named canon violation at `/practitioner/payments` into a real projection. **Next-move is Accept only** — corrected against live code before implementing: the source filters to `PaymentStatus.Pending`, so a feed item is never an accepted/completed payment, and Refund (which needs one) never applies here; the retired page's Refund sheet was already dead/unreachable code, not carried over. «Записати» (Record) is a group-level trigger (`.fd-pay-record`, always visible even with zero pending items), not a per-item next-move, since no specific payment backs it until submitted. See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

**The old separate «My»-tabs page dissolves into the ring:** Найближчі → the future half of Актуальне; Історія → the scroll-back; Абонемент → the Оплати feed; the «Стрічка» tab → the ring itself (not a peer cell). **Налаштування is _not_ a feed** — it stays the separate settings-drum (a different `FlowRing` instance).

**Resolved (b3):** Актуальне's past window is **7 days**; its content is own bookings (commitments) ∪ tracked. **Open (confirm with smith):** the full per-role cell list + order; whether the tracked open-slots should stay in Актуальне or move wholly to the lens cells (purity follow-up above).

## Item-open detail — master-detail / bottom-sheet (#2004, #2130)

Mockup: [`./item-open.mockup.html`](./item-open.mockup.html). Canon: page-canon §2 (layout law), component-canon §6b (`FlowMasterDetail`: narrow→bottom-sheet / wide→master-detail, one component per form-factor, CSS breakpoint never `if(IsMobile)`), §6 (feed row law — the scroll-driven flat list, no 3D, #2382).

**Today:** `FeedPage.OpenItem` full-page-navigates to `/me/event/{id}` (`EventDetailPage`), whose booking panel is *always* a bottom sheet with no desktop variant — a layout-law violation on wide. **#2004** replaces this with an in-place `FlowMasterDetail` drill-in:

- **Master = the active feed** (the scroll-driven flat list, §6a, #2382); **Detail = the expanded event** (same item, expanded). `FeedPage` holds selection state (`_selected`), `OpenItem` sets it (no nav), `DetailOpen = _selected is not null`; a back/close clears it.
- **Wide (≥880px):** the detail fills `FlowMasterDetail`'s detail slot beside the list, on a `--paper-2` tone step with the tonal separator (both panes stay); **the ring stays full-width above the split** (§6a), never squeezed to fit beside the pane. **Narrow (<880px):** a **bottom-sheet that pushes the list up** into the top ~34% (never an overlay/scrim over it — the dimmed list stays visible), back top-left + drag-grip. Breakpoint is **CSS-only** (`FlowMasterDetail.razor.css`), no `if(IsMobile)`.
- **`EventDetailPage`'s body is extracted into a reusable `EventDetail` component** (`SlotId` param): rendered both by the deep-link page `/me/event/{id}` (preserved for direct URLs) *and* in the feed's detail slot. Its booking-choice and cancel-reason **sub-sheets, and the follow toggles, are preserved verbatim** — they stack above the detail.

**Ratified design (smith, 2026-07-07, #2130) — supersedes the 2026-07-06 nav-dock direction below:**

1. **Focus = the person, not the class — in the detail hero.** The hero leads with the **teacher's name** (`hero-who`, serif 2xl); the class title is the secondary line (`hero-what`). *(The feed-wide `FlowCard` version is split to **#2097** — "здесь и везде", #1987; the mockup list shows the target person-focus rows for context.)*
2. **Detail actions are ASSIST ROWS inside the pane/sheet, not a morphing contextual nav-dock (§6b).** Записатися / Нагадати / Скасувати / Оплатити render as assist rows (§6: same row law as the list, take-coloured title marks the action; Скасувати is `--rose`, a destructive assist) stacked below the event detail. The **persistent bottom nav-dock stays plain global navigation only** (Стрічка/Календар/Профіль) — it never morphs to event-specific keys.

**Superseded (2026-07-06 direction, kept for history — do not implement):** ~~Actions on the always-present contextual nav-dock, not a per-detail button row. Opening an event `Enter()`s a `DockContext` so `FlowDock` morphs its keys to the event actions (focused free → «Записатися»; booked → «Скасувати»·«Оплатити»·«В календар»; full → waitlist), generalizing the contextual dock (`ShellDockState`/`DockContext`/`FlowDock`) from the fixed Close·Guide·Save shape to a variable key-set.~~ Replaced by assist-row actions above — the persistent dock generalization is no longer needed for this flow.

**Split out (mockup shows them as the target, but they land in their own issues):**
- **Class image band** → **#2095** (`ScheduleSlot` has no image; create-slot upload + media URL needed first). Smith: take later.
- **Hall (зал) info row** → **#2096** (`ScheduleSlot.HallId` modelled but not surfaced; `GetEventDetail`/`EventDetailViewModel` read-model join).
- **Feed-wide person-focus in `FlowCard`** → **#2097** (component-canon change across all feeds).

**States:** loading (detail-slot skeleton), loaded, error+retry, not-found — all inside the detail slot; the master list stays interactive on wide. **Test plan:** bUnit — opening an item sets `DetailOpen` and renders `EventDetail` in `.fmd-detail` (not a nav); a CSS assertion that the breakpoint (not a C# branch) governs pane-vs-sheet; the detail's assist-row actions fire the same booking/cancel flows as before; booking/cancel flows still reachable from the slot.

## Nested create-menu (#2130)

A creator feed (teacher/host) carries a **«Додати подію» assist row** in the stream (§6, §6b) — not a toolbar button. Activating it opens a **second-level `FlowMasterDetail` drill-in** (same sheet/pane law as item-open) listing the event types as assist rows: Заняття · Серія занять · Майстер-клас, **role-specific** (host adds «зал + викладач»; teacher omits it, being the single instructor/space). Picking a type proceeds to that type's create flow. The calendar reuses the identical pattern (component-canon §5): pick a date → that date's events as feed rows + a «Додати подію» assist row → the same nested menu, with the date pre-set.

## Component inventory

`FlowFeedGroupBar` (the horizontal ring of tabs, §6a) · `FlowFeedToolbar` (**target #2130: search only, count-gated**; currently still carries an `AllowsCreate`/`OnCreateType` toolbar button — moving «Створити» to a «Додати подію» assist row in the list is open follow-up work, not yet landed) · `FlowCard` (the `FlowFeedItem` projection, §6 — element-tinted avatar, person-focus) · `FlowFeedAssist` (**target #2130: assist rows inline in the list**, §6/§6a; currently a separate suggested-action treatment — folding it into the same row law as data rows is open follow-up work) · `FlowFeedTerminus` ("в календар" terminus, §6a) · `FlowMasterDetail` (item-open + nested create-menu drill-in, §6b) · a hand-rolled "new students" relationship-feed layout (`fd-ns-*` classes) and a hand-rolled "spaces" claim-action layout (`fd-sp-*` classes, #2322) that do **not** reuse `FlowCard`/`FlowFeedItem` — see Discrepancies.

## Behaviour

- Resolves the caller's `PlatformActorId`/`TenantId`, then the caller's effective roles (`Student` always; `Teacher`/`Host` added per `User.IsInRole`) and asks `FeedStore.GetGroups(actorId, tenantId, roles)` — backed by `FeedGroupPolicy.Resolve`.
- Builds `FlowFeedTab`s from the resolved groups; the **first** group is activated by default (`Актуальне`).
- Loading an active group fetches a window from `now` — **Актуальне is `now ± 7 days`** (past week + week ahead, per the «зараз» axis below); other forward-only lenses keep a **90-day forward window**. **Актуальне sorts descending** — future commitments above «зараз», the past week below → the «в календар» terminus (#2061); **forward-only event lenses sort ascending** (nearest upcoming first); the **relationship feed (`NewStudents`) sorts descending** (newest joiner first). The drum (`FeedPage.razor.css`) lights whichever row scrolls to centre as the «зараз» focus (CSS scroll-timeline).
- Empty-feed and end-of-feed states resolve a role/group-specific `FeedAssistSet` via `IFeedAssistProvider` (headline/sub-headline/inline-link/cards) rather than a single generic empty message.
- The `NewStudents` group is special-cased entirely outside the normal `FlowCard` drum: its own card layout, its own "welcomed" bucket, its own «Привітати» (Greet) action — see Discrepancies for the persistence gap.
- Client-side search (`Visible`) filters the already-loaded window by title/studio/instructor; searching suppresses both the empty-onboarding assist rows and the «в календар» terminus (so a filtered-empty result never reads as "the whole feed is empty" or "you've reached the end").
- «Створити» always navigates to `/admin/schedule/new` regardless of which event type the create-sheet's caller chose — see Discrepancies.
- Selecting a card (`OpenItem`) is currently a **no-op** — see Discrepancies, this is the most significant gap found in this page.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Three skeleton `me-skel--card` blocks, `aria-busy`. |
| empty data | Role-contextual `FlowFeedAssist` barrel when available; otherwise a plain localized empty message. Per component-canon §6a, "empty feed → suggested action", never a blank state. |
| partial failure | Plain error text (`Feed.Error`) + a `Retry` button — reloads only the active tab's data. |
| search-filtered-empty | Distinct from true-empty: plain "no results" message, toolbar stays visible/clearable (see Behaviour). |
| unauthorized (401) | Handled upstream by the base `[Authorize]` attribute. |

## Discrepancies / backlog

- **`OpenItem` (selecting a feed card) is a literal no-op** — the method body is only a comment: `// Event-detail route lands with F2/T1; no-op until then.` This is a real, currently-broken interaction: the event-detail page this facet already ships (`/me/event/{SlotId}`, see `../event/[SlotId]/spec.md`) is **not wired** to Стрічка card clicks — a user cannot reach event detail from the feed today, only via a direct URL.
- **«Створити» is hardcoded to `/admin/schedule/new`** regardless of the event type chosen in the create-sheet (Заняття · Серія занять · Майстер-клас, per page-canon §6a) or the caller's actual facet — a Host creating from their Студія feed lands on the same admin route as anyone else.
- **New-student "welcomed" state is not persisted** — `WelcomeStudent` only adds to an in-memory `HashSet<Guid> _welcomed`; a page refresh (or switching tabs and back) loses the greeted mark and the student reappears in the "new" bucket.
- ~~**Ascending sort, not centred-on-now.**~~ **RESOLVED (#2061, b3).** Актуальне now loads a `now ± 7d` window and sorts **descending** — future commitments above «зараз», the past week below, terminating in the «в календар» terminus (the scroll-back that *is* «Історія»). The drum's «зараз» focus is the CSS scroll-timeline lighting the centred row (`fd-line`, `FeedPage.razor.css`) — no static focus marker. **Initial scroll lands on «зараз» (#2283):** the row nearest now carries a `data-fd-now` marker and a scoped JS module (`wwwroot/js/feed-focus.js`) scrolls `main.flow-content` so it sits at the scrollport centre on load and on ring-cell switch — future physically above, the past week below, so the drum shows volume **at rest** instead of opening top-anchored and reading flat. Positioning is always instant (a rest state, not a motion — `prefers-reduced-motion` is satisfied unconditionally); it never re-fires on a search keystroke or an in-place booking refresh.
- **Group model — Актуальне is now a commitment-aggregate (#2061, b3).** `FeedGroupPolicy.Resolve` already carries the **single student «Обране» follow-lens** (#2412, consolidating the former «Мої вчителі»+«Мої студії» tracked-commitment feeds). Актуальне is «свої і відстежувані» (own + tracked, smith 2026-07-06): the student's **own bookings (commitments), past + future** ∪ everything they track — the followed **teachers'** and **studios'** open slots (`DefaultActiveFeedStore.ActualAsync`, deduped by slot; bookings win). The own-bookings half is what gives it a real past week below «зараз». A commitment is a **Confirmed** booking on both sides of «зараз» (past Requested never reads as attended; the calendar (`AggregateAsync`) uses own commitments only, so tracked open slots never leak onto it). All **role-scoped** (role switch is the separator; roles never mix). **Follow-ups:** (a) **instructor on own bookings** — a booked slot with no tracked twin renders studio-only until the booking read-model (`EnrichedBookingDto`) carries the instructor name; (b) a **future Requested** (pending-confirmation) booking is intentionally absent from Актуальне until confirmed; (c) **N+1** — `StudentBookingClient` enriches every booking with a per-slot fetch before windowing; window-before-enrich when the volume grows; (d) **consolidation** — the tracked-teachers contribution still flows through the legacy `StudentFeedSource`/`GetStudentFeedQuery`; fold it onto the same follow-edge source as the «Мої вчителі» lens (`FollowedTeachersFeedSource`). The old separate «My»-tabs page (Найближчі/Історія/Абонемент/Стрічка/Налаштування) dissolves into the ring — Налаштування excepted (settings-drum). **#2100 completes the role-scoping:** Актуальне is bound per active facet in `DefaultActiveFeedStore.GetGroups` — student → `ActualAsync` (own bookings ∪ tracked); teacher → `TeacherCommitmentFeedSource` (own led classes, past+future non-cancelled); host → `HostCommitmentFeedSource` (own studio events). Mockup: the drum + «зараз» axis are unchanged (`./item-open.mockup.html` / page-canon §6a); only the role-scoped *content* differs, so no new visual.
- The hand-rolled `fd-ns-*` new-students card markup and the `fd-sp-*` «Простори» claim-action markup (#2322) are both parallel implementations to `FlowCard`/`FlowFeedItem` rather than a projection through the same z2 vocabulary (component-canon §6) — worth folding into the same component family once it's spec'd (tracked under the components consolidation, not this facet). `fd-sp-*`'s claim next-move is threaded via a concrete-type field (`FeedEventItemDto.StudioTenantId`, cast with `is FeedEventItemDto`) rather than a formal `IFeedItem` next-move member — formalising that contract is flagged as pending ADR-level work in §7, not done by #2322.
