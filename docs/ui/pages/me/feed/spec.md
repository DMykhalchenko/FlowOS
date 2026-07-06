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

The single entry point for "what's actual right now" (page-canon §6). **«Стрічка» is a ring of flow-feed cells** (`FeedGroupPolicy`-resolved per the **active role**) above a vertical drum of feed items for the active cell — see **Feed model** below for the smith-confirmed IA (Стрічка = the ring itself; cells = role-scoped commitment feeds; Актуальне = the default aggregate; Історія = scroll-back → calendar). `FeedGroupPolicy.Resolve` currently yields Актуальне (all) + Розклад/Нові-учні (Teacher) + Студія (Host) (code-verified 2026-07-02); the **feed-IA pass (#2061) extends this** — student lenses «Мої вчителі»/«Мої студії», role-scoping, commitment semantics, and Актуальне's past-week scroll-back. See Feed model + Discrepancies.

## Feed model (feed-IA — #2061, smith-confirmed 2026-07-06)

**«Стрічка» is the ring itself** (`FlowRing`) — the collective ribbon («полоса», the word means *strip/band*) of feeds, opened by the Стрічка dock button. It is **not** one feed; its **cells are individual feeds**. Exactly one feed is active (centred); switching cells **rotates the ring** (flat, §6a motion — see `components/FlowRing`).

**Feeds are role-scoped; roles never mix.** One set of feed cells per active role; the **role switch is the only separator** — every cell's content is scoped to the active role's actor context. Student, teacher, and studio each see *their* feeds; no cross-role blending inside a cell.

**«Актуальне» — the default, aggregate feed.** A collective feed of events **specific to the active role** and tied to it by a **commitment** — either an **own commitment** or a **tracked/followed commitment**. Ordered on a time axis around **«зараз»**:

- **future commitments above** «зараз» — e.g. a student's upcoming **bookings** (a booking *is* a commitment);
- **the past week below** «зараз» — scrolling back surfaces events that already happened over the last ~week; **this scroll-back _is_ «Історія»**, not a separate tab;
- the past tail ends in a **«в календар» terminus** (`FlowFeedTerminus`) → transition into the **Calendar**. This is *why* the calendar entry lives inside Актуальне.

Teacher and studio see the same shape scoped to *their* role + commitments.

**Other cells = narrower role-scoped lenses.** Student: **«Мої вчителі»** (my teachers) and **«Мої студії»** (my studios) — tracked-commitment lenses over the actors/spaces the student follows/committed to (+ others — TBC). Teacher/Host: their role feeds (Розклад · Нові учні · Студія — existing).

**The old separate «My»-tabs page dissolves into the ring:** Найближчі → the future half of Актуальне; Історія → the scroll-back; Абонемент → the Оплати feed; the «Стрічка» tab → the ring itself (not a peer cell). **Налаштування is _not_ a feed** — it stays the separate settings-drum (a different `FlowRing` instance).

**Resolved (b3):** Актуальне's past window is **7 days**; its content is own bookings (commitments) ∪ tracked. **Open (confirm with smith):** the full per-role cell list + order; whether the tracked open-slots should stay in Актуальне or move wholly to the lens cells (purity follow-up above).

## Component inventory

`FlowFeedGroupBar` (the horizontal ring of tabs, §6a) · `FlowFeedToolbar` (scroll-mode switch · search · «Створити», adaptive per §6a) · `FlowCard` (the `FlowFeedItem` projection, §6) · `FlowFeedAssist` (empty-feed and end-of-feed suggested-action barrel, §6a) · `FlowFeedTerminus` ("в календар" terminus, §6a) · a hand-rolled "new students" relationship-feed layout (`fd-ns-*` classes) that does **not** reuse `FlowCard`/`FlowFeedItem` — see Discrepancies.

## Behaviour

- Resolves the caller's `PlatformActorId`/`TenantId`, then the caller's effective roles (`Student` always; `Teacher`/`Host` added per `User.IsInRole`) and asks `FeedStore.GetGroups(actorId, tenantId, roles)` — backed by `FeedGroupPolicy.Resolve`.
- Builds `FlowFeedTab`s from the resolved groups; the **first** group is activated by default (`Актуальне`).
- Loading an active group fetches a window from `now` — **Актуальне is `now ± 7 days`** (past week + week ahead, per the «зараз» axis below); other forward-only lenses keep a **90-day forward window**. **Актуальне sorts descending** — future commitments above «зараз», the past week below → the «в календар» terminus (#2061); **forward-only event lenses sort ascending** (nearest upcoming first); the **relationship feed (`NewStudents`) sorts descending** (newest joiner first). The drum (`FeedPage.razor.css`) lights whichever row scrolls to centre as the «зараз» focus (CSS scroll-timeline).
- Empty-feed and end-of-feed states resolve a role/group-specific `FeedAssistSet` via `IFeedAssistProvider` (headline/sub-headline/inline-link/cards) rather than a single generic empty message.
- The `NewStudents` group is special-cased entirely outside the normal `FlowCard` drum: its own card layout, its own "welcomed" bucket, its own «Привітати» (Greet) action — see Discrepancies for the persistence gap.
- Client-side search (`Visible`) filters the already-loaded window by title/studio/instructor; searching suppresses both the empty-onboarding-barrel and the end-of-feed assist (so a filtered-empty result never reads as "the whole feed is empty" or "you've reached the end").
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
- ~~**Ascending sort, not centred-on-now.**~~ **RESOLVED (#2061, b3).** Актуальне now loads a `now ± 7d` window and sorts **descending** — future commitments above «зараз», the past week below, terminating in the «в календар» terminus (the scroll-back that *is* «Історія»). The drum's «зараз» focus is the CSS scroll-timeline lighting the centred row (`fd-line`, `FeedPage.razor.css`) — no static focus marker. **Deferred to ring-motion #2060:** landing the initial scroll position on «зараз» (so future is physically above / past below the fold on open); until then Актуальне opens at the top (furthest of the ±7d window).
- **Group model — Актуальне is now a commitment-aggregate (#2061, b3).** `FeedGroupPolicy.Resolve` already carries the **student lenses «Мої вчителі» / «Мої студії»** (b1/b2, tracked-commitment feeds). Актуальне is «свої і відстежувані» (own + tracked, smith 2026-07-06): the student's **own bookings (commitments), past + future** ∪ everything they track — the followed **teachers'** and **studios'** open slots (`DefaultActiveFeedStore.ActualAsync`, deduped by slot; bookings win). The own-bookings half is what gives it a real past week below «зараз». A commitment is a **Confirmed** booking on both sides of «зараз» (past Requested never reads as attended; the calendar (`AggregateAsync`) uses own commitments only, so tracked open slots never leak onto it). All **role-scoped** (role switch is the separator; roles never mix). **Follow-ups:** (a) **instructor on own bookings** — a booked slot with no tracked twin renders studio-only until the booking read-model (`EnrichedBookingDto`) carries the instructor name; (b) a **future Requested** (pending-confirmation) booking is intentionally absent from Актуальне until confirmed; (c) **N+1** — `StudentBookingClient` enriches every booking with a per-slot fetch before windowing; window-before-enrich when the volume grows; (d) **consolidation** — the tracked-teachers contribution still flows through the legacy `StudentFeedSource`/`GetStudentFeedQuery`; fold it onto the same follow-edge source as the «Мої вчителі» lens (`FollowedTeachersFeedSource`). The old separate «My»-tabs page (Найближчі/Історія/Абонемент/Стрічка/Налаштування) dissolves into the ring — Налаштування excepted (settings-drum).
- The hand-rolled `fd-ns-*` new-students card markup is a parallel implementation to `FlowCard`/`FlowFeedItem` rather than a projection through the same z2 vocabulary (component-canon §6) — worth folding into the same component family once it's spec'd (tracked under the components consolidation, not this facet).
