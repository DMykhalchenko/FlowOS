# FlowOS — UI/UX Visual Audit (2026-06)

Trace ID: TRC-UI-VISUAL-AUDIT-001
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
(**Correction:** the second pass below — real-device iOS, finding **iOS-1** — found genuine
DataGrid horizontal overflow that the Chrome DevTools emulation missed.)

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

---

## Second pass — real-device iOS (2026-06-10)

The first pass used Chrome DevTools **emulation** at 393px. This pass re-walks a subset of the
authenticated admin surface on a **real iPhone (Safari, ~390px CSS width)** against the same Local
Development stack and a freshly-provisioned studio. Real Safari exercises native form controls,
momentum scroll, and intrinsic table widths that emulation does not — which is why it both **found
new defects** and **confirmed several first-pass items are now fixed** in current `main`.

Screenshots are committed under [`audit-783/mobile/`](audit-783/mobile/) (8 routes):
`shop-products-overflow`, `scheduling-new-slot`, `bookings-new`, `notifications-error`,
`crm-clients`, `payments-native-select`, `bookings-filter-raw-guid`, `memberships-new`.

### New findings (real device only)

#### iOS-1 · HIGH (mobile) · Real horizontal overflow on Shop list grids — code defect
`/admin/shop/products` (and `/admin/shop/orders`) overflow horizontally on the real device: the
`NAME · CATEGORY · PRICE · STOCK · AVAILABLE` grid runs off the right viewport edge and `AVAILABLE`
is clipped off-screen, dragging the whole page into horizontal scroll. Root cause: `FlowDataGrid`
wraps `RadzenDataGrid` and its CSS (`.flow-data-grid .rz-data-grid { overflow: hidden }`,
`wwwroot/css/app.css`) has **no horizontal-scroll wrapper** — at 390px the grid's intrinsic column
width exceeds the viewport, so the enclosing `.flow-panel`/page widen instead of the grid scrolling
within its own bounds. This directly contradicts the first pass's emulated "no overflow observed"
note (F10 only caught the run-on header). Fix: wrap the grid in an `overflow-x: auto` scroll
container (or a card-per-row mobile layout) in `FlowDataGrid`. → candidate Bug.

#### iOS-2 · LOW · Native `<select>` for the Payments status filter — cosmetic
`/admin/payments` "Filter by status" is a bare native `<select class="flow-select">`
(`PaymentListPage.razor:37-43`). On iOS Safari it renders the **system picker control** (system
double-chevron, system font, white fill), visually inconsistent with the inset tan washi inputs
around it. The `flow-select` class styles the box but cannot restyle the native control/chevron on
iOS. Consider a Flow* select primitive or a custom-styled control.

### Confirmed on real device (still open)

| First-pass finding | Real-device evidence |
|--------------------|----------------------|
| **F4** muted/disabled-looking form submit buttons | `Create slot` / `Create booking` / `Create membership` all render muted sage — confirmed (`scheduling-new-slot`, `bookings-new`, `memberships-new`). |
| **F5** inverted action hierarchy | `Back to …` pills read louder than the muted submit on every form — confirmed. |
| **F6** raw GUID input (bookings filter) | `/admin/bookings` still exposes a free-text `Client GUID` (`BookingListPage.razor:34-40`, a `FlowInput`) instead of a client picker — confirmed (`bookings-filter-raw-guid`). |
| Notifications load-error card | `/admin/notifications` shows the styled `Notifications unavailable / Retry` error state — confirmed (`notifications-error`). |

### Status changes since the first pass (verified in `main` source)

| Finding | New status | Evidence |
|---------|-----------|----------|
| **F2 (Bug #791)** no sign-out control | ✅ **Resolved** | Header now renders a `Sign out` button — `MainLayout.razor:49-53` (POST `/account/logout`); visible in every real-device capture. |
| **F7 (Bug #794)** payments HTTP 500 on missing LiqPay key | ✅ **Resolved** | `/admin/payments` renders; `LiqPaySignatureService` accepts an empty key at construction and raises a typed `payment.liqpay_not_configured` only when signing is attempted — `LiqPaySignatureService.cs:13-16`. |
| **F6** ISO-8601 UTC date/time inputs | ✅ **Resolved (date/time half)** | `schedule/new` and `memberships/new` now show formatted local pickers (`10.06.2026, 10:00`), not ISO strings (`scheduling-new-slot`, `memberships-new`). The **raw-GUID half remains open** (see F6 above). |
| **F3 (Bug #793)** collapsed sidebar overlaps header / clips 忍 seal at iPhone width | ⚠️ **Not reproduced** | On the real device the mobile header renders cleanly — ☰ + `STUDIO` eyebrow + studio name + `Sign out` + theme toggle, no clipped seal or icon-rail overlap. Only a subset of routes was captured; confirm across all authenticated routes before closing #793. |

> Method note: this is a single-operator manual pass on a fresh (empty) studio, so list/table
> **density** under real data is still unaudited (carries over first-pass recommendation #5). The
> iOS-1 overflow was visible even empty because the grid header alone exceeds 390px.
