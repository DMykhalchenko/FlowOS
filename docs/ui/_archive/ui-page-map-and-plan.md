# FlowOS — UI Page Map & Work Plan (Washi rollout)

Trace ID: TRC-UI-PLAN-001
Related: TRC-UI-SYSTEM-001, TRC-DESIGN-CONCEPT-001
Status: Planning — basis for GitHub epics/tasks

---

## Purpose

Map every UI surface to its archetype (per `archetypes.md` §4), identify
gaps, and group the work into epics ready to become GitHub issues.

Audience → device → archetype is the organising principle:
- Students → mobile browser → **Tenant-Mobile** (mandatory mobile-first)
- Practitioners / studios → tablet/laptop → **Admin**
- FlowOS platform itself → **Public-Marketing**

---

## Complete page map

### Public-Marketing (§4.4)
| Route | Page | Status |
|-------|------|--------|
| `/` | FlowOS platform landing | exists, no design |

### Tenant-Mobile (§4.1) — student-first, mobile mandatory
| Route | Page | Status |
|-------|------|--------|
| `/p/{slug}` | Practitioner public profile | **missing page**, mockup ready (washi-mobile) |
| `/classes` (discovery / client area) | Available classes, find practitioners | **GAP — not built** |
| `/book/{sessionId}` | Booking flow (student) | **GAP** — split from `/admin/bookings/new` |
| `/me/bookings` | My bookings (student ЛК) | **GAP — not built** |
| `/me/membership` | My membership (student ЛК) | **GAP — not built** |
| `/me/history` | My visit history (student ЛК) | **GAP — not built** |
| `<public-ns>/{slug}` | Public content page (about/prices/FAQ/custom) | **GAP** — UX spec: content-hub-ux-blueprint.md (#443); public namespace pending decision #4 |
| `<public-ns>/instructors` | Public instructor listing | **GAP** — UX spec: content-hub-ux-blueprint.md (#443) |

Note: "client area" splits into **discovery** (public, available classes) and
**student ЛК** (`/me/*`, requires login, personal bookings/membership/history).

### Tenant-Desktop (§4.2) — same content, wider
| `/p/{slug}` desktop enhancement of the mobile profile |

### Admin (§4.3) — practitioner/studio, desktop-first, must not break mobile
| Route | Page | Status |
|-------|------|--------|
| `/admin/schedule` | Slot list | washi-done |
| `/admin/schedule/new` | Create slot | washi-done |
| `/admin/bookings` | Booking list | washi-done — F6: client filter is still a raw `Client GUID` text input |
| `/admin/bookings/new` | Create booking | washi-done |
| `/admin/bookings/waitlist` | Waitlist | washi-done |
| `/admin/attendance` | Attendance | washi-done |
| `/admin/attendance/{id}` | Attendance for booking | washi-done |
| `/admin/crm` | Client list | washi-done |
| `/admin/crm/new` | Create client | washi-done |
| `/admin/crm/{id}` | Client card | washi-done |
| `/admin/memberships` | Membership list | washi-done |
| `/admin/memberships/new` | Create membership | washi-done |
| `/admin/payments` | Payment list | washi-done — iOS-2: status filter is a native `<select>` (cosmetic) |
| `/admin/payments/checkout` | Checkout | washi-done |
| `/admin/notifications` | Send notification | washi-done |
| `/admin/notifications/preferences` | Notification preferences | washi-done |
| `/admin/gamification` | Leaderboard / rewards | washi-done |
| `/admin/shop/products` | Product catalog | washi-done — **iOS-1: DataGrid overflows horizontally at 390px** (no scroll wrapper) |
| `/admin/shop/products/new` | Create product | washi-done |
| `/admin/shop/orders` | Orders | washi-done — **iOS-1: same DataGrid overflow** |
| `/admin/shop/orders/new` | Create order | washi-done |
| `/admin/content` | Content Hub list | washi-done (shell — #580; backing query is a flagged dependency) |
| `/admin/content/new`, `/admin/content/{id}` | Content page editor | **GAP** — UX spec: content-hub-ux-blueprint.md (#443) |
| `/admin/content/instructors` | Instructor presentation (feature/order) | **GAP** — UX spec: content-hub-ux-blueprint.md (#443) |

### Practitioner personal (§4.3 admin-variant) — teacher's own workspace
| Route | Page | Status | Note |
|-------|------|--------|------|
| `/practitioner/profile` | Edit own profile | **implemented** (#542/#543) | feeds `/p/{slug}` |
| `/practitioner/trust` | Own trust ledger | **implemented** (#544/#545) | §7: owner sees own raw entries; public sees aggregate only |
| `/practitioner/collaborations` | Studio collaborations | **implemented** (#544/#545) | StudioCollaboration state machine |
| `/practitioner/schedule` | Personal schedule | **implemented** (#550/#551) | cross-studio calendar, day/week/month views |
| `/practitioner/spaces` | Space / venue management | **implemented** (#550/#551) | SpaceTile grid per collaborating studio |

### System pages (§ new — no archetype yet) — NONE EXIST
| Route | Page | Status |
|-------|------|--------|
| `/account/sign-in` | Login | **GAP** |
| `/account/sign-out` | Logout confirm | **GAP** |
| `/account/register` | Register | **GAP** |
| `/account/forgot-password` | Forgot password | **GAP** |
| `/account/reset-password` | Reset password | **GAP** |
| `/account/verify-email` | Email verification | **GAP** |
| `/error/404` | Not found | **GAP** |
| `/error/403` | Forbidden | **GAP** |
| `/error/500` | Server error | **GAP** |

---

## Gap summary

Pages that exist but lack design: **1** (platform landing `/` — repaint tracked under the landing epic)
Pages missing entirely: `/p/{slug}`
Gaps never built: student ЛК (`/me/bookings`, `/me/membership`, `/me/history`),
discovery (`/classes`), student booking flow (`/book/{id}`), all 9 system pages.

System pages are the most urgent missing class — there is no login, logout, or
error handling. Nothing ships without these.

---

## Epics for GitHub

Each epic needs (per issue requirements): `type:epic`, `priority:P*`, milestone,
`Trace Scope:`, `Coverage Goal:`. Tasks under them need parent relation, trace
IDs, command/query scope.

### EPIC 1 — UI Foundation (washi design system)
Trace Scope: TRC-UI-SYSTEM-001, TRC-DESIGN-CONCEPT-001
Milestone: M0 · Priority: P0 · Blocks: every other UI epic

Tasks:
1. Implement washi token sets (light + dark) as CSS custom properties under
   `[data-theme]`; wire `prefers-color-scheme` + persisted override.
2. Build washi grain texture utility (SVG noise, multiply/overlay, mobile freq).
3. Icon set — geometric line system, per-module set (§2.3). One sprite/source.
4. Logo seal 忍 component (sizes 16/24/32/64, take + ochre variants).
5. Core `Flow*` primitives revalued to washi: FlowButton, FlowInput, FlowSelect,
   badges (status/tier/streak/delta), brush divider, section label.
6. Layout shells: FlowSidebar (admin), FlowMobileNav (tenant), FlowTopBar.
7. Theme switch control + docs.

### EPIC 2 — System & Auth pages
Trace Scope: TRC-UI-SYSTEM-001
Milestone: M0 · Priority: P0 · Depends: Epic 1

Tasks: sign-in, sign-out, register, forgot-password, reset-password,
verify-email (Tenant-Mobile-ish centered card), 404 / 403 / 500 error pages.
Archetype: centered single-column washi card, works mobile + desktop.

### EPIC 3 — Tenant student surfaces (mobile-first)
Trace Scope: TRC-UI-PPP-001, TRC-UI-SYSTEM-001
Milestone: M1 · Priority: P1 · Depends: Epic 1

Tasks (each Tenant-Mobile archetype §4.1):
1. `/p/{slug}` practitioner public page (spec: practitioner-public-page-spec.md).
2. `/classes` discovery — available classes + practitioner search.
3. `/book/{sessionId}` booking flow (split student-facing from admin create).
4. `/me/bookings` student ЛК — my bookings.
5. `/me/membership` student ЛК — my membership.
6. `/me/history` student ЛК — visit history.
7. FlowMobileNav for `/me/*` logged-in client area.

### EPIC 4 — Admin surfaces (washi repaint + structure)
Trace Scope: TRC-UI-SYSTEM-001
Milestone: M1–M3 (by module) · Priority: P1–P2 · Depends: Epic 1

Tasks grouped by module (Admin archetype §4.3, must not break < md):
1. Schedule (list + new)
2. Bookings (list + new + waitlist)
3. Attendance (list + detail)
4. CRM (list + new + card)
5. Memberships (list + new)
6. Payments (list + checkout)
7. Notifications (send + preferences)
8. Gamification (leaderboard — mockup ready)
9. Shop (products, products/new, orders, orders/new)
10. `/admin/content` Content Hub (build missing page)

### EPIC 5 — Practitioner personal workspace ✓ (M5, #507)
Trace Scope: TRC-PRACTITIONER-FIRST-001, TRC-UI-SYSTEM-001
Milestone: M5 · Priority: P1 · Depends: Epic 1

All tasks implemented (#542–#551, Washi-styled):
1. `/practitioner/profile` — edit own profile (feeds public `/p/{slug}`).
2. `/practitioner/trust` — own raw entry list (§7: visible to owner only).
3. `/practitioner/collaborations` — StudioCollaboration state machine UI.
4. `/practitioner/schedule` — cross-studio calendar, day/week/month views.
5. `/practitioner/spaces` — SpaceTile grid per collaborating studio.

### EPIC 6 — Public-Marketing landing
Trace Scope: TRC-DESIGN-CONCEPT-001
Milestone: M3 (SEO/public readiness) · Priority: P2 · Depends: Epic 1

Task: `/` FlowOS platform landing — Public-Marketing archetype (§4.4), dark-first
washi, build-in-public section.

---

## Suggested sequencing

```
Epic 1 (Foundation, M0, P0)  ── blocks all
   └─► Epic 2 (System/Auth, M0, P0)      ── nothing ships without login/errors
        └─► Epic 3 (Tenant student, M1)   ── primary audience
        └─► Epic 5 (Practitioner, M1)     ── parallel with Epic 3
              └─► Epic 4 (Admin, M1–M3)    ── by module, follows backend readiness
                    └─► Epic 6 (Landing, M3)
```

Rationale: Foundation unblocks everything. Auth/errors are launch-blocking and
trivial to forget. Students are the primary audience → tenant surfaces before
admin polish. Admin repaint can proceed module-by-module as backend lands. The
platform landing is last — it sells a product that must first exist.

---

## Cleanup / deletion notes

- Prior `design-policy.md` (Inter/JetBrains, Radzen baseline, mint tokens) is
  superseded on palette/typography by washi. Keep the doc for component-naming
  and Radzen-admin guidance; flag the palette/type sections as replaced.
- Prior mint-green `design-concept` content fully replaced by washi (done).
- The three original prototype HTMLs (admin-content-hub, admin-gamification-points,
  practitioner-profile) and the earlier design-correction prompt are obsolete —
  superseded by the washi reference mockups. Safe to archive/delete.

---

## References

- `docs/ui/archetypes.md` — the build system (foundations, components, archetypes)
- `docs/product/design-concept.md` — washi palette, typography, logo, texture
- `docs/ui/pages/<route>/mockup.html` & `docs/ui/components/<Name>/mockup.html` — reference mockups
- `docs/ui/pages/p/[slug]/spec.md` — first page behaviour spec
- `docs/process/project-management/milestones-roadmap.md` — M0–M4 targets
- `docs/process/definition-of-done.md` — task completion gates
