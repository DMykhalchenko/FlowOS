# UI Page → Element Inventory (for fitness analysis)

Trace ID: TRC-UI-ELEMENT-INVENTORY-001
Status: VERIFIED against .razor markup (2026-06-10). Element composition is
authoritative. Fitness/Alternatives columns are intentionally empty — filled in
the analysis pass.
Related (composed-with, not duplicated):
- ui-page-map-and-plan.md (TRC-UI-PLAN-001) — the authoritative ROUTE list, status, epics
- information-architecture.md (product + UI) — route groups, shells, archetypes
- component-catalog.md (TRC-UI-BLUEPRINT-001) — the Flow* element vocabulary used below
- ux-foundation.md (TRC-UX-FOUNDATION-001) — the method the later analysis will apply
- ui-system-spec.md §4 — archetype definitions

---

## Purpose & method

The page map answers *what pages exist*. This document answers the next question
down: *what elements are on each page* — so we can later analyse, per element,
**(a) is it appropriate here, (b) what are the alternatives.** Inventory first,
analysis second; they are kept as separate steps so the analysis runs on a
complete, verified list rather than a half-list.

Two columns are intentionally left for the **second pass** (the analysis), not
filled now:
- **Fitness** — is this element the right choice for this page/archetype/audience?
- **Alternatives** — candidate replacements to evaluate.

This separation is deliberate: filling them now would bias the inventory. They're
filled in a later, dedicated analysis pass against ux-foundation.md.

**Honesty note on source:** routes come from the repo-derived page map (trusted).
The *element composition* of built pages is reconstructed from session screenshots
and the component-catalog — it is a strong first draft but **not authoritative**.
Claude Code must verify each page's real element list against its `.razor` markup
and correct this doc before the fitness pass is finalised. Unbuilt/GAP pages list
*planned* elements from their specs, marked accordingly.

---

## How to read the tables

- **Archetype** groups pages so analysis runs per-archetype (shared elements
  analysed once), per ux-foundation §4 (templates) — not 40 pages one-by-one.
- **Elements** use component-catalog names (FlowButton, FlowFilterBar, …) where
  known; raw HTML controls (native `<select>`, raw GUID input) are flagged as
  such because they are exactly the fitness questions.
- **State** mirrors the page map: washi-done / GAP / missing / implemented.
- **Known issues** carries forward the defects already logged in the page map
  (F6 GUID filter, iOS-1 grid overflow, iOS-2 native select) so the analysis
  doesn't rediscover them.

---

## ARCHETYPE: Admin list/index (§4.3)
Pages sharing this archetype: CRM list, Bookings list, Payments list, Memberships
list, Attendance list, Schedule list, Shop products, Shop orders, Gamification,
Content list. **Analyse the archetype once, then note per-page deviations.**

Canonical element set (observed):
| Element | Component | Notes / flag | Fitness | Alternatives |
|---|---|---|---|---|
| Page header (eyebrow + title) | (shell) | serif title, uppercase eyebrow | — | — |
| Primary action (top-right) | FlowButton (primary) | "New X" — placement under question | — | — |
| Filter/search panel | FlowFilterBar / raw | often wraps a single control in a big panel | — | — |
| Filter input | FlowInput / raw GUID | **raw GUID placeholder on Bookings (F6), Memberships** | — | — |
| Filter action | FlowButton | "Search"/"Load" — ghost, weak, left-aligned | — | — |
| Result table | FlowDataGrid (Radzen) | **iOS-1 overflow at 390px (Shop)** | — | — |
| Empty state | FlowEmptyState | "No X found" + guidance | — | — |
| Top bar (studio, email, sign-out, theme) | FlowTopBar | — | — | — |
| Sidebar nav | FlowSidebar | fixed (icons/active state done) | — | — |

Per-page deviations (verified):
| Route | Page | State | Deviation / known issue |
|---|---|---|---|
| `/admin/crm` | Client list | washi-done | FlowInput name/email search — clean |
| `/admin/bookings` | Booking list | washi-done | **F6: FlowInput placeholder shows "Client GUID" + raw GUID/ISO datetime in table cells** |
| `/admin/payments` | Payment list | washi-done | **iOS-2: native `<select class="flow-select">` status filter**; raw GUID (Order ID, Client ID) + ISO datetime in grid |
| `/admin/memberships` | Membership list | washi-done | **FlowInput placeholder shows "Client GUID"**; raw GUID (Membership ID) + ISO datetime in grid |
| `/admin/attendance` | Attendance | washi-done | **FlowInput takes raw Booking GUID**; Booking ID shown as raw GUID in summary dl |
| `/admin/schedule` | Slot list | washi-done | Raw ISO datetime in table cells (StartUtc/EndUtc .ToString("g")) |
| `/admin/shop/products` | Products | washi-done | FlowDataGrid — **iOS-1 overflow** (unverified at markup level, architectural) |
| `/admin/shop/orders` | Orders | washi-done | **iOS-1 overflow**; raw GUID (Order ID, Client ID) + ISO datetime in grid |
| `/admin/gamification` | Leaderboard/rewards | washi-done | **✓ CLEAN** — uses FlowClientPicker; no raw GUID filter (previously flagged defect is gone) |
| `/admin/content` | Content Hub list | washi-done | Clean — filter uses text buttons, not raw inputs |
| `/admin/notifications` | Send notification | washi-done | **native `<select>` for channel**; technical placeholder text ("attendance.present", "client:123"); ISO datetime (ToString("u")) in grid |

