# Spec — Admin canon pattern: lines-not-boxes for lists, forms, detail (#2022)

Status: **DRAFT — awaiting Smith approval.** Source: screenshot sweep #2011 (systemic §0 finding). Canon: component-canon §0 (lines-not-boxes), §4/§4a (grouping + editing surface), §6/§6a (feed vocabulary). Approved direction (Smith, 2026-07-04): a **single unified admin-list + admin-form pattern**, then incremental rollout.

## Problem

Every admin surface wraps content in a **bordered rounded `.flow-panel` box**, and half of them render **HTML tables** (`FlowDataGrid`/Radzen) or **boxed `dl` detail lists**. Canon §0: content is **lines + tone + perspective**; the rounded `--paper-1` plane is reserved for the **dock / FlowPlate / Guide** only. Current state (survey):

| Surface | Rows | Box |
|---|---|---|
| Schedule / Payments / Memberships | `FlowCard` line-rows ✓ | wrapped in `.flow-panel` ✗ |
| Bookings / Shop products | `FlowDataGrid` HTML table ✗ | `.flow-panel` ✗ |
| CRM / forms (`*/new`, checkout) | boxed form/list cards ✗ | `.flow-panel` ✗ |
| Detail inspectors | `dl/dt/dd` in a `.flow-panel` ✗ | ✗ |

## The pattern (one vocabulary for all admin)

### A. Admin lists → the feed line-row vocabulary
- **Rows = `FlowCard` (or a line-row) on tone, no wrapping box.** Drop the `.flow-panel` container around lists; rows are separated by the alive hairline (`::after`), exactly like the Стрічка drum (§6a).
- **Retire `FlowDataGrid`/HTML tables in admin lists** (Bookings, Shop products). A table's columns become the line-row's title + eyebrow + right-meta (the FlowCard anatomy). Where a column truly needs a grid (rare), it scrolls inside its own container — but the default is line-rows. This also fixes the mobile table-overflow (#2020 residue).
- **Pagination** stays as the existing `.flow-pagination` (already line-ish); no box.

### B. Admin forms → the editing surface (§4a)
- Adopt the **drum-on-top + contextual dock** editing surface (§4a) that already backs settings + the disciplines gate (`SettingsDrum`/`DisciplineGate`): form blocks become **drum cells** (e.g. New slot: Опис · Час · Місткість), the nav-dock is replaced by **Закрити · Guide · Зберегти/Створити**, help text lives behind Guide. **No `.flow-panel` form card, no stack of full-width buttons** (§4/§60).
- Minimum viable step where the full drum is too heavy: the form fields sit on **lines/tone** (label→line-field), the primary action is a single inline take-coloured key (not full-width), no bordered card.

### C. Detail inspectors → line detail
- The `FlowAppView` Inspector `dl/dt/dd` becomes **tone-separated line rows** (label muted, value full-contrast), no `.flow-panel` box; status via the humanized badge (#2023), not a boxed pill.

### D. Empty states → filled assist
- Already the direction of #2024 — fold in: message + primary action on tone, no box.

## Shared components (build/reuse, so it's one pattern not N)
- **`FlowCard`** — already the row primitive; extend its adapters (like `ScheduleSlotFeedItem`/`PaymentFeedItem`) for the remaining lists (Bookings, Products, CRM).
- **An admin **list shell** wrapper** (`FlowAdminList`?) — replaces the repeated `.flow-panel` + `sl-card-list` boilerplate with the canon line-list (rows + hairlines + pagination + filled empty-state), so every list page is a few lines.
- **The editing-surface shell** — generalise `DisciplineGate`/`SettingsDrum` into a reusable **`FlowEditSurface`** (drum of form blocks + contextual dock + Guide) that create/edit forms host their blocks in.
- Kill `.flow-panel` as a content box (keep only the sanctioned dock/plate/Guide uses); the box CSS becomes tone-only.

## Rollout order (incremental, one PR per surface-group after the shared shells land)
1. **Shared shells** (`FlowAdminList` + `FlowEditSurface`) + migrate ONE list + ONE form as the reference (Schedule list + New slot).
2. Lists: Bookings, Shop products (retire FlowDataGrid), CRM, Practitioners.
3. Forms: New booking, Checkout, Membership/new, Content/new.
4. Detail inspectors + remaining empty states (converge with #2024).

## Open questions (Smith)
- **Q1 — forms**: full §4a editing surface (drum + dock) for every admin create/edit, or the lighter "lines/tone form, no box, single inline action" as the baseline (drum only where a form has natural blocks)? *Recommend: lighter baseline everywhere + drum for multi-block forms (New slot, Content).*
- **Q2 — tables**: any admin surface where an HTML table/grid is genuinely required (dense numeric data), or line-rows everywhere? *Recommend: line-rows everywhere; revisit case-by-case if a real grid need appears.*
- **Q3 — scope of this issue**: #2022 = the shared shells + reference migration (Schedule + New slot), and each remaining surface-group spins a child issue? *Recommend: yes — keep #2022 to the pattern + reference; children for the rollout.*

## Test plan
- Guard test: admin list/detail/form pages contain **no `.flow-panel` content box** and **no `FlowDataGrid`** (once migrated) — a `lines-not-boxes` architecture guard, like the existing FlowCard CSS guard.
- Component tests for `FlowAdminList` / `FlowEditSurface`.
- Visual: 390/1440 both themes per migrated surface.
