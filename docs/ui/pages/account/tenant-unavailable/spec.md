# Tenant unavailable (`/account/tenant-unavailable`) — page spec

> **D33 (DEC-296, owner 2026-10-13):** the owner sees the display reason, what students see, what is open for viewing and what is unavailable; booked classes are not cancelled by the platform.

> **D32 (DEC-292, owner 2026-10-13):** this page is the owner's or an administrator's view of a suspended space; the student's view is on `/s/{Slug}` and in the booking.

| field | value |
|---|---|
| **Route** | `/account/tenant-unavailable` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/TenantUnavailablePage.razor` |
| **Layout** | AccountLayout |
| **Auth** | auth (reached via middleware redirect for a signed-in user whose tenant isn't usable) |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/SpaceOffOwner.html` (the owner's view of a suspended space, D33-T1), `canvas/SpaceSetupIncomplete.html` (`?state=setup-incomplete`) — the student's `canvas/SpaceOff.html` belongs to `/s/{Slug}` and the booking, D32-K-E3; via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The page-canon §8 **"tenant missing / suspended"** required state, given its own dedicated route rather than an inline banner — reached by server middleware when an authenticated user's tenant is not usable (setup incomplete or suspended).

## Component inventory

`FlowIcon` (warning-triangle for setup-incomplete, forbidden for suspended) inside a state-tinted wrapper (`tu-icon-wrap--<state>`) + **`AuthDock`** carrying the two actions (sign-out `.adk` · the state's primary `.adk-confirm`) · **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`, locale + theme stacked as one unit), in the canon order **copy → `.auth-util` → `AuthDock`**. The theme half arrived with #3850, which moved the toggle out of `AccountLayout`'s card-top into this row on every auth page.

## Behaviour

Two states, selected by the `?state=` query parameter (anything other than literally `setup-incomplete` is treated as `suspended` — the fallback, not a third distinct case):

| `?state=` | Icon | Copy | Primary action |
|---|---|---|---|
| `setup-incomplete` | warning-triangle | "Setup incomplete" copy | → `/onboarding/host` |
| *(anything else, incl. absent)* | forbidden | "Suspended" copy | → `mailto:support@flowos.app` |

Both states also show a secondary "Sign out" link → `/account/sign-out`.

### Viewing in a suspended space (DEC-296 item 4, #7540)

`TenantSuspensionMiddleware` lets a **suspended** space's signed-in user `GET`/`HEAD` a fixed set and cuts every other request as before (HTML → this page, anything else → 403 `tenant.suspended`). Since #2473 the schedule, the students, the payments and the history are **feed cells**, and the old list routes are redirects into them, so the set is both ends of that redirect: `/admin/schedule`, `/admin/crm` (and one student card, `/admin/crm/{guid}`), `/admin/payments`, `/me/history`, and `/me/feed` with no `group` (Актуальне, the history) or `group` = `studio`, `clients`, `payments`. Any other feed group, and the forms under the old routes (`/new`, `/edit`, `/import`, `/checkout`), stay cut. The Blazor circuit (`/_blazor`) is **not** in the set, so those pages are the server-rendered read: nothing in them can write. A **deactivated** space stays cut whole.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| tenant missing / suspended | This page *is* that state's dedicated surface — both its variants (setup-incomplete / suspended) map directly to the canon row. |

No other required-states rows apply.

## Discrepancies / backlog

- ~~Plain `<a class="tu-action">` links rather than `AuthDock`, unlike most of the rest of the auth funnel.~~ **RESOLVED** — the page is on `AuthDock` with two keys (`.adk` sign-out + `.adk-confirm` primary, which is the onboarding link for `setup-incomplete` and the support mailto otherwise), verified `src/Web/FlowOS.Web/Components/Pages/Account/TenantUnavailablePage.razor:37-56` (canon-rot sweep #2449).
- The suspended branch's mailto action bypasses any in-app support/contact surface — acceptable per page-canon §8 "forbidden … offer a support/contact action", but note there is no tracked/authenticated support-request flow behind it, just a raw `mailto:`.
