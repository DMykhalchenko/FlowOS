# InstructorsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `InstructorsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/InstructorsSettingsBody.razor` |
| **Status** | **live (#7061, epic #6941); reshaped by #7443 (DEC-258, D23-L1…L5)** — the card grid below is superseded by the list «Ведучі» + the leader's sheet; see *Redesign #7443*. |
| **Board** | `canvas/Leaders.html`, `canvas/LeaderSheet.html`, `canvas/LeaderRemove.html`, `canvas/LeadersCreated.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Canon** | `docs/ui/pages/settings/spec.md` (the «Викладачі» row, id `facilitators`) · page-canon §8 «Tenant-Desktop for a self-contained list/record surface» (#4970 — card grid; `InstructorsPage` is named in it) · page-canon §5b (layout law) · `docs/ui/pages/practitioner/instructors/spec.md` (the management route) · sibling: `RoomsSettingsBody` (removed with the category, #10622) (#7063) |

> **#9444 layer 6b:** this is no longer a settings category — the body now renders the page `/practitioner/instructors` (see `docs/ui/pages/practitioner/instructors/spec.md`) and draws its own `FlowMasterDetail`; its cards are the detail. `?active=facilitators` redirects to the page.

> **#13737 (D52-K31):** a row no longer opens a sheet: it leads to `/practitioner/instructors/{id}`, and the body draws that card (`LeaderCard`) as the detail: a sheet over the list on a phone (D52-K37), the panel beside it from 768 px. `LeaderSheet` keeps only the form of an instructor. See the page spec → *The page of a leader*.

The former settings category «Викладачі» (`?active=facilitators`, Space section, Host). It shows **who teaches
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
- Deep link `?active=facilitators` redirects to `/practitioner/instructors` (#9444 layer 6b).
- The roster read is the same one the class forms use; no new query.
- No hover-only affordance; cards have no interactive state, the two rows keep `AssistRow`'s focus ring.

**Loading (#7074).** Loads in `OnParametersSetAsync`, once per `Tenant` value (a late or changed Tenant reloads; a same-Tenant re-render does not). A thrown load is logged (warning + exception) and shown as the retry error state, never as an empty list. The reload block is the shared `TenantCatalogBody` base (#7112).

## Redesign #7443 — «Ведучі» (DEC-258, D23-L1…L5) — supersedes *Who is shown* and *Structure*

The category is **«Ведучі»** (the board header; D23 §2). The card grid, the read-only cards and the «Керувати» link-out are replaced by a **list** and a **sheet**; `/practitioner/instructors` is no longer the place for edit and removal (the route stays for the pending-requests block, #5505).

**List** (`Leaders`, `LeadersCreated`):

1. Group **«Викладачі»** (count): a person **with** an account (`LinkedActorId` set) — avatar, name, caption «веде N занять» (owner: «власниця · веде N занять»). A person invited and not yet accepted: «запрошення надіслано» + the pill «чекає».
2. Group **«Інструктори»** (count): **without** an account — a **dashed circle** with the initials, name, the disciplines line («звукотерапія · на сторінці» when `ShowOnPublicPage`), the action «Запросити». A row opens the sheet; «Запросити» opens the sheet at the invitation.
3. At the bottom «+ Додати інструктора» (name, optional phone) → the new instructor appears in the list with the state «Створено» (`LeadersCreated`).
4. Archived instructors are not listed. Order inside a group: alphabetical.

**Head** (boards `Leaders`, `DeskLeaders`): the space's name in small capitals above «Ведучі», without a monogram (`SpacePlate Plain`, #13599).

**Sheet of an instructor** (`LeaderSheet`): «Імʼя» and «Телефон» (editable, `UpdateStudioInstructor`, «Зберегти» in the dock); «Веде» read-only (disciplines · N занять); «Показувати на сторінці» (off by default, `ShowOnPublicPage`, DEC-238 item 9); «Запросити до FlowOS» (SMS to the phone, a copyable link as the fallback without an SMS key — D23-K6); «Прибрати з простору» in red.

**Teacher (D23-L5):** a person with an account is **not edited** by the host — the sheet shows the name and «Веде» read-only and only «Прибрати з простору» (ends the `StudioCollaboration`, the same order for future classes).

**Swipe** (phone, D39-S7, #13544): a leader row swipes to «Знайти заміну» (only with classes ahead) and «Прибрати»; both open the removal sheet. The same keys are reachable by the row's «Дії» button (D39-R2), drawn only under keyboard focus.

**Removal** (`LeaderRemove`, D23-L4/K5): «Прибрати {Name}?» · «Зникне зі списку ведучих і з вибору в занятті». Rows: «Майбутні заняття — N · потрібна заміна», «Минулі заняття — лишаються в історії», «Телефон — буде видалено». While N > 0 the main button is «Замінити на N заняттях»: it opens the choice of a replacement among the **instructors** (a teacher is asked, not assigned — `RequestSubstitution`, #7428) and calls `ReplaceLeader` for each future class (a class the replacement cannot take is reported, not skipped silently). When N = 0 the main button is «Прибрати» → `ArchiveStudioInstructor`. A person asks to be forgotten in the history → `AnonymiseStudioInstructor` (the operator path today; no button on the board).

**States:** loading `FlowSkeleton`; empty group — the group is omitted (the add row stays); error `FlowErrorState` with retry; sheet saving/validation per the sheet law (component-canon §6a). 390 px is the board; at ≥ 1024 px the list is the same column inside the settings pane and the sheet opens as the side sheet (`DeskSettings`).

**Reads/writes** through `IStudioInstructorClient` (fresh child scope, ADR-0014): the leaders read model (list with led-class counts and the pending invitation), `UpdateStudioInstructor`, `ArchiveStudioInstructor`, `SetInstructorShowOnPublicPage`, the bulk replacement, and `IInstructorInvitationClient.InviteAsync` for the invitation.
