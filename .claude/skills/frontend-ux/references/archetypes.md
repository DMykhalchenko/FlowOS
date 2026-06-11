# Page Archetypes

Sources: ui-system-spec.md §4 (TRC-UI-SYSTEM-001), ui-page-element-inventory.md (TRC-UI-ELEMENT-INVENTORY-001)
Status: SETTLED archetype definitions. Page inventory verified 2026-06-10.

---

## The four archetypes

A task says "build X as archetype Y." Every page is an instance of one of these — no new archetypes without a design decision.

---

### Archetype 1: Tenant-Mobile (student-first)

Primary for: practitioner public page, booking flow, client area (`/p/{slug}`, `/classes`, `/book/{id}`, `/me/*`)

Designed from **375px up**; desktop is enhancement.

```
[notch-aware top bar: brand + share]    (~42px top pad)
[hero: avatar, name (serif), disciplines, tier badge]
[brush divider]
[section: vertical card list]
[spacer]
[STICKY bottom CTA — full-width, height-bounded, glow, safe-area]
( + FlowMobileNav if logged-in client area )
```

Rules:
- Touch targets ≥ 44px hit area
- Sticky primary action (lower portion of screen, thumb reach)
- Vertical stacking; horizontal scroll only for peripheral lists
- Grain baseFrequency 0.75 on mobile
- Bottom CTA: `padding-bottom: max(16px, env(safe-area-inset-bottom))`

---

### Archetype 2: Tenant-Desktop

Primary for: practitioner public page (web), booking (web)

Two-column where useful (profile sticky left + content right). Same tokens, relaxed spacing (`--sp-8`+). CTA returns to bounded width, not full-bleed.

---

### Archetype 3: Admin (practitioner / studio)

Primary for: gamification, content hub, schedule, clients, payments (`/admin/*`, `/practitioner/*`)

Designed from tablet/desktop; must not break on mobile (sidebar collapses to drawer or bottom-nav below md).

```
[sidebar: paper-deep, brand, nav, workspace footer]
[main:
   [topbar: page title (serif) + tabs/segmented + primary action]
   [content: board/list (flex 1) + optional right rail (metrics/actions)]
]
```

Rules:
- Dense spacing (card pad `--sp-3`–`--sp-4`, row gap `--sp-2`)
- `FlowDataGrid` for lists
- Right rail for metrics + grant/action panels
- No modals as primary workflow (dedicated pages/panels instead)
- No full-width forms; ≤ 640px max-width

---

### Archetype 4: Public-Marketing

For FlowOS's own landing only (`/`). Dark-first washi (sumi night), Mincho hero headlines, generous rhythm, build-in-public honesty section. Separate from tenant surfaces.

---

## Responsive breakpoints

| Breakpoint | Behaviour |
|-----------|-----------|
| `< sm` (375–639) | Single column. Sidebar → bottom nav / drawer. Sticky CTA. Stacked meta. |
| `sm–md` (640–1023) | Single column wider; tenant cards roomier; admin sidebar may persist on tablet. |
| `≥ md` (1024+) | Two-column tenant; full admin sidebar + main + rail. |

---

## Admin archetype canonical element set

Verified against `.razor` markup (2026-06-10). Fixing this set fixes all Admin list pages at once.

| Element | Component | Flag |
|---------|-----------|------|
| Page header (eyebrow + title) | shell | serif title, uppercase eyebrow |
| Primary action (top-right) | `FlowButton` (primary) | placement under question on mobile |
| Filter/search panel | `FlowFilterBar` | often wraps a single control in a big panel |
| Filter input | `FlowInput` | raw GUID placeholder on Bookings/Memberships → #935 |
| Filter select | `FlowSelect` / native | native `<select>` on Payments/Notifications → #937 |
| Result table | `FlowDataGrid` | iOS-1 overflow at 390px (Shop) → #938 |
| Raw GUIDs/ISO datetimes in cells | — | 7 pages → #936 |
| Empty state | `FlowEmptyState` | |
| Top bar | `FlowTopBar` | |
| Sidebar nav | `FlowSidebar` | |

Per-page deviations:

| Route | Issue |
|-------|-------|
| `/admin/bookings` | raw GUID placeholder + raw GUID/ISO in cells (#935, #936) |
| `/admin/payments` | native `<select>` + raw GUID/ISO (#937, #936) |
| `/admin/memberships` | raw GUID placeholder + raw GUID/ISO (#935, #936) |
| `/admin/attendance` | raw Booking GUID in filter + summary (#935) |
| `/admin/schedule` | ISO datetime in cells (#936) |
| `/admin/shop/products` | FlowDataGrid overflow at 390px (#938) |
| `/admin/shop/orders` | overflow + raw GUID/ISO (#938, #936) |
| `/admin/notifications` | native `<select>` + technical placeholders + ISO datetime (#937, #936) |
| `/admin/settings/studio` | native `<form>` + `<button>` for OAuth toggles (#939) |
| `/admin/notifications/preferences` | native `<input type="checkbox">` (#939) |

Clean pages (no defects): `/admin/crm`, `/admin/gamification`, `/admin/content`, `/admin/schedule/new`, `/admin/bookings/new`, `/admin/crm/new`, `/admin/memberships/new`, `/admin/payments/checkout`, `/admin/shop/products/new`, `/admin/shop/orders/new`, `/admin/settings`, `/admin/settings/telegram`.

---

## GitHub defect index (created 2026-06-10)

| Code | Issue | Title | Parent | Severity |
|------|-------|-------|--------|---------|
| F6 | #935 | Admin list filters — raw GUID placeholder text | #838 | S2 |
| — | #936 | Admin data grids — raw GUIDs and ISO datetime strings (7 pages) | #508 | S2 |
| iOS-2 | #937 | Admin list filters — native `<select>` instead of FlowSelect | #838 | S3 |
| iOS-1 | #938 | FlowDataGrid — horizontal overflow at 390px (Shop) | #508 | S2 |
| — | #939 | Admin settings/notifications — native HTML controls | #838 | S3 |
| — | #940 | Auth pages — washi styling (sign-in, register, forgot, reset, sign-out) | #505 | P1 task |

---

## Gap pages (not yet built, as of 2026-06-10)

**Tenant-Mobile (all GAP):** `/p/{slug}`, `/classes`, `/book/{sessionId}`, `/me/bookings`, `/me/membership`, `/me/history`, public content pages.

**Admin settings (NOT EXIST):** `/admin/settings/branding`, `/admin/settings/localization`, `/admin/settings/integrations`, `/admin/settings/team`, `/admin/settings/audit`.

**System/auth (exist, not washi-styled):** `/account/sign-in`, `/account/register`, `/account/forgot-password`, `/account/reset-password`, `/account/sign-out` — tracked as #940.

**Error pages (GAP):** `/error/404`, `/error/403`, `/error/500`.
