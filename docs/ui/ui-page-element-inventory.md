# UI Page → Element Inventory (for fitness analysis)

Trace ID: TRC-UI-ELEMENT-INVENTORY-001
Status: Inventory scaffold. Route list is authoritative (from ui-page-map);
per-page **element composition is observed (screenshots + component-catalog) and
must be [verify]'d against the repo's actual page markup** before analysis is
treated as final.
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
| Filter input | FlowInput / raw GUID | **raw GUID on Bookings (F6), Gamification** | — | — |
| Filter action | FlowButton | "Search"/"Load" — ghost, weak, left-aligned | — | — |
| Result table | FlowDataGrid (Radzen) | **iOS-1 overflow at 390px (Shop)** | — | — |
| Empty state | FlowEmptyState | "No X found" + guidance | — | — |
| Top bar (studio, email, sign-out, theme) | FlowTopBar | — | — | — |
| Sidebar nav | FlowSidebar | fixed (icons/active state done) | — | — |

Per-page deviations to verify:
| Route | Page | State | Deviation / known issue |
|---|---|---|---|
| `/admin/crm` | Client list | washi-done | search by name/email (good — reusable picker source) |
| `/admin/bookings` | Booking list | washi-done | **F6 raw Client GUID filter** |
| `/admin/payments` | Payment list | washi-done | **iOS-2 native `<select>` status filter**; filter panel oversized vs content |
| `/admin/memberships` | Membership list | washi-done | [verify elements] |
| `/admin/attendance` | Attendance | washi-done | [verify elements] |
| `/admin/schedule` | Slot list | washi-done | [verify elements] |
| `/admin/shop/products` | Products | washi-done | **iOS-1 DataGrid overflow** |
| `/admin/shop/orders` | Orders | washi-done | **iOS-1 DataGrid overflow** |
| `/admin/gamification` | Leaderboard/rewards | washi-done | **raw Client GUID filter**; "Achievements" filter-by-client |
| `/admin/content` | Content Hub list | washi-done (shell) | backing query flagged dependency |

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

Per-page to verify:
| Route | Page | State | Known issue |
|---|---|---|---|
| `/admin/schedule/new` | Create slot | washi-done | **raw ISO datetime; full-width fields** |
| `/admin/bookings/new` | Create booking | washi-done | **raw GUID client/slot pickers** |
| `/admin/crm/new` | Create client | washi-done | [verify] |
| `/admin/memberships/new` | Create membership | washi-done | [verify] |
| `/admin/payments/checkout` | Checkout | washi-done | [verify] |
| `/admin/shop/products/new` | Create product | washi-done | [verify] |
| `/admin/shop/orders/new` | Create order | washi-done | [verify] |
| `/admin/notifications` | Send notification | washi-done | [verify] |
| `/admin/notifications/preferences` | Preferences | washi-done | [verify — toggles?] |

## ARCHETYPE: Admin detail / settings (§4.3)
| Route | Page | State | Elements (observed) | Known issue |
|---|---|---|---|---|
| `/admin/crm/{id}` | Client card | washi-done | header, detail fields, related lists [verify] | — |
| `/admin/attendance/{id}` | Attendance for booking | washi-done | [verify] | — |
| `/admin/settings/studio` | Studio Settings | washi-done | "Listing completeness" (SEO hints — good), Business info form, GBP section; **full-width fields** | settings sections multi-block |
| `/admin/settings/*` | Branding/Localization/Integrations/Team/Audit | [verify exist] | per IA route group | **[verify which exist in repo]** |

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

## ARCHETYPE: System / auth (§ new) — ALL GAP
| Route | Page | State | Planned elements |
|---|---|---|---|
| `/account/sign-in` | Login | GAP | centered washi card, email/password, submit |
| `/account/register` | Register | GAP | centered card form |
| `/account/forgot-password` | Forgot | GAP | single-field card |
| `/account/reset-password` | Reset | GAP | password fields card |
| `/account/verify-email` | Verify | GAP | status card |
| `/account/sign-out` | Logout confirm | GAP | confirm card |
| `/error/404`,`/403`,`/500` | Error pages | GAP | washi state-panel + action |

## ARCHETYPE: Public-Marketing (§4.4)
| Route | Page | State | Elements (observed) | Known issue |
|---|---|---|---|---|
| `/` | Platform landing | exists, no design | nav, hero (logo-box), values 2×2 cards, process 3-step, final CTA card, footer | **bordered cards, flat tone, dead air, logo-box hero — see landing-modernization-fix-brief** |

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

## Immediate to-do before analysis is final
- [ ] Claude Code: verify each washi-done page's real element list against `.razor`
      markup; correct the canonical sets and per-page deviations above.
- [ ] Confirm which `/admin/settings/*` subpages actually exist in the repo.
- [ ] Confirm `/me/*` and `/account/*` are still all GAP (page map says yes).
- [ ] Then run the Fitness/Alternatives pass, archetype by archetype.