## ARCHETYPE: Admin create/edit form (§4.3)
Pages: Schedule/new, Bookings/new, CRM/new, Memberships/new, Payments/checkout,
Shop products/new, Shop orders/new, Content/new+edit.

Canonical element set (observed):
| Element | Component | Notes / flag | Fitness | Alternatives |
|---|---|---|---|---|
| Page header + back link | (shell) | "Back to X" ghost | — | — |
| Form container | FlowForm | **full-width, not ≤640px** | — | — |
| Section heading | (shell) | "Slot details" | — | — |
| Text field | FlowField/FlowInput | **near-invisible borders ("ghost controls")** | — | — |
| Date/time field | FlowDatePicker / raw | **raw ISO `2025-…Z` text on Schedule/new** | — | — |
| Select | FlowSelect / native | [verify per page] | — | — |
| Client/slot picker | (should be) picker | **raw GUID instead of picker (Bookings/new)** | — | — |
| Submit | FlowButton (primary) | sizing inconsistent (huge/ghost) | — | — |

Per-page (verified):
| Route | Page | State | Known issue |
|---|---|---|---|
| `/admin/schedule/new` | Create slot | washi-done | **✓ CLEAN** — uses `<input type="datetime-local">` (correct, shows local time) |
| `/admin/bookings/new` | Create booking | washi-done | **✓ CLEAN** — uses FlowClientPicker + FlowSlotPicker |
| `/admin/crm/new` | Create client | washi-done | Clean; EditForm + FlowForm + FlowField/FlowInput |
| `/admin/memberships/new` | Create membership | washi-done | Clean; uses datetime-local (appropriate) |
| `/admin/payments/checkout` | Checkout | washi-done | Clean; uses FlowClientPicker |
| `/admin/shop/products/new` | Create product | washi-done | Clean |
| `/admin/shop/orders/new` | Create order | washi-done | Clean; uses FlowClientPicker + FlowProductPicker |
| `/admin/notifications/preferences` | Preferences | washi-done | **native `<input type="checkbox">` instead of Flow component** |

## ARCHETYPE: Admin detail / settings (§4.3)
| Route | Page | State | Elements (verified) | Known issue |
|---|---|---|---|---|
| `/admin/crm/{id}` | Client card | washi-done | dl for display; FlowInput (4) edit mode; FlowButton (back, edit, inactivate, save) | Clean |
| `/admin/settings` | Settings hub | washi-done | Navigation links only; no form elements | Clean |
| `/admin/settings/studio` | Studio Settings | washi-done | FlowForm + FlowField/FlowInput (address, city, phone, GBP URL); **native `<form>` + `<button>` for OAuth provider toggles** | Native forms for OAuth toggle; full-width not explicitly constrained |
| `/admin/settings/telegram` | Telegram Settings | washi-done | FlowForm + FlowField + FlowInput (password); connection status dl | Clean |
| `/admin/settings/branding` | Branding | **NOT EXIST** | — | — |
| `/admin/settings/localization` | Localization | **NOT EXIST** | — | — |
| `/admin/settings/integrations` | Integrations | **NOT EXIST** | — | — |
| `/admin/settings/team` | Team | **NOT EXIST** | — | — |
| `/admin/settings/audit` | Audit | **NOT EXIST** | — | — |

## ARCHETYPE: Practitioner personal (§4.3 variant) — implemented (#542–551)
| Route | Page | State | Elements (from spec) | Fitness | Alt |
|---|---|---|---|---|---|
| `/practitioner/profile` | Edit own profile | implemented | profile form, feeds `/p/{slug}` | — | — |
| `/practitioner/trust` | Own trust ledger | implemented | raw entry list (owner-only, §7) | — | — |
| `/practitioner/collaborations` | Collaborations | implemented | StudioCollaboration state-machine UI | — | — |
| `/practitioner/schedule` | Personal schedule | implemented | cross-studio calendar (day/week/month) | — | — |
| `/practitioner/spaces` | Spaces | implemented | SpaceTile grid | — | — |

