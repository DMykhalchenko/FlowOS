# UI Fitness Analysis — Admin + System Archetypes

Trace ID: TRC-UI-FITNESS-001
Status: VERIFIED 2026-06-11. Element composition verified against `.razor` markup in `src/Web/FlowOS.Web/`.
Method: ux-foundation.md (TRC-UX-FOUNDATION-001) — each canonical element assessed against archetype + audience + device matrix + two contracts.
Related:
- ui-page-element-inventory.md (TRC-UI-ELEMENT-INVENTORY-001) — source inventory
- ui-system-spec.md §4 (TRC-UI-SYSTEM-001) — archetype definitions
- ui-forms-fix-brief.md (TRC-UI-FORMS-FIX-001) — existing fix plan for forms/inputs
- .claude/skills/frontend-ux/references/archetypes.md — canonical element sets + defect index
- GitHub Issues: #935–#940 (existing tracked defects)

---

## How to read

- **Fitness**: Fit ✓ / Unfit ✗ / Partial ~
- **Priority**: P1 launch-blocking · P2 important · P3 polish
- **Tracked by**: existing GitHub issue number (do not duplicate)
- **New issue**: issue to create (see §Issue index at end)
- Analysis is archetype-first: fixing the canonical set closes many pages at once.
- Flow-line: not assessed here — deferred; only the non-load-bearing invariant is relevant (confirmed: no pages have flow-line yet, no violation possible).

---

## Archetype 1: Admin list/index

**Pages:** Bookings, Payments, Memberships, Attendance, Schedule, Shop Products, Shop Orders, Notifications, Gamification, Content, CRM

**Audience:** Studio admin / receptionist / owner — knows clients by **name**, never by UUID.
**Device:** Tablet/laptop primary; must not break at 390px.

### Canonical element: Filter input

| Element | Fitness | Problem | Alternative | Priority | Tracked |
|---------|---------|---------|-------------|----------|---------|
| `FlowInput Placeholder="Client GUID"` (Bookings, Memberships) | ✗ | Expects a raw UUID. Studio admin knows clients by name/email. `CanSearch` validates with `Guid.TryParse` — the input literally rejects readable text. | Replace with **FlowClientPicker** (already exists: used in `/admin/bookings/new`, `/admin/payments/checkout`). Search by name/email → select from results → GUID flows through internally, never visible. | P2 | #935 |
| `FlowInput Placeholder="Paste booking ID"` (Attendance) | ✗ | Same pattern: raw booking GUID lookup. No admin workflow involves knowing a booking UUID. | Replace with **FlowClientPicker** → on client selected, show their upcoming/recent bookings → select → navigate to `/admin/attendance/{id}`. | P2 | **#943** |
| `<select class="flow-select">` (Payments — status filter) | ✗ | Native HTML `<select>` bypasses washi theming. Wrong focus ring, wrong bg (`--paper-2` missing), breaks iOS visual consistency. | Replace with **FlowSelect** component (same options). | P3 | #937 |
| `<select class="flow-select">` (Notifications — channel) | ✗ | Same native-select defect, plus the full form has technical fields (see form row below). | Replace with **FlowSelect** for channel; see form row below for the rest. | P3 | #937 |

### Canonical element: Table/grid cell display

| Element | Fitness | Problem | Alternative | Priority | Tracked |
|---------|---------|---------|-------------|----------|---------|
| Raw GUID cells: `booking.Id`, `booking.SlotId` (Bookings) | ✗ | UUID columns have no meaning to a studio admin. Cannot be acted on. Take up column width needed for useful data. | Remove Booking ID and Slot ID columns. Replace with: client name (resolved from CRM) + class/slot title + datetime. Add "View" action link if detail page exists. | P2 | #936 |
| Raw GUID cells: `p.OrderId`, `p.ClientId` (Payments) | ✗ | Same: internal IDs with no business meaning. | Replace Order ID with short reference or remove; replace Client ID with client name (resolved). | P2 | #936 |
| Raw GUID cells: `m.Id` (Memberships) | ✗ | Membership ID UUID in column. | Remove column or replace with short human label. | P2 | #936 |
| Raw GUID cells: `o.Id`, `o.ClientId` (Orders) | ✗ | Order ID and Client ID as UUID. | Remove Order ID or show short reference; replace Client ID with client name. | P2 | #936 |
| ISO datetime: `.ToString("g")` (Bookings, Payments, Memberships, Orders) | ✗ | `.ToString("g")` shows `"6/11/2026 3:00 PM"` — culture-dependent, not timezone-annotated. Studio admin expects studio-local datetime. | Format with studio timezone: `"{DayMon} {HH:mm}"` pattern. Store UTC as-is; presentation layer converts. See ui-forms-fix-brief.md §4. | P2 | #936 |
| UTC columns: `StartUtc.ToString("g")`, header "Start (UTC)" (Schedule) | ✗ | Column explicitly labelled "(UTC)". Studio admin schedules classes in local time — UTC display requires mental timezone arithmetic. | Rename columns to "Start" / "End"; format in studio timezone. Same approach as above. | P2 | **#945** |
| ISO 8601 UTC: `.ToString("u", ...)` (Notifications grid) | ✗ | Format `"2026-06-11 14:30:00Z"` — machine-readable, not human. | Format as date+time in studio timezone or at minimum `"{Day Mon, HH:mm}"`. | P2 | #936 |
| Technical values: "Template", "Recipient" ref, "Correlation" key columns (Notifications) | ✗ | Grid shows internal system keys (`attendance.present`, `client:abc`) — opaque to any business user. Notifications page is accessed by receptionists and studio admins. | Resolve template key to a human label; resolve recipient ref to client name; hide or truncate correlation key. If page is primarily operational/debug, gate it behind a developer role. | P2 | **#946** |

