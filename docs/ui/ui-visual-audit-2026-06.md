# FlowOS — UI/UX Visual Audit (2026-06)

Trace ID: TRC-UI-PLAN-001
Related: [`ui-page-map-and-plan.md`](ui-page-map-and-plan.md), [`ui-system-spec.md`](ui-system-spec.md), [`../product/design-concept.md`](../product/design-concept.md)
Issue: #782 · Status: complete (first pass)

## Method

Screenshot walkthrough of every **existing** route in the page map, driven through Chrome
DevTools, captured at **three device profiles**:

| Profile | Viewport |
|---------|----------|
| web     | 1440 × 900 |
| iPad    | 834 × 1194 (portrait) |
| iPhone  | 393 × 852 |

93 full-page screenshots (31 routes × 3) are saved locally under `artifacts/ui-audit/`
(`<route-slug>__{web,ipad,iphone}.png`) — **git-ignored**, not committed (see `.gitignore`).
This document is the committed deliverable.

### Environment caveats (read before triaging)

- **Local Development stack** (`compose.yaml`, `ASPNETCORE_ENVIRONMENT=Development`), authenticated
  as a **freshly-provisioned studio owner** (registered via `/account/register`, which provisions a
  new tenant). Therefore **all lists are empty** — empty states are expected and judged as states,
  not defects.
- The dev `StudioOwner` seed (`DevAdminSeeder`) creates a **platform user with no tenant**, so
  `/admin/*` is access-gated until a studio is provisioned. The audit account was provisioned via
  the registration flow to get past the gate.
- Some failures below are **environment/config-dependent** (e.g. missing LiqPay key) and others are
  **code defects confirmed in `main` source** (route collisions, dead nav link, missing logout
  control). Each finding marks which.

## Severity-ranked findings

### F1 · HIGH · Practitioner pages + Content Hub return HTTP 500 (route collision) — code defect
`/practitioner/profile`, `/practitioner/trust`, `/practitioner/collaborations`, and `/admin/content`
throw `AmbiguousMatchException` on GET: a Blazor `@page` directive and a same-path minimal-API
`MapGet` are both registered for the identical path.

- `ProfilePage.razor` `@page "/practitioner/profile"` vs `PractitionerEndpoints.cs:15` `group.MapGet("/profile")` (group `/practitioner`).
- `TrustLedgerPage.razor` `@page "/practitioner/trust"` vs `TrustLedgerEndpoints.cs:13` `group.MapGet("/")` (group `/practitioner/trust`).
- `CollaborationsPage.razor` `@page "/practitioner/collaborations"` vs `CollaborationEndpoints.cs:15` `group.MapGet("/")` (group `/practitioner/collaborations`).
- `ContentHubPage.razor` `@page "/admin/content"` vs `ContentAdminEndpoints.cs:18` `group.MapGet("/")` (group `/admin/content`).

Impact: three of the five M5 practitioner pages and the Content Hub admin are **completely
inaccessible via browser** and render a raw exception page (no app chrome). → **Bug #790.**

### F2 · HIGH · No sign-out / logout control anywhere in the UI — code defect
The workspace header (`MainLayout.razor`) shows only studio name, email, and a theme toggle. There
is **no logout button/link** anywhere in the shell, although the backend endpoint
(`POST /account/logout`) and `SignOutPage.razor` exist. Users cannot end their session from the UI
(UX + security gap). → **Bug #791.**

### F3 · HIGH (iPhone, every page) · Collapsed sidebar overlaps header and clips the 忍 seal — Bug #793
At 393px the sidebar collapses to an icon rail behind a hamburger (☰), but the rail does not fully
hide: it overlaps the header band and **clips the 忍 logo seal** (only a sliver shows). The
collapsed icons are also **unlabeled and visually near-identical** (Bookings / Shop / Memberships /
Payments are indistinguishable). Affects every authenticated route at iPhone width.

### F4 · MED (app-wide) · Form-submit buttons render muted/disabled-looking
In-card primary **submit** buttons (`Create slot`, `Create client`, `Create membership`,
`Create product`, `Place order`, `Load`, `Search` on form pages) render in a muted grey-tan that
reads as **disabled / low-contrast**, while list-header CTAs (`New client`, `New slot`) and the 404
page's `Go to dashboard` render the correct vivid olive. This is a **button-variant/token
misapplication scoped to form-submit buttons**, not a theme-wide contrast problem.

### F5 · MED · Inverted action hierarchy
Secondary/`Back to …` buttons (heavy white pill with dark border) and `Add line item` render
**louder** than the muted primary submit (F4), inverting visual priority on every form page.

### F6 · MED · Raw GUID / ISO-UTC inputs instead of pickers
Multiple admin surfaces expose raw identifiers as free-text: `Client GUID` /`Product GUID`
(bookings, memberships filter, gamification, shop orders/new), `Recipient ID` (`client:abc123`),
and ISO-8601 UTC strings for date/time (`schedule/new`, `memberships/new`). Unusable for a real
studio operator; needs pickers/typeaheads and a date-time control.

### F7 · MED · `/admin/payments` and `/admin/payments/checkout` HTTP 500 — config/robustness — Bug #794
Both fail DI activation with `ArgumentException: …(Parameter 'privateKey')` from
`LiqPaySignatureService` when LiqPay config is absent, and (in Development) leak a full stack trace
to the browser. Config-dependent, but the app should fail soft / not register a hard dependency that
crashes the page when unconfigured.

