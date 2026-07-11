# Find practitioners (`/admin/practitioners`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/practitioners` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/PractitionerBrowsePage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | implemented — flat line-rows + localized (#2040) |

## Purpose

Studio-side discovery surface: browse practitioners whose disciplines match what the studio has configured as "welcomed" in Studio settings, as a pre-step to outreach/onboarding them. Not a CRM — no invite/message action exists yet, just a name link out to the practitioner's public profile.

## Component inventory

Custom (non-canon) discipline-chip filter (`pb-chip`) and result-card discipline tags (`disc-tag`) — **see Discrepancies**, neither is the canon `DisciplinePicker`. Result grid is a plain `pb-grid` of `pb-card` divs (name link + discipline tags), not a feed-barrel.

## Behaviour

- On load, resolves the caller's tenant; if none, silently redirects to `/`.
- Fetches the studio's "welcomed" disciplines from Studio settings. If none configured, shows a configure-prompt with a link to `/admin/settings/studio` instead of searching.
- Otherwise runs a practitioner search filtered by the welcomed disciplines (default: all selected) and renders a card grid; each card links to `/p/{slug}` and lists the practitioner's disciplines as coloured tags.
- Discipline chips above the grid let the admin toggle individual disciplines on/off, live-refining the search (`ToggleDisciplineAsync` re-searches on every click).
- Empty result set shows a plain message, no assist/suggested action.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain `flow-muted` text note from `FlowAdminList` (`Loading` → `<p class="fal-note flow-muted" aria-busy>`) — **no skeleton**. The bespoke `pb-grid--skeleton` was retired with the card grid (#2040) and replaced with nothing; see Discrepancies. |
| needs-configure | Not in the standard §8 table — a studio-specific precondition gate (no welcomed disciplines yet) with its own copy + a settings link, shown instead of the search UI. |
| empty data | Plain "no practitioners found" message — no suggested action, no link to broaden the filter. |
| ready | Chips (if any welcomed disciplines) + card grid. |

## Discrepancies / backlog

- ✅ **Card-grid → flat line-rows (resolved, #2040).** `pb-card` bordered boxes are retired; results now render as `FlowAdminList` line-rows on tone (`pb-row`: name + element-dot disciplines + chevron, whole-row link to `/p/{slug}`), satisfying component-canon §0 law 3. Result disciplines now use the `flow-el-dot` element dot + name (colour is no longer the only signal) instead of the coloured-background `disc-tag`.
- ✅ **Forbidden state (resolved, #2040).** A missing tenant claim now shows the `Common.AccessUnavailable` panel (CRM/memberships-consistent) instead of a silent `NavigateTo("/")`.
- ✅ **Localized (resolved, #2040).** All page copy moved to `AdminResource` (`Practitioners.*`, en + uk); the page was previously hard-coded English.
- **Deferred — discipline-chip consolidation.** The filter chips (`pb-chip`, labelled, class-toggled) still diverge from the canon `DisciplinePicker` (component-canon §2: flat wrap, element-colour tones, never labelled). Left as-is here; folds into the `Discipline*` component consolidation (its own task), not this §0 pass.
- **No skeleton loading state (LIVE — this line previously and wrongly claimed it was resolved).** The bespoke `pb-grid--skeleton` was retired with the card grid (#2040), but `FlowAdminList` did **not** take skeleton loading over: its `Loading` branch renders a plain `<p class="fal-note flow-muted">` text note and nothing more (`src/Web/FlowOS.Web/Components/Shared/FlowAdminList.razor:9-12`). So the skeleton is **gone, not delivered** — page-canon §8's zero-layout-shift skeleton is unmet here, exactly as on [`../schedule/spec.md`](../schedule/spec.md) ("No skeleton loading state" — the same facet-wide gap, now stated consistently in both specs). One fix, once a canon skeleton primitive exists in `FlowAdminList`, closes both. (canon-rot sweep #2449)