### Canonical element: Data grid layout

| Element | Fitness | Problem | Alternative | Priority | Tracked |
|---------|---------|---------|-------------|----------|---------|
| `FlowDataGrid` no column widths — Shop Products (5 cols), Shop Orders (6 cols) | ✗ | At 390px: table wider than viewport, no `overflow-x: auto` scroll wrapper → content is cut. | Add explicit `Width` to `FlowDataGridColumn`. On mobile: prioritise 2–3 columns; hide lower-priority ones (`display: none` at `<sm`). | P2 | #938 |
| `FlowDataGrid` no column widths — Payments (7 cols) | ✗ | 7 columns (Order ID, Client ID, Amount, Description, Status, Created, Completed) — worst-case overflow. After GUID cleanup (cols reduced to ≤4), overflow may resolve naturally. Fix after #936. | Same: add widths; or fix column count first via #936. | P2 | **#944** |
| `FlowDataGrid` no column widths — Memberships (6 cols) | ✗ | After GUID cleanup, 5 cols remain. Still overflows at 390px with long "Valid until" datetime. | Same: add widths + datetime truncation at mobile. | P2 | **#944** |
| `FlowDataGrid` no column widths — Notifications (6 cols) | ✗ | After cleanup, fewer cols. Overlap with NEW-4. | Fix in NEW-4 scope. | P2 | **#944** |
| Native `<table class="flow-table">` (Bookings, Schedule) | ~ | Functionally fine. Bookings uses `<table>` instead of `FlowDataGrid` — no paging, no column width API. | Not a defect per se. After #936 (GUID cleanup + datetime fix), columns will be narrower. Re-evaluate overflow at that point. Keep as-is unless overflow persists post-fix. | P3 | — |

### Canonical element: Page header and primary action

| Element | Fitness | Problem | Alternative | Priority | Tracked |
|---------|---------|---------|-------------|----------|---------|
| Primary action ("New X") top-right in page header | ✓ | Correct for Admin archetype on desktop. | — | — | — |
| Primary action at 390px — top-right header | ~ | On phone, top-right is the hardest thumb reach (HIG ergonomics). However Admin archetype is desktop-primary; admin on phone is edge case. Acceptable for now. | For future mobile Admin hardening: move "New X" to a FAB or sticky bottom on phone. Not required before launch. | P3 | — |

### Verified-clean admin list pages (no defects in this archetype)

CRM list (`/admin/crm`) — FlowInput name/email search + FlowDataGrid — **CLEAN**.
Gamification (`/admin/gamification`) — FlowClientPicker, no raw GUIDs — **CLEAN** (previous defect resolved).
Content Hub list (`/admin/content`) — text filter buttons, no raw inputs — **CLEAN**.

---

## Archetype 2: Admin create/edit form

**Pages:** Schedule/new, Bookings/new, CRM/new, Memberships/new, Payments/checkout, Shop/products/new, Shop/orders/new, Notification preferences.

**Audience:** Studio admin/owner.
**Device:** Tablet/laptop primary; form ≤640px required.

### Element fitness

| Element | Fitness | Problem | Alternative | Priority | Tracked |
|---------|---------|---------|-------------|----------|---------|
| `<input type="checkbox">` (Notification preferences page) | ✗ | Native checkbox on washi surface. Wrong token bg, focus ring, size. | Replace with Flow toggle or washi-themed checkbox component. | P3 | #939 |
| Native `<form method="post">` + `<button>` for OAuth toggles (Studio Settings) | ~ | Architecturally correct for server-side OAuth CSRF forms. The native form approach is intentional. Visual gap: button does not match FlowButton washi style. | Keep native form (auth architecture); skin the submit button to match FlowButton styling via CSS. | P3 | #939 |
| Form width (most pages) | ✓ | `flow-panel` container constrains form width to ≤640px. Verified correct. | — | — | — |
| Form controls on verified-clean pages | ✓ | Schedule/new, Bookings/new, CRM/new, Memberships/new, Checkout, Shop/products/new, Shop/orders/new — all use FlowForm/FlowField/FlowInput correctly. | — | — | — |
| Suspend reason input (Memberships): `Placeholder="e.g. client.request"` | ~ | Technical format hint ("client.request" = internal reason code) shown to studio admin. Minor; the suspend form is rarely used and reason is freetext. | Replace placeholder with human example: `"e.g. unpaid invoice"`. Low risk. | P3 | — |

