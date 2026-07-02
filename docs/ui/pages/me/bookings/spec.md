# My bookings (`/me/bookings`) — page spec

| field | value |
|---|---|
| **Route** | `/me/bookings` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/MyBookingsPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

**Ratified IA note (2026-07-02, Danylo/Zenbook/Tesseract):** this is a genuine **standalone list page**, not a `FeedGroupPolicy` feed-group tab — code-verified: it has its own hand-rolled tab-nav (`.me-tabs`, plain `<a>` links, not `FlowFeedGroupBar`) and its own client (`IStudentBookingClient`), with no involvement from `FeedGroupPolicy`/`FlowFeed`/`FlowCard` at all. It lists the caller's upcoming confirmed bookings.

## Component inventory

A hand-rolled `.me-tabs` link-nav (Upcoming · History · Membership · Feed · Settings — five destinations across this facet, all sharing the identical nav markup, see Discrepancies) and a plain `.me-card` list — **not** `FlowCard`/`FlowFeedItem`, **not** the feed-barrel perspective/`FlowDrum` vocabulary (component-canon §0 law 3, §6). See Discrepancies.

## Behaviour

- Resolves tenant + the caller's `ClientId` (`ClaimTypes.NameIdentifier`) from the cascading auth state.
- Fetches page 1 of `GetUpcomingBookingsAsync` (no further pagination UI — see Discrepancies).
- Renders each booking as a static card: date/time range, slot title, a status pill (`Confirmed` only — this page's data is filtered to upcoming/confirmed, so no other status ever renders here).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain "Loading…" text, `aria-busy`, no skeleton. |
| identity/tenant missing | Plain `MyBookings.NoContext` text — no distinction from a genuine load failure. |
| empty data | Dedicated empty message + a hint line (two-line empty state, close to but not exactly page-canon §8's "message + one relevant action" — the hint is copy, not an action). |
| partial failure | **Not handled** — no try/catch around the client call; an exception from `GetUpcomingBookingsAsync` is unhandled at this layer (falls through to the app shell's `ErrorBoundary`, per component-canon §10 — an unstyled fallback, not this page's own inline error+retry pattern). |

## Discrepancies / backlog

- **No pagination UI** despite the client call already taking a page parameter (`GetUpcomingBookingsAsync(tenantId, clientId, 1, ...)`) — always requests page 1, no way to see more if a student has more upcoming bookings than one page holds.
- **No error state** — unlike `/admin/crm` and similar admin list pages (which show an inline error + Retry), a failed fetch here has no page-level handling at all; relies entirely on the shell `ErrorBoundary`.
- **Cards use `.me-card`, not `FlowCard`/`FlowFeedItem`** — this facet's own Стрічка (`/me/feed`) uses the canonical feed-item vocabulary two routes away; these list pages use a separate, simpler card style. Not necessarily wrong (these are genuinely non-feed pages per the IA ratification), but worth deciding whether the visual language should still borrow from `FlowFeedItem`'s line-row pattern (component-canon §6) rather than an independent `.me-card` box style, which reads closer to "card" than the canon's "lines, not boxes" law (component-canon §0 law 3).
- **The five-page `.me-tabs` nav is duplicated verbatim** across `/me/bookings`, `/me/history`, `/me/membership` (identical markup, only the `aria-current`/`--active` class differs) — a shared tab-strip component would remove this triplication; currently each page reimplements it.