### F8 · MED · `Settings` sidebar entry is a dead link → 404 — code defect — Bug #795
`MainLayout.razor:97` lists `Settings` → `/admin/settings`, but no `@page "/admin/settings"` exists,
so the entry routes to `/error/404`. Either build the page or remove the nav entry. (The 404 page
itself is correctly Washi-styled.)

### F9 · MED · Practitioner schedule/spaces silently redirect to dashboard
`/practitioner/schedule` and `/practitioner/spaces` bounce to `/dashboard` because the studio-owner
session has no `PlatformActorId` claim; the guard redirects with no empty/onboarding state. Also,
**no "Practitioner" section exists in the sidebar** — these pages are reachable only by direct URL.

### F10 · MED · List tables render headers as run-on text (no column grid)
`/admin/shop/products` and `/admin/shop/orders` render the header row
(`Name Category Price Stock Available`) as a single bold run-on line with no column separation.

### F11 · MED · Admin list pages show only a filter card, no list/empty-state region
`/admin/bookings` and `/admin/memberships` render only a "Filter by client" card with no result
area or "no items yet" copy beneath, so the page reads as truncated/incomplete on a fresh studio.

### F12 · MED · `/admin/attendance` returns Forbidden for the studio owner
The audit account (StudioOwner) hits an access-denied state on attendance; the `Forbidden` pill uses
the olive accent (reads like a normal status) rather than a neutral/lock treatment.

### F13 · MED · Landing page is half-empty below the fold
`/` is in fact Washi-designed (the page map's "exists, no design" note is **stale**), but only a hero
+ footer exist; the lower ~60% of the page is blank paper. Hero is also left-weighted on wide
desktop, underusing the viewport.

### F14 · LOW · Social-login buttons render giant provider logos
On `/account/sign-in` and `/account/register`, the `Sign in with Google` / `…Facebook` buttons
render the **provider brand logo as a full-width block image** filling the button, with the label
crammed into a corner — the icon is not constrained to inline size. (See
`account-sign-in__web.png`.)

## Per-route status

Legend: ✅ renders · 🟡 renders with issues · ⛔ 500 · ↪︎ redirect/gate · 404 dead link

| Route | Status | Key findings |
|-------|--------|--------------|
| `/` (landing, logged-out) | 🟡 | F13 |
| `/account/sign-in` | 🟡 | F14 |
| `/account/register` | 🟡 | F14 |
| `/account/forgot-password` | ✅ | clean |
| `/dashboard` | ✅ | F3 (iPhone) |
| `/admin/schedule` | ✅ | empty state OK; F3 |
| `/admin/schedule/new` | 🟡 | F4, F6 |
| `/admin/bookings` | 🟡 | F11, F4 |
| `/admin/bookings/new` | 🟡 | F4, F6 |
| `/admin/bookings/waitlist` | 🟡 | F4, F6 |
| `/admin/attendance` | ↪︎ | F12 (Forbidden) |
| `/admin/crm` | ✅ | clean (correct olive CTAs) |
| `/admin/crm/new` | 🟡 | F4, F5 |
| `/admin/memberships` | 🟡 | F6, F4, F11 |
| `/admin/memberships/new` | 🟡 | F6, F4 |
| `/admin/payments` | ⛔ | F7 |
| `/admin/payments/checkout` | ⛔ | F7 |
| `/admin/notifications` | 🟡 | load-error card; F5 |
| `/admin/notifications/preferences` | 🟡 | F4, F6 |
| `/admin/gamification` | 🟡 | F4, F6 |
| `/admin/settings` | 404 | F8 |
| `/admin/shop/products` | 🟡 | F10 |
| `/admin/shop/products/new` | 🟡 | F4, F5 |
| `/admin/shop/orders` | 🟡 | F10 |
| `/admin/shop/orders/new` | 🟡 | F6, F4, F5 |
| `/admin/content` | ⛔ | F1 |
| `/practitioner/profile` | ⛔ | F1 |
| `/practitioner/trust` | ⛔ | F1 |
| `/practitioner/collaborations` | ⛔ | F1 |
| `/practitioner/schedule` | ↪︎ | F9 |
| `/practitioner/spaces` | ↪︎ | F9 |

## What holds up well

The Washi system is consistent and on-brand wherever pages render: warm paper background, olive
accents, serif "ink" display headings, geometric line icons, and the 忍 seal are coherent across all
three viewports. The CRM list (`/admin/crm`) and the auth pages (sign-in/register/forgot-password,
aside from F14) are the cleanest surfaces. Empty states (e.g. `/admin/schedule`, `/admin/crm`) are
styled and centered. No horizontal-scroll or element-overflow was observed on rendering pages.

## Recommendations → follow-up work

1. **F1 (Bug #790)** and **F2 (Bug #791)** are functional defects, not design polish — fix first.
2. **F3 (Bug #793)** (mobile sidebar collapse + clipped seal) and **F4/F5** (button variant +
   hierarchy) are the highest-impact *design* fixes; both belong to Epic 1 (UI Foundation)
   primitives/shells.
3. **F6** (pickers vs raw GUIDs) is cross-cutting admin UX — schedule per module under Epic 4.
4. **F7 (Bug #794)** (payments hard dependency) and **F8 (Bug #795)** (dead Settings link) are quick
   correctness fixes.
5. Re-run this audit against a **data-populated** studio (seeded clients/bookings/products) to audit
   table/list density and overflow — the fresh-studio pass only exercised empty states.

> Gaps never built (per page map) were not captured: student ЛК (`/me/*`), discovery (`/classes`),
> student booking (`/book/{id}`), public profile (`/p/{slug}`), and the remaining system pages.