---

## Archetype 3: Admin detail / settings

**Pages:** CRM client card, Settings hub, Studio settings, Telegram settings.

| Page | Fitness | Notes |
|------|---------|-------|
| `/admin/crm/{id}` client card | ✓ | dl display, FlowInput edit mode, FlowButton actions — clean. |
| `/admin/settings` hub | ✓ | Navigation links only — clean. |
| `/admin/settings/studio` | ~ | FlowForm + FlowField clean. Native form for OAuth toggle buttons (see Archetype 2 row above). Not blocking. |
| `/admin/settings/telegram` | ✓ | FlowForm + FlowField + FlowInput — clean. |
| `/admin/settings/branding`, `/localization`, `/integrations`, `/team`, `/audit` | — | Pages DO NOT EXIST. Not an assessment issue — build GAPs. |

---

## Archetype 4: System / auth

**Pages:** sign-in, register, forgot-password, reset-password, sign-out, verify-email, error pages.

All exist as server-side MVC (native `<form method="post">`) — **architecturally correct** for ASP.NET Core Identity.
Gap: not washi-styled. Users land on bare default Identity UI.
**Tracked:** #940 (P1 task — washi styling of auth pages).

---

## Archetype 5: Tenant-Mobile (student-first)

**All pages are GAP** — not built yet. No fitness analysis possible.
Build will use the Tenant-Mobile archetype from ui-system-spec.md §4.1 + layout-ergonomics.md mobile rules.
Primary concern when building: mobile-first layout, touch targets ≥44px, sticky bottom CTA, FlowMobileNav.

---

## Archetype 6: Public-Marketing

**Status:** Landing page (`/`) — PR #934 open, not yet merged.
Assessment deferred to landing-modernization-fix-brief.md and the PR review.

---

## Build-order priority stack

Per ux-foundation.md §4 (atomic bottom-up), fixing lower levels fixes many pages at once:

```
Priority stack (highest → lowest)

P2/S2 — Level 3 Organisms (filter inputs, data display, grids):
  NEW-1  Attendance GUID lookup → FlowClientPicker
  #935   Bookings + Memberships GUID filter → FlowClientPicker
  #936   Raw GUIDs + ISO datetime in table cells (7 pages) → human-readable data
  NEW-3  Schedule UTC column display → studio-timezone formatting
  NEW-4  Notifications form technical fields → structured controls
  #937   Native <select> → FlowSelect (Payments, Notifications)
  #938   DataGrid overflow — Shop Products + Shop Orders
  NEW-2  DataGrid overflow — Payments + Memberships + Notifications

P2/S2 — Level 4 Templates (auth, timezone):
  #940   Auth pages — washi styling (sign-in, register, forgot, reset, sign-out)

P3/S3 — Level 1 Atoms (native controls):
  #939   Native checkbox + OAuth button skin (Notifications preferences, Studio settings)

Deferred:
  Flow-line overlay — Level over templates; geometry not authored; no pages have anchors yet.
  Tenant-Mobile GAP pages — Epic 3 (#506).
  Admin settings gaps — Epic 4 submodules (Branding, Localization, Integrations, Team, Audit).
```

### Dependency note

#936 (GUID + ISO in table cells) and #938 / NEW-2 (DataGrid overflow) are coupled:
removing GUID columns from Payments and Memberships reduces column count from 7→4 and 6→4,
which may resolve the overflow without explicit width additions.
**Fix #936 first, then re-assess overflow.**

---

## Issue index

### Existing issues (do not duplicate — reference only)

| Issue | Defect | Pages |
|-------|--------|-------|
| #935 | Raw GUID placeholder in filter inputs | Bookings, Memberships |
| #936 | Raw GUIDs + ISO datetime in table cells | Bookings, Payments, Memberships, Schedule, Orders, Notifications, Attendance dl |
| #937 | Native `<select>` instead of FlowSelect | Payments, Notifications |
| #938 | FlowDataGrid overflow at 390px | Shop Products, Shop Orders |
| #939 | Native HTML controls (checkbox, OAuth button) | Notification preferences, Studio settings |
| #940 | Auth pages — washi styling | All auth routes |

### New issues to create (from this analysis)

| Issue | Type | Title | Parent | Priority | Severity |
|-------|------|-------|--------|----------|---------|
| #943 | Bug | Attendance — raw booking ID lookup (FlowInput expects GUID) | #838 | P2 | S2 |
| #944 | Bug | FlowDataGrid overflow at 390px — Payments, Memberships, Notifications | #508 | P2 | S2 |
| #945 | Bug | Schedule list — class times shown in UTC instead of studio timezone | #508 | P2 | S2 |
| #946 | Task | Notifications admin form — replace technical placeholder fields with structured controls | #508 | P2 | — |
