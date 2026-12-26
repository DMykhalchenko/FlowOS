# FlowFilter — spec

> **D13 (DEC-200, owner 2026-10-12) + DEC-184/185/188:** one filter on every list surface except the profile. A 56px glass FAB → a fan of categories → a category card as a sheet; search is the category «Пошук» and the header search field is gone; «Відкриті» is the default view and is not a narrowing; an active narrowing names itself in a summary line with «Скинути» and the FAB badge counts the active categories; from 768 the categories are a row above the list and the card is a popover. It absorbs the period key, the sub-view axis, the catalogue bar, the classes panel and the list segments (DEC-185).

| field | value |
|---|---|
| **Type** | `FlowFilter` (+ `FilterCategory` model, `FilterCategoryKind`) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowFilter.razor` (+ `.razor.css`), `FilterCategory.cs` — built by S1 (#8115) on the studio schedule only |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a-filter (new), §6a (the plate it leaves), §4d/§4e (sheets); [`../../page-canon.md`](../../page-canon.md) §6 → *A narrowing names itself* |
| **Vocabulary** | Feed chrome *(primitive; replaces `FlowFeedToolbar`'s period and sub-view axes, `FlowHeaderSearch`, the calendar's «Фільтр подій» panel)* |
| **Board** | `canvas/Main.html`, `canvas/FeedFan.html`, `canvas/FeedCard.html`, `canvas/FeedSearch.html`, `canvas/FeedNarrowedDark.html`, `canvas/RoleFilter.html`, `canvas/Calendar.html`, `canvas/DeskSpace.html`, `canvas/DeskCalWeek.html`, `canvas/FlowV4.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Boards** | W1-M1-02 `FeedFan`, W1-M1-03 `FeedCard`, W1-M1-03b `FeedSearch` (`../../redesign/canvas/`); also `FeedNarrowedDark`, `DeskSpace`, `Calendar`, `RoleFilter` |
| **Decisions** | D13-F1…F6, D13-A5, D13-L4, D13-L7, D13-N5; D12-A2, B1…B7, B12, C3; DEC-184/185/188/200 |
| **Status** | spec-done (S0, #8114); owner answers recorded in DEC-370. **S1 (#8115) built it on the studio's «Розклад» (`studio`), phone only, with «Пошук» and «Дисципліна»** — the deviations are listed under *S1 as built* |

## Phone: a chip row (D52-K22, #13531 — built behind `Release.Shell.DockPrimaryAction`)

Below 1024 px the filter is one row under the screen title: «Пошук», two or three main facets, «Ще» for the rest, «Скинути» pinned while narrowed. A lit chip names its value; a tap opens the sheet of values with the dock above it (D13-L1). The row scrolls away with the list. It replaces the facet column over the dock. Boards `docs/ui/redesign/canvas/DockPrimary*`.

As built: with the flag on the row stands where `FlowFilter` is placed (the feed, the calendar, «Мої викладачі» on «Поруч» only — `PhoneRow="false"` on «Мої» and «Обрані», whose boards draw no filter), the first two facets that are not the search stand in it, the value sheets draw chips with a check (not the segment), and the dock keeps its «Фільтр» row only with the flag off.

## What it is

The one narrowing control of the app. It owns **no data**: a surface hands it a list of categories (what can be narrowed on this cell) and receives back the chosen values; the surface keeps the query. That is the only way ten different surfaces (the feed, the calendar, the public catalogue, «Учні», …) can share it.

It is **not** a view switch: Місяць / Тиждень / Список is a view of the calendar, not a narrowing (D12-B1). It is not «Прочитати все» either (D12-B5). The profile has no filter (D11b, DEC-206).

## Anatomy (phone)

| Part | Rule | ID |
|---|---|---|
| **FAB** | 56px round, `right: 16`, `bottom: 96` (above the dock, which is `--dock-h`). Rest: glass (§ *Layer*), icon `filter` (Medium tier). Narrowed: glass + `--take` 1.5px ring, never a dark disc. Open: the icon becomes `close` (×). | D13-F1, D13-L7 |
| **Badge** | A 20px count at the FAB's top-right, `--take` on `--paper`: **the number of active categories** (not of values). Absent at 0. «Відкриті» (the default view) is not a narrowing and never counts. | D13-F5, D13-F4 |
| **Fan** | Round 48px category buttons stacked upward from the FAB (`right: 20`, `bottom: 166`, `column-reverse`, 10px gap). Each has an icon and a glass label plate to its left: the category name, and after « · » the current value when it is not the default. Order bottom→top: **Пошук**, Період, Вид, Зал, Формат, Дисципліна (the categories the cell has, in that order). | D13-F1, D12-B4 |
| **Scrim** | Over the content, under the FAB/fan/card, ≈50% paper with a 2px blur. Tap on it with the fan open closes the fan; with a card open it returns to the fan. | D13-L5, D13-F2 |
| **Card** | A `FlowSheet` (no back arrow) over the dock's reserve: title Cormorant 22 left, a «Усі» / current-value hint right, then the choice, then at most one line of help. Swipe down and the scrim return to the fan. | D12-A2, D13-F2, D13-R7 |
| **Summary line** | While at least one category is narrowed: one line, `Світлий зал · Віньяса, Інь-йога` left (`--sumi-2`, values only, 13px) and **«Скинути»** right (`--take`, 44px hit area). It is a row of the list at the list's **«зараз» end** — where the feed lands (#6388) — not part of the pinned stack (see *Decisions*). | D13-F5 |

### Layer law

The FAB, the fan's buttons and plates, and the card are over content, so they are **glass**: translucent surface tone + `backdrop-filter: var(--glass-blur)` + `1px var(--glass-border)` + `var(--glass-shadow)` (`radzen-theme.css`, D13-L4). No solid colour plates. The card's body is the sheet gradient (D13-L5). The dock stays **above** the card (D13-L1: sheets z27/28, dock z29/30); the FAB is above the dock's layer so it can always close the card.

**One floating element at a time (D12-C3).** The FAB hides while another floating element owns the bottom zone (a contextual action dock, a cookie banner, a keyboard). It never stacks with them.

## Categories (D12-B4 — composed from the cell's properties)

A category exists on a cell **only if the cell can be narrowed by it**, and a category with ≤ 1 distinct value is not drawn (the invariant `StudioClassesPageTests` already holds for «Дисципліна»). «Пошук» is the only category every cell has.

| Surface | Categories | Notes |
|---|---|---|
| Studio schedule (phone) | Пошук · Період · Вид · Зал · Формат · Дисципліна | `canvas/FeedFan.html`, `FeedNarrowedDark.html`, `DeskSpace.html` |
| Calendar | Пошук · Роль · Статус · Формат · Дисципліна | «Роль» (named so at every width, owner 2026-12-24, #10655) = Мої події · Обрані викладачі · Обрані простори, **multi, all three on at rest** (D13-N5 as amended 03.11, #9446): nothing picked = all three; picking turns one off; the card draws «Усі» while narrowed; kept on the device with the other calendar filters, and a value written by the old «Роль» filter is dropped; «Статус» = Майбутні · Завершені · Скасовані (board `DeskCalStatus`, owner 2026-10-21), **multi with a default**: nothing picked = «Майбутні»; picking another keeps «Майбутні» beside it, and ending on «Майбутні» alone is no narrowing (#8201 C2f) | **Owner 03.11:** «Роль» → «Джерело» = Мої події · Обрані викладачі · Обрані простори, multi, all three on by default (boards `RoleFilter`, `RoleFilterFollow`).
| «Актуальне» | Роль | D13-N5 as amended 03.11 — the same three chips, all on by default |
| Other feed cells | Пошук, plus Період / Вид where the cell has a «зараз» axis / sub-views | D12-B4 |
| Public catalogue, `/s/{slug}/classes`, «Мої учні», «Учні» | *deferred — not in this spec* | S6/S7; «Учні» is blocked by an owner question |

Each category has one **kind**, which decides what its card shows:

| Kind | Card | Selection |
|---|---|---|
| `Search` | one `FlowLineField` (search variant), placeholder «Назва, студія, викладач» (the artboard says «…, дисципліна»; the feed's text predicate matches title, studio and instructor — never a discipline — so the label names what the field does, and discipline is the category «Дисципліна»), and the links «Шукати в усіх стрічках →» (only when the surface supplies `OnSearchAll`) and «Шукати в каталозі ›» → `/practitioners` (always; board `canvas/FeedSearch.html`, #8449) | text → `?q=` |
| `Single` | ≤ 3 options → a `FlowSegmented`-style segment row; 4+ → line-rows with a check | one value; picking applies and returns to the fan |
| `Multi` | line-rows with a check (a `FlowCheckbox` row, 44px) | any number; applies live; the card stays open |

Two rules for every kind: an option **unavailable** on this cell is muted with its reason, never removed (D47-L); a card with more than 7 options gets a search field at its top (D47-L).

## Narrowing names itself

The summary line is the canonical text of page-canon §6 → *A narrowing names itself*. Its text is built from the active categories **in fan order**, values only, categories separated by « · », multiple values of one category by «, »:

- `Світлий зал · Віньяса, Інь-йога` — «Зал» and «Дисципліна»;
- «Пошук» renders as `«ран»` (the text in guillemets);
- a default value is never written («Відкриті», «Усе»); a category left at its default does not appear and does not count;
- the line is one row, ellipsised at its right with `+N` when it does not fit (the count of values hidden), «Скинути» always stays visible.

**«Скинути»** clears every category **including `?q=`** and closes any open search; there is nothing to undo, so it needs no confirmation. It returns every category to its default — the period «Усе», the cell's first view («Відкриті») — which is what «a default is never a narrowing» means in practice (S2b).

**Empty under a narrowing** — «За цими умовами нічого немає.» with the inline action «Скинути» (the same words and action as the line). It is not the cell's own empty state: a cell with no rows keeps its own text, so a person can tell *nothing exists* from *nothing matches*.

## Persistence and URL (extension of `view=` / `?q=` / `?group=`)

| Category | Where | Parameter |
|---|---|---|
| Пошук | URL | `q` (unchanged — the card writes the same `?q=`; the header search is retired) |
| Вид | URL | `view` (unchanged; the default is not written) |
| Період | device, per cell (D12-B3) | none — `flowos-feed-period` as today |
| Дисципліна, Зал, Формат | URL | `discipline=`, `hall=`, `format=` — comma-separated stable keys, never display names. *S1: «Дисципліна» is held for the circuit and dropped on a ring switch; its URL key lands with the others in S2 (see* S1 as built*)* |
| Роль, Статус | URL | `role=`, `status=` — comma-separated |
| Disciplines of a student, city | account (D12-B3) | none — the saved filter state of #6959 |

Parameters are written with `replace: true`, as `view=` is today. A parameter the cell does not offer is ignored on read (a shared link must not narrow a cell by something it cannot show) — and is **not** counted in the badge.

## ≥ 768 (D13-A5)

There is no FAB. The categories are **a row above the list**: each a 44px text button, `Назва · значення` when narrowed (`--take-ink`, a 6px dot), `Назва` otherwise. The row follows the page's column and wraps to a second line before it scrolls. A card is a **popover** anchored under its button (a glass panel, max 360px wide, closes on outside click and Esc — `FlowSheetPanel` is a sheet only and has no popover mode, so `FlowFilter` draws this panel itself in the manner of `OptionPicker`'s popover, #7658 / D47-L1, which switches at 640 where the filter switches at 768), with the same contents and the same selection rules as the phone card. The summary line and «Скинути» are the same, directly under the row. The mechanism is the same component: the category model is identical and only the host differs.

## States

| State | Phone | ≥ 768 |
|---|---|---|
| Rest, nothing narrowed | glass FAB, no badge | row of category buttons, none lit |
| Fan open | FAB shows ×, fan and scrim | — |
| Card open | card + scrim, FAB shows × | popover under its button |
| Narrowed | FAB ringed, badge N, summary line | lit buttons, summary line |
| Narrowed, no rows | narrowed + the empty text | the same |
| Loading a category's options | the card shows a skeleton of its rows (150ms show-delay) | the same |
| Options failed to load | «Не вдалося завантажити» + «Спробувати ще» in the card; the rest of the filter keeps working | the same |

## Behaviour

- **Keyboard and focus.** The FAB is a `button` with `aria-expanded` and `aria-haspopup="menu"`, accessible name «Фільтр», `title` the same, and when narrowed «Фільтр, N». The fan is a `role="menu"` of `menuitem`s (arrow keys, Esc); each carries its category and current value in its name. The card is a `role="dialog"` with a focus trap; **Esc** closes the card to the fan, a second Esc closes the fan; focus returns to the button that opened it. Tab order follows visual order. Hover and `:focus-visible` are the `--key-press` tone on every button; nothing is hover-only.
- **Touch targets.** FAB 56px, fan buttons 48px, rows 44px, «Скинути» 44px hit area.
- **Motion.** The fan staggers in (≤ 180ms total) and the card slides as any sheet does; under `prefers-reduced-motion` both appear without movement. The FAB itself never animates at rest.
- **Idempotent.** Choosing the value already chosen changes nothing; choosing a `Single`'s «Усі» removes that category from the narrowing.
- **Scroll.** Narrowing resets the list to its «зараз» landing, as `?q=` does today.
- **Safe area.** The FAB's `bottom` is `calc(96px + env(safe-area-inset-bottom) - 10px)` clamped at 96 (the dock's own rule), so it clears the dock on every device.

## Composition

- **Composes:** `FlowIcon` (`filter`, `close`, `search`, `clock`, `room`, `discipline-tag`, `feed`; the *Формат* glyph is not registered yet — see open points), `FlowSheet` (phone card), its own popover panel (≥ 768), `FlowLineField` (search card), `FlowSegmented` (≤ 3 options), `FlowCheckbox` (multi).
- **Composed by:** `FeedPage` (one instance per cell), `FlowCalendar`, and later the public catalogue and «Учні». A surface supplies `IReadOnlyList<FilterCategory>` and reads back `FilterState`.
- **Does not compose `OptionPicker`'s Sheet mode** — it would open a sheet on a sheet. It reuses `PickerOption` as the option type and the row look of `OptionPicker` (§2) — see *Decisions*.

## Replaced, and what each surface keeps

| Retired | By | Spec to amend |
|---|---|---|
| `FlowHeaderSearch` in the app header | category «Пошук» | `FlowHeaderSearch` (already marked retired by DEC-200; its public `/p` use remains) |
| `FlowFeedToolbar` period scope, 44px period key, sub-view axis | categories «Період», «Вид» | `FlowFeedToolbar` (S2 builds it; this slice only records the target) |
| the plate «ONE axis at a time» | nothing on the plate; «Прочитати все» is an assist row (D12-B5) | `component-canon.md` §6a, §6a-subview |
| calendar «Фільтр подій» panel, `flowos-calendar-sources` | «Роль», «Статус» | `FlowCalendar` (S4) |

## Decisions (reversible, in canon — «Decision: … — источник: …»)

1. **Decision: the component is `FlowFilter` with a `FilterCategory` model (id, label, icon, kind, options, current value, default).** — source: audit comment on #7313 («Decide yourself»).
2. **Decision: the badge counts categories, not values.** — source: D13-F5 (newer than D12-B5).
3. **Decision: fan order bottom→top is Пошук, Період, Вид, Зал, Формат, Дисципліна; «Пошук» first (nearest the thumb).** — source: `canvas/FeedFan.html`, audit comment.
4. **Decision: the summary line is a row of the list at its «зараз» end, not in the pinned stack.** Where that end coincides with the list's start it is the first row; that is a coincidence of the cell, not the rule. The pinned stack's height is the invariant #3332 protects (switching cells must move nothing), and a line that exists only while narrowed would change it. D13-F5's «під табами» is a positional wording, not an attachment. — source: page-canon §6 → *A narrowing names itself* (owner 2026-09-27: the line stands at the «зараз» end of the list, #6388), component-canon §6a (#3332). *The artboard `FeedNarrowedDark` draws it under the tabs; on a list whose «зараз» end is its start the two coincide.*
5. **Decision: summary abbreviation is « · » between categories, «, » between values, `+N` at the overflow.** — source: audit comment («Світлий зал · Віньяса, Інь-йога»).
6. **Decision: the card does not nest `OptionPicker`'s Sheet; it reuses `PickerOption` and the row look.** — source: component-canon §4d (one sheet at a time), D47-L1. S1 may host `OptionPicker`'s inline body instead if it can be rendered without its own sheet; the contract above does not change.
7. **Decision: URL parameters are `discipline`, `hall`, `format`, `role`, `status` (keys, comma-separated), next to the existing `q` and `view`; an unknown parameter is ignored and not counted.** — source: audit comment («URL params as an extension of `view=`/`?q=`/`?group=`»).
8. **Decision: popover focus trap, Esc → fan → closed, focus back to the opener; the card shows a search field from 8 options.** — source: audit comment, D47-L.
9. **Decision: «За цими умовами нічого немає.» + «Скинути» is the narrowed-empty state, distinct from the cell's own empty.** — source: `period-filtered-empty` (component-canon §6a, #6382), page-canon §6.
10. **Decision: the «Пошук» card has no own «Очистити»; «Скинути» is the one reset.** The artboard `FeedSearch` draws «Очистити» in the card's header; the audit lists this as an owner question with the recommendation **no**, so the spec follows the recommendation and the mockup omits it (Zenbook confirmed, #8116: the global «Скинути» is the one reset). — source: #7313 audit comment (owner-question registry, recommendation «no»).

## Answered by the owner, 2026-10-20 — [DEC-370](../../../domain/decision-log.md)

These were the open points; the owner's answers (accepted by the recommendations, items 10–14, 32) make them decisions:

- **«Період»** = «Сьогодні · Тиждень · Усе»; **«Вид»** = «Відкриті» + the existing sub-views (item 11).
- **«Час»** is dropped (item 12). **«Формат» and «Зал»** come from the data and are drawn at two or more values, like «Дисципліна» (item 13).
- **«Учні»** — «Стан» = the D27-S7 values, «Абонемент» = the subscription state; the segments «Ходять / Нові / Зникли / Усі» stay tabs (item 10). This unblocks S6.
- **Public lists first**, staff lists later (item 14).
- **The summary line** is a row of the list at its «зараз» end, **«Скинути» is the one reset**, the search label is «Назва, студія, викладач», `discipline=` arrives with S2 (item 32) — Decisions 4, 10 and the label note above are ratified.
- **Still open, not blocking:** the «Формат» glyph is not registered in `FlowIcon` (S2 registers it); the constraint for «Мої учні» (a filter there must not expose more than D27-T3 allows) stays a constraint.

## S1 as built (#8115) — what the first surface does and does not yet do

- **Where:** the Host's «Розклад» (`FeedGroupPolicy.StudioId`), all three sub-views, from 0 to 767px. Nowhere else mounted it in S1; the row + popover from 768 arrived in S2b (below).
- **«Дисципліна»** narrows on the class's taxonomy slug (`IEventFeedItem.DisciplineKey`, set from `FeedSlotDto.Discipline`; `FeedFilter.MatchesDisciplines`). Only «Відкриті» carries it: «Чернетки» and «Усі» are built from `ScheduleSlotDto`, which has no discipline, so there the category is not drawn (fewer than two values) and only «Пошук» is offered. Options are the slugs of the loaded window, resolved to the display name by `DisciplineDisplayName`.
- **«Пошук»** writes the same `?q=` as the header search, which stays mounted until S3, so the two coexist and show the same text.
- **Not built in S1, by design:** the `discipline=` URL key (S2 wires all URL keys together; the honoured-request tuple in `FeedPage` is left untouched), the link «Шукати в усіх стрічках →» (rendered only when the surface supplies `OnSearchAll`; the cross-feed result list is still inside the header search, S3), «Період» / «Вид» / «Зал» / «Формат» (S2+).
- **Two filter glyphs on one screen** until S2: the period key on the plate (`filter`, #6382) and the FAB draw the same icon. S2 retires the key; nothing is changed here.
- **The card title** uses `--serif` like every sheet title today; D13-R7's Cormorant lands with the typeface itself, not with this component.

## S2 — what the filter replaces, cell by cell (#8169; owner 2026-10-21: «с появлением фильтра будут убраны старые»)

S1 put the filter on one surface and removed nothing, so the host's «Розклад» now draws two funnels, the header search beside «Пошук» and the old sub-view axis. The owner's word of 2026-10-21 is that the old controls go **with** the filter, not after it. The look of the filter is approved on the mockups and is **not redrawn** here; this section is only the list of what is built where and what is removed where, written before the code (Zenbook's condition). Inventory: a read-only pass over `FeedGroupPolicy`, `FeedPage`, `FlowFeedToolbar`, `FlowHeaderSearch` on `main`, 2026-10-21.

**Rules (decisions of this slice, each reversible):**

1. **Decision: the filter is on EVERY feed cell — phone and from 768 — in the same PR that retires the old period scope, sub-view axis and period key on the feed.** A cell is never left without «Пошук» or «Період». The look is the approved boards, not this spec: **phone** — `canvas/FeedFan.html` (the fan: Пошук · Період · Усе · Вид · Відкриті · Зал · Формат · Дисципліна), `canvas/FeedSearch.html` (the «Пошук» card, «Шукати в усіх стрічках →», «Скинути»), `canvas/FeedNarrowedDark.html` (narrowed); **from 768** — the row of categories above the list, `canvas/Wide.html`, `canvas/TabletSplit.html`, `canvas/NavDesk.html` (`Пошук · Період · Усе · Вид · Відкриті · Зал · Світлий · Формат · Дисципліна · Скинути`). The boards draw the feed **with no plate and no sub-view tabs** under the page's tabs: that is the target of S2b. — source: owner 2026-10-21 (control goes with the filter; the boards are the only visual source); Zenbook's condition.
2. **Decision: the plate's period scope, sub-view axis and 44px period key are retired** — they are one set (the period collapses into the key only when the axis exists) and go together. **The plate itself stays for one thing only until its board exists: «Прочитати все» (rule 7).** The pinned stack loses the plate's 44px **on every cell at once**, so switching cells still moves nothing (#3332's invariant is about difference between cells, not about the height); the guards that measure the plate follow it — `FeedTopOccluderCssGuardTests`, `FeedWideOffsetTests`, `FlowSegmentedTouchTargetGuardTests`, `InkContrastGuardTests` (`.ftb-x`), the E2E `FeedBottomFadeGeometry`. — source: spec *Replaced* table; `FlowFeedToolbar.razor:30-44`.
3. **Decision: «Період» is a category on every cell whose rows have a timeline axis** (`FeedDayMarkerRule.HasTimelineAxis` of the active sub-view's role, plus Discover and Favorites as today), kept **on the device, per cell** (`flowos-feed-period`, unchanged), default «Усе» (board: `Період · Усе`), the same predicate and direction as today. **No board draws the category while a search is applied** — see *No board* below; until it exists the behaviour is today's: the period is not applied while `?q=` is, and the category is drawn as it is otherwise. — source: `FlowFeedToolbar` behaviour (§6a); boards `FeedFan`, `Wide`.
4. **Decision: «Вид» is a category on every cell with more than one sub-view**, on `view=` as today; the default sub-view is not a narrowing. It replaces the sub-view axis. — source: spec *Persistence and URL*.
5. **Decision: «Пошук» is on every cell** and writes the same `?q=` with the same predicate (`FeedFilter.MatchesText`: title, studio, instructor).
6. **Decision: «Пошук» in the filter writes the same `?q=`; the header search leaves a page only when everything it does is drawn in the filter.** The one thing the header search does that the filter does not yet draw is the cross-feed result list behind «Шукати в усіх стрічках →» (`canvas/FeedSearch.html` draws the link, **no board draws the list**) — see *No board* below. Until that board exists the header search stays mounted (it is the only holder of the cross-feed list), the link is not rendered, and the two coexist as in S1. — source: owner 2026-10-21 (nothing the agent invents); S1 as built.
7. **Decision: «Прочитати все» is not moved or redrawn by S2.** No board draws it (not one of the 344 under `canvas/` carries the words); D12-B5's «assist row» has no board, so it is *No board*. Until one exists the plate keeps this one button, on a cell with unread notifications, exactly as today.

**No board (the places S2 stops at, one line each; the owner draws, the agent implements):** `нет доски: «Період» під пошуком · стан категорії і причина · FeedPage ApplyQueryAsync / FilterCategory «Період»` · `нет доски: cross-feed результати · список після «Шукати в усіх стрічках →» · FlowHeaderSearch / CrossFeedSearch` · `нет доски: «Прочитати все» · кнопка або рядок на ячейці з непрочитаними · FlowFeedToolbar.razor:51-57`. Whatever depends on one of these keeps today's behaviour until its board lands. **Boards drawn for #8171 (pending the owner's approval in the docs PR):** `canvas/FeedFanSearching.html` («Період» muted under a search, with its reason), `canvas/FeedSearchAll.html` (the cross-feed result sheet on a phone; on ≥768 the same results are `MenuSearch`, `DeskMenu`), `canvas/FeedReadAll.html` / `FeedReadAllDark.html` / `DeskFeedReadAll.html` («Позначити все прочитаним» — the same control as «Вхідні» (D14-I3): a text button at the right of the title line of a titled cell, 13px / 600 in `--take-ink`, present only while something is unread, no count) and `FeedReadAllSpace.html` (a cell of the space's strip, which has no title line: the same button right-aligned on a line under the strip). The header search was retired earlier (D13-F3), so «the header search is not mounted on the feed» already holds on `main`.

**The list, by cell** (the plate's parts and the header search leave **every** row below; what each row GAINS in S2b, and what waits for S2c):

| Facet · cell (sub-views) | S2b: the filter offers | S2c (needs data) |
|---|---|---|
| Student · «Актуальне» | Пошук · Період | Формат (`Format` is set on the student's rows) |
| Student · «Навчання» | Пошук · Період (backward) | — |
| Student · «Обране» (Обрані · Запити) | Вид · Період (follows only) · Пошук | — |
| Student · «Досліджуйте» | Пошук · Період | Дисципліна (the key is not set on practitioner cards — to find) |
| Teacher · «Актуальне» | Пошук · Період | Дисципліна · Формат |
| Teacher · «Розклад» (Відкриті · Вільні · Усі) | Вид · Період · Пошук | Дисципліна · Формат (Відкриті); Формат · Статус (Усі) |
| Teacher · «Учні» | Пошук | — |
| Teacher · «Оплати» | Період (backward) · Пошук | Статус |
| Teacher · «Бронювання» (Записи · Черга · Запити) | Вид · Період · Пошук | Статус |
| Teacher · «Простори» (Оренда приміщень · Запити) | Вид · Період · Пошук | Статус |
| Teacher · «Довіра» (Підсумок · Історія) | Вид · Пошук (Підсумок) / Період · Пошук (Історія) | — |
| Host · «Актуальне» | Пошук · Період | Дисципліна · Формат |
| Host · «Розклад» (Відкриті · Чернетки · Усі) | **Вид · Період · Пошук** (Пошук and Дисципліна already built in S1) | Дисципліна (data gap: the drafts and all rows have no key) · Формат · Статус; Зал (needs a hall id on the row) |
| Host · «Оплати» | Період (backward) · Пошук | Статус |
| Host · «Клієнти» (Активні · Усі) | Вид · Період (backward) · Пошук | — |
| Host · «Бронювання» (Усі · Черга) | Вид · Період · Пошук | Статус |
| Host · «Замовлення» (Pro) | Період (backward) · Пошук | Статус |
| Host · «Абонементи» | Період · Пошук | Статус |
| Host · «Повідомлення» | Період (backward) · Пошук | — |
| Host · «Викладачі» | Пошук | Дисципліна (to find) |
| Host · «Обране» | as the student's «Обране» | — |
| Host · «Оренда» | Період (backward) · Пошук | Статус |

**Data gaps found (S2c, not guessed):** the host's «Чернетки» and «Усі» rows (`SlotFeedItem`) carry no `DisciplineKey`; no row has a hall id (the hall is text inside `Location`), so «Зал» needs the id added to the projection; no row exposes a role, so «Роль» has no data anywhere; the «Формат» glyph is not registered in `FlowIcon` yet.

**Slices:** **S2b** — the filter on every cell with «Пошук», «Період», «Вид» as the boards draw them (the fan on a phone, the row of categories from 768), **the period scope, the sub-view axis and the period key retired on the feed**; the header search and «Прочитати все» stay until their boards (above); the PR carries a `Board:` line with the boards named here, the staging screenshots at 390 and 1440 next to them in the same states, and a live pass of a host, a student and a teacher at 390 and 1440 (so no cell is left without search or period). **S2c** — «Формат», «Дисципліна», «Зал», «Статус» and the URL keys together, with the data gaps closed. The calendar's own panel is S4.

**New texts:** none. Every word is existing wording or on a board («Період», «Вид», «Пошук», «Скинути»). *(An earlier draft of this section named a text for the muted «Період»; with no board for the state it is gone.)*

## S2b as built (#8171) — the phone half of S2

**Board:** `canvas/FeedFan.html`, `canvas/FeedCard.html`, `canvas/FeedSearch.html`, `canvas/FeedNarrowedDark.html`. On a phone **every feed cell** (host, teacher, student) carries the filter with the categories the S2 table gives it — «Пошук»; «Період» on a cell with a timeline axis (not while a search is applied); «Вид» on a cell with more than one sub-view; «Дисципліна» where the rows carry one — in the fan order of the board (`Пошук · Період · Усе · Вид · Відкриті · Дисципліна`). A single category with a default names its value at rest (`Період · Усе`); its card is the underlined segment sharing the card's width, the hint on the right «Усі», the help line under it (board `FeedCard`). The period scope, the sub-view axis and the period key leave the plate below 768 (CSS); a plate with nothing on it is not drawn there, and «Прочитати все» keeps its place (no board). The summary line names the period and the view as well; the old period line is hidden on a phone. **From 768 nothing changes:** the old plate, axis and period line stand, the filter's line writes only the search and the disciplines — until the row of categories (`Wide`, `NavDesk`, `DeskSpace`) replaces them in the next slice. **Not on a board, left as it was:** the «Заняття | Зали» switch of the host's «Розклад».

## S2b as built (#8171) — the 768+ half

**Board:** `canvas/Wide.html`, `canvas/DeskSpace.html`, `canvas/TabletSplit.html`. From 768 there is no FAB: the categories are **a row of pills above the list** (pill 36px with a 44px hit area, 18px radius, a 1px line at 13% of the ink; `Назва · значення`, the value in the regular weight; «Пошук» carries the search glyph; a narrowed pill takes the `take` line, ink and a 7% wash), «Скинути» at the right end of the row while anything is narrowed (underlined, the line's own class — it never changes the row's height), and a card is **a popover** under its pill (300px, 20px radius, 16px padding, the glass tone; a serif title and «Усі» on the right — a button that clears the category while it is narrowed, the hint otherwise; the options are chips that wrap, a short single with a default is the underlined segment as on the phone; outside click and Esc close it and give the focus back to the pill; a single choice closes it, a multi stays open). The pills carry `data-category="<id>"`; the row is inset 16px like the list under it.

**The old controls are not drawn at any width** where the filter stands in (every cell but the halls view): the plate's period scope, sub-view axis and period key are left out of the markup (`FlowFeedToolbar.FilterStandsIn`), the old period line is not rendered, and the summary line is the phone's (hidden from 768 — the row names every narrowing itself). What the plate still holds is «Прочитати все» (no board draws it), and a plate with nothing on it is not drawn.

**Not on a board, built from the phone card's own contents** (reported as `нет доски`): the popover of «Пошук» (the line field + «Шукати в усіх стрічках →» + the help line) and of «Період»/«Вид» (the segment). «Зал», «Формат» and «Статус» are drawn on the boards' row but have no data yet — they arrive with S2c (the data gaps above), so the row today holds «Пошук», «Період», «Вид», «Дисципліна» where the cell offers them. The popover of a row whose last pills would overflow the column opens from its right edge.

## Discrepancies / backlog

- `FilterRail.dc.html` (`../../redesign/project/`) is the older prototype — a back arrow in the card, «Скасовані», hard-coded colours, a non-glass FAB. **Do not copy it** (NEW-P6 §6, «Не переносити»).
- Stale text to propagate (done in this slice): `component-canon.md` §6a / §6a-subview (the plate carries the filter, «456 against 314», «one axis at a time»), `FlowHeaderSearch` and `FlowFeedToolbar` specs, `canon-changes.md` R19/R20.
- Guards that will have to follow the plate in S2, not here: `FeedTopOccluderCssGuardTests`, `FeedWideOffsetTests`, `FlowSegmentedTouchTargetGuardTests`, `InkContrastGuardTests` (`.ftb-x`), E2E `FeedBottomFadeGeometryTests`.

**One reset control (#8765).** Every «Скинути» / «Усі» in the filter — the row's reset and a card's «Усі» — is [`ResetLink`](../ResetLink/spec.md): underlined 13/600 take-ink, one component, no local variant.