## ARCHETYPE: Tenant-Mobile / student (§4.1) — mostly GAP, planned elements
| Route | Page | State | Planned elements (from specs) |
|---|---|---|---|
| `/p/{slug}` | Practitioner public profile | missing, mockup ready | washi-mobile profile; spec: practitioner-public-page-spec.md |
| `/classes` | Discovery | GAP | class list, practitioner search |
| `/book/{sessionId}` | Booking flow | GAP | step workflow, intent preserved (split from admin/new) |
| `/me/bookings` | My bookings | GAP | list + FlowMobileNav |
| `/me/membership` | My membership | GAP | status card |
| `/me/history` | Visit history | GAP | history list |
| `<public-ns>/{slug}` | Public content page | GAP | content-hub-ux-blueprint.md (#443) |
| `<public-ns>/instructors` | Instructor listing | GAP | content-hub-ux-blueprint.md (#443) |

## ARCHETYPE: System / auth
Pages exist but use native HTML forms (server-side POST, not Blazor interactive).
Native HTML is architecturally correct for MVC-style auth. Washi styling is the gap, not the form approach.

| Route | Page | State | Elements (verified) |
|---|---|---|---|
| `/account/sign-in` | Login | exists, not washi-styled | native `<form method="post">`, `<input type="email">`, `<input type="password">`, `<button type="submit">`, OAuth SVG icons |
| `/account/register` | Register | exists, not washi-styled | native `<form method="post">`, text/email/password inputs, submit button, OAuth icons, error list |
| `/account/forgot-password` | Forgot | exists, not washi-styled | native `<form method="post">`, email input, submit button |
| `/account/reset-password` | Reset | exists, not washi-styled | native `<form method="post">`, hidden inputs, password inputs, submit button |
| `/account/sign-out` | Sign out | exists, not washi-styled | native `<form method="post">`, submit button, cancel link |
| `/account/verify-email` | Verify email | exists | not fully read — [verify separately] |
| `/error/404`,`/403`,`/500` | Error pages | GAP | washi state-panel + action planned |

## ARCHETYPE: Public-Marketing (§4.4)
| Route | Page | State | Elements (observed) | Known issue |
|---|---|---|---|---|
| `/` | Platform landing | washi-done (PR #934) | nav + FlowOSSeal (header), hero with wave bg + wave crest visual, values hairline list (4×), 3-step with connectors, final CTA band (tonal), footer | PR #934 open — de-carded, tonal zones, wave hero |

---

## What the analysis pass will do (next, separate step)

For each archetype's canonical element set, fill **Fitness** and **Alternatives**
against ux-foundation.md:
1. Is the element appropriate for this **archetype + audience + device**?
   (e.g. raw GUID filter → fails: wrong for a studio admin who knows names.)
2. What are the **alternatives**, with the trade-offs? (e.g. GUID filter →
   name/email search picker reusing CRM search; native `<select>` → FlowSelect
   washi; full-width form → ≤640px FlowForm; ISO datetime → date+time picker in
   studio tz.)
3. Does it obey the **two contracts** (component metrics/states; flow-line is
   non-load-bearing) and the **test contract** (device matrix)?
4. Output: per archetype, a ranked list of element changes feeding the existing
   fix-briefs (ui-forms-and-nav-fix-brief, landing-modernization-fix-brief) or new
   tasks.

Because elements are shared within an archetype, fixing the **canonical set** fixes
many pages at once — the same reason the build should be bottom-up (ux-foundation
§4). The analysis is therefore archetype-first, not page-first.

## Verification status (2026-06-10)
- [x] Admin list/index pages — verified against .razor markup
- [x] Admin create/edit forms — verified against .razor markup
- [x] Admin detail/settings — verified; settings subpages: only /studio and /telegram exist
- [x] Account pages — verified: all EXIST with native HTML forms (not washi-styled)
- [x] `/admin/settings/*` — only /studio and /telegram; Branding/Localization/Integrations/Team/Audit NOT EXIST
- [x] `/me/*` — confirmed ALL GAP (StudentBookingPage, StudentMembershipPage exist in issues but not in Pages/)
- [ ] Practitioner pages (/practitioner/*) — not yet verified against markup
- [ ] Public marketing (/) — PR #934 open, not merged to main yet

## Defect index (GitHub issues — created 2026-06-10)

| Code | Issue | Title | Parent epic | Severity |
|---|---|---|---|---|
| F6 | [#935](https://github.com/DMykhalchenko/FlowOS/issues/935) | Admin list filters — raw GUID placeholder text in search inputs | #838 | S2 |
| — | [#936](https://github.com/DMykhalchenko/FlowOS/issues/936) | Admin data grids — raw GUIDs and ISO datetime strings in table cells (7 pages) | #508 | S2 |
| iOS-2 | [#937](https://github.com/DMykhalchenko/FlowOS/issues/937) | Admin list filters — native `<select>` instead of FlowSelect (Payments + Notifications) | #838 | S3 |
| iOS-1 | [#938](https://github.com/DMykhalchenko/FlowOS/issues/938) | FlowDataGrid — horizontal overflow at 390px on Shop products and Shop orders | #508 | S2 |
| — | [#939](https://github.com/DMykhalchenko/FlowOS/issues/939) | Admin settings/notifications — native HTML controls not replaced by Flow components | #838 | S3 |
| — | [#940](https://github.com/DMykhalchenko/FlowOS/issues/940) | Auth pages — washi styling (sign-in, register, forgot-password, reset-password, sign-out) | #505 | task/P1 |

## Next: Fitness/Alternatives pass (archetype by archetype)
See ux-foundation.md for the method. Filled in a separate dedicated pass.
Not in this document until the inventory above is accepted as complete.
