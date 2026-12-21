# RoomsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `RoomsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/Settings/RoomsSettingsBody.razor` |
| **Status** | **live (#7063, epic #6941)** — replaces `SpacesSettingsBody` (a single link-out `AssistRow`). |
| **Board** | `canvas/Halls.html`, `canvas/HallRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Canon** | `docs/ui/pages/settings/spec.md` (the «Приміщення» row, id `rooms`) · page-canon §8 «Tenant-Desktop for a self-contained list/record surface» (#4970 — card grid) · page-canon §5b (layout law) · `docs/ui/pages/practitioner/venues/spec.md` (the editor) |

The settings category «Приміщення» (`?active=rooms`, Space section, Host). It lists the space's
halls as **cards** and carries the one **«Додати»** action. The **editor stays its own surface**
(`/practitioner/venues` — photo upload, capacity slider, equipment tags, delete-confirm do not fit the
flat line-row law, component-canon §6a), and so does the create form (`/practitioner/venues/new`, §4a).
A catalog body **reads** the offering and **routes** to the form that changes it — nothing here saves.

## Supersession of #6943

#6943 (epic #6941) renamed this category «Простори» → **«Кімнати»**. Owner ruling 2026-10-06 (review of
the whole settings tree, #7052) reversed that one word: the category is **«Приміщення»**. The rest of
#6943 (Студія → Простір, the resx-key and case/gender mechanics) is untouched. The page the category
leads to (`Venues.*`) and the hall create form carry the same word. Other «кімнат…» strings — the class
create/edit forms, `PublicResource` — are **not** part of this change (see the venues spec, *Remaining
«кімнат…» strings*).

## Why a card grid, not line-rows

The other catalogs («Магазин», «Абонементи», «Сторінки») render flat line-rows because an offering
there is text: a name and one detail line. A hall is **visual** — it has a photo, and the photo is how a
host recognises one hall from another. The row law has no image slot (`ShopSettingsBody` records that as a
deliberate omission for products); dropping the photo here would remove the only distinguishing thing.
Page-canon §8 (#4970) ratified the card grid for exactly this family of self-contained record lists
(`VenuesPage` is named in it), so the body reuses that shape rather than inventing one.

## Structure

1. **«Додати»** — an `AssistRow` (icon `plus`) at the top → `/practitioner/venues/new`. Page-level, one,
   and the only primary affordance (the body has no dock — §5a).
2. **Card grid** — one card per hall, `grid-template-columns: repeat(auto-fill, minmax(260px, 1fr))`;
   a single column at 390px.
   - **Photo** (16∶9, `object-fit: cover`) or the `image` placeholder tile when the hall has none.
   - **Name** (one line, ellipsis).
   - **Detail** — `N ос.` and, when set, the equipment string (one line, ellipsis).
   - The **whole card is one link** → `/practitioner/venues?edit={id}`, which opens that hall in the
     existing edit sheet. One target per card, so the 44px hit-area rule holds trivially; no per-card
     icon buttons (edit/delete stay in the editor, where the delete confirmation lives).
3. Cards are ordered **alphabetically** by name (a hall carries no timestamp or status to rank by).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading | `FlowSkeleton` (the add row is already rendered, so the layout does not shift) |
| empty | one sentence «Приміщень ще немає.» — the add row above is the call to action; **no second CTA** (the venues page's duplicate «Додати приміщення» button is a known divergence, not copied) |
| error | `FlowErrorState` with retry |
| populated | card grid |
| no space (`Tenant` null) | renders only the add row's absence — the section is invisible to a person with no studio (`SettingsTree.IsVisible`), so this is a guard, not a state |

## Behaviour notes

- Reads through `IHostCalendarClient.GetHallsAsync`, which resolves its handler from a fresh
  `IServiceScopeFactory` child scope (ADR-0014), so this body never races a sibling on the circuit's
  `DbContext` (#2453).
- Deep link `?active=rooms` is unchanged — the id did not move, only the label — so no redirect row is
  needed in «Старі `?active=`».
- A card that links to a hall the editor can no longer find (deleted in another tab) opens the venues
  page with no sheet; the page does not error.
- No hover-only affordance: the card is a link with a visible `:focus-visible` ring and a `:hover`
  surface shift; touch needs neither.

**Loading (#7074).** The body loads in `OnParametersSetAsync`, once per `Tenant` value: a Tenant that arrives or changes after first render triggers a reload, a re-render with the same Tenant does not. A thrown load is logged (warning, with the exception) and shown as the retry error state — the same contract as the other catalogue bodies (MembershipPlans, Instructors, ContentPages). The block lives once, in the `TenantCatalogBody` base class the four bodies inherit (#7112), so a fix reaches all of them.
