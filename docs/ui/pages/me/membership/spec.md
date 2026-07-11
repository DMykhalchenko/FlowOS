# My membership (`/me/membership`) — page spec

| field | value |
|---|---|
| **Route** | `/me/membership` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/MyMembershipPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

**Ratified IA note (2026-07-02):** standalone page, same `.me-tabs` family as `/me/bookings`/`/me/history` — code-verified, no feed-system involvement. Shows the caller's single active membership (plan, remaining visits, expiry), if any.

## Component inventory

Same `.me-tabs` link-nav (Membership tab active) as its siblings. Content is a single `.me-card--membership` stat card (plan name, status pill, a two-stat row: remaining visits / valid-until date) — not a list, since a client has at most one active membership per this page's model.

## Behaviour

- Same tenant/client resolution pattern as `/me/bookings`/`/me/history`.
- Fetches `GetActiveMembershipAsync` — a single nullable result, not a paged list (no pagination gap here, unlike its siblings, because there's nothing to paginate).
- Renders the plan name, an `Active` status pill (always — the client only ever returns an *active* membership or `null`, never an expired one to display "expired" state for), remaining-visits count, and the localized valid-until date.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain "Loading…" text, `aria-busy` — identical pattern to its siblings. |
| identity/tenant missing | Plain `MyBookings.NoContext` text (shared key). |
| empty data (no active membership) | Empty message + hint (`MyMembership.NoActive` / `NoActiveHint`) + a `MyMembership.BrowseStudios` action link to `/discover` (`.me-empty-action`) — satisfies the empty-state law (page-canon §8: "the one relevant next action"). |
| partial failure | **Not handled** — same gap as `/me/bookings`/`/me/history`. |

## Discrepancies / backlog

- ~~**Empty state has no next action.**~~ **STALE.** `MyMembershipPage.razor:35` has `<a class="me-empty-action" href="/discover">@Localizer["MyMembership.BrowseStudios"]</a>` — a real "Browse Studios" link to `/discover`, satisfying page-canon §8's "one relevant next action" empty-state law. Caught during #2425's canon spot-check (part of #2421, 2026-07-11).
- **No history of past/expired memberships** — the page only ever shows the single current active membership or nothing; there is no equivalent of `/me/history`'s past-tense view for memberships that have lapsed.
- Same status-pill-always-"Active" pattern and `.me-card`-vs-canon-vocabulary question noted on the sibling pages applies here too (not re-derived).
