# InstructorsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `InstructorsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/InstructorsSettingsBody.razor` |
| **Status** | **live (#7061, epic #6941)** — replaces the single link-out `AssistRow` of #4764. |
| **Board** | `canvas/Leaders.html`, `canvas/LeaderSheet.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Canon** | `docs/ui/pages/settings/spec.md` (the «Викладачі» row, id `facilitators`) · page-canon §8 «Tenant-Desktop for a self-contained list/record surface» (#4970 — card grid; `InstructorsPage` is named in it) · page-canon §5b (layout law) · `docs/ui/pages/practitioner/instructors/spec.md` (the management route) · sibling: [`RoomsSettingsBody`](../RoomsSettingsBody/spec.md) (#7063) |

The settings category «Викладачі» (`?active=facilitators`, Space section, Host). It shows **who teaches
for the space** as cards and carries the one **«Додати»** action. Management stays on its own route
(`/practitioner/instructors`): delete, end-collaboration, vouch and the pending-requests block
(#4750/#5505/#5544) are confirm-dialog actions that do not fit the flat line-row law (component-canon
§6a). A catalog body **reads** the offering and **routes** to the surface that changes it — nothing here saves.

## Supersession of #6943

#6943 (epic #6941) renamed this category «Інструктори» → **«Ведучі»**. Owner ruling 2026-10-06 (review of
the whole settings tree, #7052) reversed that one word: the category and the management route read
**«Викладачі»** (plural). The collision with the top-level «Викладач» section (the teacher-role facet) is
settled in the settings spec by the category's nesting under «Простір: {name}» — not by a different word.
Interface layer only: `StudioInstructor` and the `/practitioner/instructors` route are unchanged.

## Who is shown

The space's `StudioInstructor` roster (`IStudioInstructorClient.GetInstructorsAsync`). A row is one of
two kinds, told apart by `LinkedActorId` — the field a live collaboration puts there and ending one
takes away (DEC-031/DEC-032, #4390):

| kind | `LinkedActorId` | card caption |
|---|---|---|
| **Teacher without a profile** — a name the space is responsible for | null | «Без профілю» |
| **Collaborator** — a person with a FlowOS profile who accepted the invitation | set | «Колаборація» |

The caption is the only thing that differs; text carries the state, not colour (page-canon a11y rule).

## Structure

1. **«Додати»** — an `AssistRow` (icon `plus`) at the top → `/practitioner/instructors/new`. The only
   primary affordance (the body has no dock — §5a).
2. **Card grid** — one card per instructor, `grid-template-columns: repeat(auto-fill, minmax(260px, 1fr))`;
   one column at 390px.
   - **Avatar** — the instructor's `AvatarUrl` (square crop, set at creation) or the `profile` glyph
     placeholder tile.
   - **Name** (one line, ellipsis) and the **caption** above (one line, ellipsis).
3. Cards are **read-only** (an `article`, not a link): the roster has no rename and no per-instructor
   detail to open, so a card with a target would promise one. Row actions live on the management route.
4. **«Керувати»** — one trailing `AssistRow` → `/practitioner/instructors`, because the destructive and
   collaboration actions are there. It is shown **whenever the list has loaded, empty or not**: pending
   collaboration requests are answered on the roster and are not listed here, so a space with no instructors
   yet must still be able to reach them. It replaces the old explanatory `p.in-note` (no help-text comments, §5b).
5. Order: **alphabetical** by name.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading | `FlowSkeleton` (the add row is already rendered, so the layout does not shift) |
| empty | one sentence «Викладачів ще немає.» — the add row above is the call to action; no second CTA; the «Керувати» row still follows |
| error | `FlowErrorState` with retry |
| populated | card grid, then the «Керувати» row |
| no space (`Tenant` null) | guard only — the section is invisible to a person with no studio (`SettingsTree.IsVisible`) |

## Behaviour notes

- Reads through `IStudioInstructorClient`, which resolves its handler from a fresh `IServiceScopeFactory`
  child scope (ADR-0014), so this body never races a sibling on the circuit's `DbContext` (#2453).
- Deep link `?active=facilitators` is unchanged — the id did not move.
- The roster read is the same one the class forms use; no new query.
- No hover-only affordance; cards have no interactive state, the two rows keep `AssistRow`'s focus ring.

**Loading (#7074).** Loads in `OnParametersSetAsync`, once per `Tenant` value (a late or changed Tenant reloads; a same-Tenant re-render does not). A thrown load is logged (warning + exception) and shown as the retry error state, never as an empty list. The reload block is the shared `TenantCatalogBody` base (#7112).
