# Flow Workspace — the launcher sheet («Меню») — spec

> **Owner 2026-12-28 (D52-N21; boards `MenuPlacesSpace`, `MenuPlacesTeach`, `MenuPlacesSpaceGroup` + `Desk*`, `Dark`) — tiles by group again, the row of places stays.** плитки за групами замість одного списку D52-N20 («Учні», «Ведучі», «Запити», «Гроші», «Вміст», «Приміщення» у простору; «Мої учні», «Співпраця», «Зали», «Виплати», «Вміст», «Попит поруч» у викладача); над плитками картка найближчого заняття й дві пілюлі («Огляд» та «Імпорт розкладу» чи «Мій розклад»), під ними «Створити заняття», «Налаштування» — шестерня біля назви місця (опуклий круглий ключ 44 px, #13796); плитка з кількома пунктами відкриває їх у тій самій шторці, з одним — веде одразу на сторінку; лічильник на плитці лише там, де чекають дії (D52-N7). This replaces the one list of the note below.

> **Owner 2026-12-27 (#12982, D52-N20; boards `MenuPlacesSpace`, `MenuPlacesTeach` + `Scrolled`, `Search`, `Desk*`, `Dark`) — the places of a space owner and teacher are one list of groups.** Under the place's name and its nearest-class card stand collapsible groups (head 36 px; a closed head carries what waits inside; «Гроші» and «Вміст» start closed), rows of 44 px (one column on a phone, two from 1024 px) and one pill «Налаштування». The search field and the row of places stay while the list scrolls; typing that matches rows of the place shows only them (the card gives way), Enter searches everywhere. This replaces, for these two places, the tiles, the pills and «Усе про …» described below; «Навчання» is unchanged.

> **#13924 (boards `MenuPlacesLearnLevels`, `MenuPlacesLearnHours`) — the card «Мій план» by the plan's form:** a plan by levels reads the level's name over one segment per level, the student's own one half full; a plan by hours reads «12 з 40 год» over one solid bar; a plan by steps is unchanged. Only active plans are counted.
>
> **Owner 2026-12-15 (#12972, D52-X101; boards `MenuPlacesLearnFive`, `DeskMenuPlacesLearnFive`) — «Навчання» у учня: картка «Мій план», плитка «Викладачі» і pill-и «Абонементи», «Оплати», «Запити» (за прапорцем Seek), «Налаштування» (у два стовпці й на телефоні). «Обране», «Знайти заняття», «Запропонувати» і рівень «Усе про навчання» прибрано — вхід через «Викладачі». Це замінює опис «Навчання» нижче.**
>
> **Owner 2026-12-04 (#11658, D52-X29 / D52-X29b; boards `MenuPlacesLearnPropose`, `ProposePick`, `ProposeSheet` + `Desk*`) — «Навчання» reads «Мої абонементи · Запропонувати · Усе про навчання».** «Запропонувати» is a button, not a link: it closes the menu and opens `ProposeSessionSheet`, which the shell root mounts once (`ProposeSessionState`, like `HelpSheet`), because the launcher is gone the moment it closes. On a phone (<768 px) the place has these three pills and no «Налаштування» (`.dp-pill--desk`): the learning settings are the row «Налаштування» in «Усе про навчання»; the pill before it, when odd, takes the whole row. From 768 px «Налаштування» stays the last pill.

> **Owner 2026-11-29 (#11746, D52-N19; boards `MenuPlaces*`, `MenuPlacesTeach360`, `MenuPlacesStudentOdd360` + `Dark`) — on a phone (<768 px) the pills of a place stand in two equal columns** at every width: a long label wraps to a second line (a pill is at least 44 px high); an odd last pill takes the whole row, and so does an odd last tile. A tile is 92 px high with its padding inside, so the menu does not scroll at 360×740 (D52-N18). The panel from 768 px is unchanged.

> **Key look — D52-K2 (owner 05.11, boards `KeyStyleMenu`, `DeskKeyStyleMenu` + `Dark`; layer 4 of #9601).** In the «Меню» panel the place keys are 52 px round raised keys (the chosen place pressed in, label green 700), tiles are raised plates, the pills («Усе про простір», «Налаштування») are raised with the smaller shadow, the panel is the key's own surface (`--key-face`), the «Я» card's round keys are raised. The space name is one eyebrow line 11/700 caps «ПРОСТІР ДИХАННЯ · ВЛАСНИК» under the row of places, not a serif title. The search field stays flat. **Layer 6/6 of #9616 (D52-K6):** from 1024 px the panel stands 14 px off the rail plate's outer edge (12 + 92 + 14 = 118 px from the left, board `DeskKeyStyleMenu`), 14 px from the bottom and 12 px from the right; a round key of the «Я» card that sits on the photo has no light shadow (`--key-raise-on-media`, D52-K6), on the bare card it keeps `--key-raise`. The tiles and the panel use `--key-raise`; the pills of «Усе про простір» and «Налаштування» keep the board's `--glyph-raise-sm` (3/3/7, light .8) — the board draws them so and K6 softens only `--key-raise`. *Not drawn in the K-style boards:* the heading of «Навчання» / «Викладання» (the older `MenuPlacesTeach` / `MenuPlacesStudent` boards still draw the serif 22 px title, which stays), the empty space, a teacher without a space, the hard gate.

> **Owner 2026-10-27 (#8861 layer 2, D52-N12; boards `DeskMenuPlacesSpace`, `DeskMenuOwnerPhoto`, `DeskMenuPlacesTeachAll`, `DeskMenuPlacesStudentAll`, light and dark) — from 1024 px the «Меню» is ONE panel, 840 px, on the rail's own plate:** «Шукати в усьому» over the whole width (the cursor is in it on open; a 2 px take frame); on the left the places — «Навчання» (Обране · Плани), «Викладання» (Напрями · Сторінка · Виплати, and «Тариф» for a teacher with no space), «Простори · N» (one tinted block: per space its name, role, «Налаштування ›» = the space's settings, then «Розклад · Оплати · Абонементи · Тариф», the count of «Оплати» in rose; «+ Створити простір» last), or «Почати» for one with neither; on the right the person as the practitioner page draws them — the photo or a dashed frame with the first letter, role · city, name, the link to the public page (the e-mail for one without), icon-only round buttons «Сповіщення · Тема · Мова · Налаштування» and the 52 px «Вийти» (a POST form). **Below 1024 px the same markup is a bottom sheet (layer 3; boards `MenuPlacesSpace`, `MenuPlacesTeach`, `MenuPlacesStudent`, light and dark):** the grab handle, the scrim (a tap closes it), the search and the same groups, four buttons to a row (64 px high, above the 44 px floor); it covers the dock and closes by swipe, scrim or Escape — no «Назад» (D52-E2). The person is a second sheet — `?menu=me`, raised by the header avatar and by an old `/me/account` link (boards `MeOwner`: 420 px without a photo, `MeOwnerPhoto`: 560 px, `MeStudent`). The rail has no avatar; `/me/account` on a desktop redirects to `/me/feed?menu=me` (the person lit). Not drawn for want of a reader: the quiet-mode moon on «Сповіщення», «Викладачі», the teacher's «Тариф» for a host who also teaches (his plan is the space's).
>
> **Owner 2026-11-05 (#9559; boards `TabletMenuMe`, `TabletMenuMeNoName`, 834×1194) — from 768 px to 1023 px the PERSON is a panel, not a bottom sheet:** 384 px wide, 12 px from the right edge and 68 px from the top (under the header avatar that raises it, `?menu=me`), the scrim over the page, the card inside it at the phone's proportions (at most 384 wide, 420 high without a photo, `MeOwner`), the keys on its right as on the phone. A bottom sheet is only below 768 px. **No photo and no name:** the big letter is the first letter of the e-mail (never «?»), the line under the role label is the e-mail, and a student has no public-page link (`TabletMenuMeNoName`). *Not drawn:* the places of «Меню» (the dock key) between 768 and 1023 px — a bottom sheet until the owner draws otherwise; a dark variant (no dark `TabletSplit` to base it on).
>
> **Owner 2026-10-22 (P0 «Оболочка»; board `MenuPlacesSpace` / `DeskMenuPlacesSpace`; the flag `Release.Shell.MenuBoard` and the old tile grid were removed, #10828 layer 7b) — the launcher is the screen of the board Menu.** The sheet is full height UNDER the header, with **no scrim**, the dock visible and its «Меню» key staying «Меню», lit (not «Закрити»), and the grid of tiles gives way to the sections **«Моє» · «Мої простори» · «Викладання» · «Інше»**. A person sees only what they have: no empty section, no row without a page.
>
> | Section | Rows | Where / source |
> |---|---|---|
> | «Моє» (the phone screen before #8861 layer 3 — gone) | «Навчання», «Обране» | `?group=enrollments`, `?group=favorites` — those the person's roles open. «Мої викладачі» has a board (`MyTeachers`) and no page yet: **no row until the page exists** |
> | «Мої простори» | the space card — monogram (first letters of the first two words of the name), the name, chips «Огляд · Оплати · Розклад · Абонементи · Учні · Магазин» with the count of the cell (`GetRingCountsAsync`; «Оплати» in the attention ink). **Two chips are not ring cells (#8526):** «Розклад» leads to the studio cell's «Усі» view (`/me/feed?group=studio&view=all`) and «Магазин» to the Shop category of settings (`/settings?active=shop`); both carry no count, and «Магазин» is always shown. **From 1024 px the card is DeskMenu's:** only «Розклад · Оплати · Абонементи», in one row, the chips at the board's 30 px / 12 px type (at the phone's 44 px the three overflow the 400 px sheet) | the name is read ONCE per circuit (`ShellSpaceNameState`, through `IStudioSettingsClient`'s own child scope — ADR-0014; `Invalidate()` for a rename, which has no UI path today) **The card follows the person's membership of the Host facet (`HoldsAsync`), not the active hat (#8521):** an owner wearing Teacher or Student still sees it, its chips read as the Host ring. |
> | «+ Створити простір» | `/onboarding/host` | **only a person WITHOUT a space** (owner 2026-10-20, one space first — newer than the board, which draws it for an owner) |
> | «Викладання» | «Учні» (a teacher without a space), «Публічна сторінка» `/p/{slug}`, «Виплати» `/practitioner/payments` | the Teacher role — the test `/settings?place=teach` and every `/practitioner/*` row ask, so a practitioner profile without the role has no place (#12009); a teacher's «Огляд» has no destination today, so no row |
> | «Інше» | «Налаштування» `/settings` | everyone |
>
> **Not in this slice:** the row captions («1 план», «38 · 24 ходять», «власник · 2 зали · 3 викладачі», the payouts provider name / «не підключено»), each from its own reader — a caption without a reader is a task item, never an invented number. **The flag stays off in production until they exist** (the owner's call at promotion). The back gesture of the phone closing the screen is not built yet; the dock's «Меню», Escape and the swipe close it as before.


> **D16 (DEC-225, owner 2026-10-12):** inside «Розклад» a switch **«Заняття · Зали»**; «Зали» shows the free hours of the week and a strip 07–22 per hall; «Запити на оренду» is a block of the space's «Потребує дії» (none when confirmation is automatic). **Not yet in code.**

> **D15 (DEC-215, DEC-216, owner 2026-10-12):** the space's tabs are a fixed order **«Оплати · Розклад · Абонементи»** with «Розклад» the default; «Учні» and «Магазин» are sections outside the tabs, reached from the quick links in the menu. Replaces the order of D13-N8 (DEC-203 item 6).

> **Superseded in part by DEC-203 (D13-N9, A4, owner 2026-10-12):** the launcher sheet is the «Меню» screen (a panel from 768): Моє (Навчання · Обране; «Актуальне» is a dock key) · Мої простори (+ «Створити простір»; «Відкрити студію» while there is no space) · Викладання (Публічна сторінка · Виплати · «Стати викладачем» until a teacher) · Інше (Налаштування). Account tiles move to «Профіль».

| field | value |
|---|---|
| **Route** | none — a sheet raised by the dock's «Меню» key over any nav-mode page (#6368). `/me/workspace` was removed. |
| **Component** | `src/Web/FlowOS.Web.UI/Components/Shared/LauncherSheet.razor` (rendered by `FlowDock`) |
| **Layout** | shell overlay — no layout of its own; it sits over whatever page is open |
| **Auth** | auth |
| **Archetype** | SHELL-tier overlay: a bottom sheet on narrow, a floating window above the dock on wide |
| **Board** | `canvas/MenuPlacesSpace.html`, `canvas/NavPhoneHost.html`, `canvas/NavPhoneStudent.html`, `canvas/DeskMenuPlacesSpace.html`, `canvas/NavDesk.html`, `canvas/NavDeskItems.html`, `canvas/Wide.html`, `canvas/NavRules.html`, `canvas/NavProfile.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 (destination naming) |
| **Status** | shipped (#5335); layout revised (#5387); Student upcoming widget (#5605); grouped + count badges (#6138); header pairing + topmost hairline corrected (#6189); Student: one upcoming row per teacher, no heading, tiles as one sequence (#6351); **page → sheet, route removed (#6368)** |

> **Data and the app (#13900):** the sheet draws what `IMenuReader` answers (`PersonMenu`) and searches through `IMenuSearch`; the web answers in the circuit, the app over `/api/me/menu…`. The app gives its own person's part (`PersonPart`). When a read fails, the host is asked first (`ScreenFailure`): a spent session is its own to end.
> **A result of the search in the app (#14125):** a found class, «Як пройшло?», followed teacher or learning plan opens its own page, and «усі ›» shows the other rows of the cell in place (the head of a group with nothing more to show is not a key). A teacher's and a space's rows lead to the cell on the site; on the site every result does.

## What this is

**Since #6368 (owner ruling 2026-09-26) this is a sheet, not a page.** The owner's words: «не стоит
сильно морочить голову и просто убрав кнопку воркспейс, добавить кнопку меню, которая по клику
поднимала бы шторку над любой поверхностью». And on the route: «маршрут убираем, думаю шторку
правильней показывать другими средствами». Everything below that describes the **grid** (tiles, rows,
icons, badges) still holds; it now renders inside the sheet. The Student upcoming widget does **not**:
the sheet carries icons only (*Upcoming widget* below). Everything
that described a **page** (a route, a landing, the dock key "lit while you stand on it") is replaced by
*The launcher sheet* below.

A **role-aware app-launcher grid**: one squircle tile per destination the actor's active facet can
reach, iOS-homescreen-style (4 tiles/row on mobile). Owner-requested (Danylo, 2026-09-07, iterated
live as an Artifact preview before landing here) because the `/me/feed` ring's own scaling limit —
Host resolves 19 cells, Teacher 19 (`FeedGroupPolicy.HostRankOrder`/`TeacherRankOrder`; counts as of
#6136, see *Content* below — Teacher is 12 since #6299) — doesn't
page well by swipe alone. The grid shows every reachable destination **at once**, zero gestures,
instead of one-at-a-time by ratchet.

**Workspace REPLACED Стрічка as the dock's home key (#5335; the key itself became «Меню» in #6368).** This was **not** the starting design — the
first iteration kept Workspace as an *additional* surface alongside the ring — but the owner
corrected this mid-review: the ring's own paging problem is the reason Workspace exists, so keeping
both means the paging problem is still there, just one tap further away. «Актуальне» is now an
**ordinary tile** in the grid, identical in treatment to every other tile — not a special anchor, not
a separate dock destination. Opening it is how you reach the chronological stream; the stream itself
(the ring, `FeedGroupPolicy`'s fan-out, #2902/#2904) is unchanged *as a destination*, only how you
arrive at it changes.

## The launcher sheet (#6368)

**#6944 (epic #6941, owner 2026-10-04) supersedes two of the answers below: «Актуальне» is a dock key again and is NOT a tile; the dock order is Актуальне · Меню · Календар.** Everything in this spec that says «Актуальне» is a tile, sits bottom-left, or is the sheet's thumb-row anchor is **historical** from here on. What the sheet carries now:

- **No «Актуальне» tile, for any facet.** `FeedGroupPolicy.GridOmits` drops it with «Обране» (it stays the ring's centre cell — only the tile is gone), and `LauncherSheet` never builds it. Tile counts move accordingly: Student 4 → 3 (Досліджуй · Викладачі · Навчання), Teacher 8 → 7, Host 13 → 12.
- **No «Викладачі» tile for the Student (owner 2026-10-08, #7202).** The `public-practitioners` tile (#6696, the link out to the public directory `/practitioners`) is removed from the Student sheet; `FeedGroupPolicy.PublicPractitionersTileId` and `LauncherSheet`'s Student-only extra tile are gone. The Student sheet is **Досліджуй · Навчання · Профіль · Зворотній звʼязок** — 4 tiles, one line at every width. The public directory stays reachable from the public header and from a teacher's name in an open class; the Host's «Викладачі» feed cell (`practitioners`) is a different destination and is untouched. Everything below that places «Викладачі» in the Student's grid (#6696, #6351, the tables) is **historical** from here on.
- **«Меню» opens the sheet over the page, and «Актуальне» is one tap away on the dock beside it** ([`../../components/FlowDock/spec.md`](../../components/FlowDock/spec.md)).
- **One flat flow, no fixed last row (owner 2026-10-06, #6944).** With the anchor gone the grid is re-balanced: the business cells and the consumer lenses (Teacher/Host: Сторінки · Навч. плани [· Оплати]; Student: Досліджуй · Викладачі · Навчання) are ONE ordered list — business first, lenses trailing — and `.ws-row`'s `flex-wrap` packs it to the tier's column count. The separate bottom row existed only to keep «Актуальне» bottom-left under the thumb (*Rows* below); the "two full lines of four" and "bottom-left for every facet" promises there are **historical**. `FeedGroupPolicy.GridRowsFor` returns a single row.
- **«Актуальне» key carries no counter (owner 2026-10-06).** The tile used to show the unread-notification badge from `GetRingCountsAsync`; the dock key deliberately shows none, so the ring and the sheet's other tiles remain the only badge surfaces.
- **Current tile** is unchanged in rule but loses its most common case: over the bare feed (`/me/feed`) no tile is current, because that page is the dock's lit «Актуальне» key; over `/me/feed?group=<id>` that cell's tile is.

### «Знайти зал» — the teaching tile (#7361, D16-R4, DEC-225)

The **Викладання** group carries one more tile, **«Знайти зал»** → `/practitioner/find-hall` ([`pages/me/find-hall/spec.md`](../me/find-hall/spec.md)), for a person with a practitioner profile only. It is an ordinary `.ws-tile` link (navigates and closes the sheet; **current** when the page underneath is its own), with `data-track-click="workspace_tile_open"` and the new value `data-track-click-tile="find-hall"` of the existing event. It is not a feed cell: like «Профіль» it is appended by `LauncherSheet`, not part of `FeedGroupPolicy`, never counted or badged. Tile counts move by +1 wherever it is shown.

### Account tiles — «Профіль» and «Зворотній звʼязок» (#7053, epic #6941, owner 2026-10-07)

**The sheet carries two tiles that are not feed cells: «Профіль» and «Зворотній звʼязок».** They left the header account menu (`FlowAccountMenu`, which keeps only the account — Налаштування · Pro · Платформа · Вийти) and are the **last two tiles of the one flat flow, after the consumer lenses**, for every facet. They are not part of `FeedGroupPolicy` (not a ring cell, not counted, never badged): `LauncherSheet` appends them after `GridRowsFor`, so the policy and its guard tests are untouched.

- **«Профіль»** → `FacetRoutes.Profile(activeFacet)` (`/me/profile` for a Student, `/practitioner/profile` for Teacher/Host) — the same facet-resolved destination the dock key (#6368) and the menu row (#6944) used, so it still agrees with the badge in the header. Icon: the `profile` glyph.
- **«Зворотній звʼязок»** → `/me/feedback` (`pages/me/feedback/spec.md`, #5404, TRC-UI-FEEDBACK-001). Icon: the `feedback` glyph. Renders for every authenticated user in every facet.
- Both are ordinary `.ws-tile` links: they navigate and close the sheet, take the **current** ring when the page under the sheet is theirs (`IsCurrent`, path match), and carry `data-track-click="workspace_tile_open"` with their own `data-track-click-tile` id (`profile` / `feedback`) so the #6275 baseline is not skewed — those two ids are new values of an existing event, not a new event.
- **Tile counts** therefore move by +2 for every facet: Student 3 → 5, Teacher 7 → 9, Host 12 → 14. Rows pack as before (`.ws-row` `flex-wrap`).
- **The dock stays exactly three keys** — Актуальне · Меню · Календар (`NavDockThreeKeysGuardTests`). Профіль is reached from the sheet, not from a fourth key.

**Owner answers, 2026-09-26 (quoted from #6368; the first two lines are superseded by #6944 above):**
- How is «Актуальне» reached after the landing? — «Да, так как сейчас»: as a tile in the sheet, as in the workspace grid; not a dock key. *(Superseded: a dock key, not a tile — #6944.)*
- Dock order — «Порядок такой»: **Календар · Меню · Профіль**. *(Superseded: Актуальне · Меню · Календар — #6944.)*
- Label/icon pair — «Да, меню»: «Меню» with a grid glyph at rest, «Закрити» with ✕ while the sheet is up.
- Contextual dock (§4a) — «Да, меню из обычного»: the sheet is reachable only from the nav-mode dock; a morphed dock (Закрити · Довідка · Зберегти) has no «Меню».
- #6107 current tile — «Да, при повторном открытии шторки»: when the sheet is reopened, the tile of the page underneath is marked as current.
- The Student upcoming widget (asked on #6368, 2026-09-27) — «В шторке толькл иконки», «Без ближайших занятий»: icons only, no upcoming classes.
- Form — «Для десктопа делать что-то на подобии дока, т.е плавающее окошко» and «В обеих случаях должно быть интуитивное закрытие или смахиванием или крестиком».

**Opening.** Only the dock's «Меню» key opens the sheet (`FlowDock` spec → *Modes*). It opens over the
page that is showing. The page stays mounted underneath, dimmed by a scrim, and nothing navigates.
While the sheet is up, the dock key is lit and reads «Закрити» with ✕.

**Form — one component, two layouts, decided by a CSS breakpoint (768px, `FlowMasterDetail`'s own),
never by `if (IsMobile)`:**
- **Narrow (<768px): a bottom sheet.** Flush to the viewport's left, right and bottom edges; `--paper`
  plane; `--r-xl` top corners; `1px --line-1` top edge. This is `FlowMasterDetail`'s sheet geometry, on
  the page's own tone rather than its `--paper-2`: the tiles wear the dock's translucent `--dock`, which
  reads as the dock only over `--paper`. On `--paper-2`/`--paper-1` the tiles all but vanished in the
  dark theme (measured at 390 and 1440px).
  A grab handle sits at the top centre. The sheet is sized to its content, up to the viewport height
  minus 48px, and scrolls inside itself beyond that (`overscroll-behavior: contain`, so a scroll never
  leaks to the page underneath). Its bottom padding reserves the pill's footprint, `--dock-h`, plus
  24px. It does not reserve `--dock-fade-h`: the dock hides its fade while the sheet is up, so there is
  no ramp to clear, and the full reserve left an empty ~150px band above the dock (measured at 390px).
- **Wide (≥768px): a floating window above the dock**, in the dock's own language: the `--paper`
  plane (for the tiles' sake, as above), `--r-xl` on all four corners, a `1px --line-1` edge and **no
  shadow** (TRC-UI-LIGHTNESS-001). The edge is there because a `--paper` window over the dimmed
  `--paper` page has no tone step to draw its boundary. It is centred
  over the dock, 16px above it, and exactly as wide as the grid (at most 8 columns) plus 24px padding
  each side. The scrim is lighter than on narrow; the window is small and the page stays readable
  around it.
- **Stacking.** The sheet sits **below** the dock's z-band, the same law as `FlowMasterDetail`'s sheet:
  the dock stays the topmost, visible and interactive layer, so its lit «Закрити» key is always
  reachable. The scrim sits below the sheet and covers the page, the top bar included.

**Closing — four ways, all to the same state:**
1. the dock's lit **«Закрити»** key;
2. a tap on the **scrim**;
3. **Escape**;
4. a **downward swipe** that starts while the sheet's own scroll is at the top (≥60px of travel,
   dominantly vertical). A swipe that starts mid-scroll is the sheet's own scroll, not a close.

There is **no ✕ on the sheet** (owner ruling 2026-09-27, #6392); this is now the contract for **every** sheet, stated once in component-canon §4d (#6831), and the swipe module is the shared `sheet-swipe.js`. It sat in the top-right corner and
repeated the lit dock key directly below it, which already reads «Закрити» with ✕. The owner's «или
смахиванием или крестиком» is met by that key and the swipe. The ✕'s 40px band above the grid went
with it: the grid now starts 16px below the grab handle (narrow), or 24px below the window's top edge,
the window's own side padding (wide).

**A tile navigates and closes the sheet.** Any other navigation closes it too (a Календар/Профіль key,
browser back), because `FlowDock` closes it on every location change. The sheet never outlives the
page it was opened over.

**Current tile (#6107's reopened-sheet half).** The tile whose destination is the page under the sheet
is **current**: `aria-current="page"`, a `1.5px --take` ring, and the icon and label in `--take`
(label weight 600). This is how the dock lights its own current key. It is deliberately **not** the
`--paper-1` press fill: "where I am" and "what my finger is on" must stay two different signals. Matching
is exact on path **and** query: `/me/feed` is «Актуальне» only with no `group`; `/me/feed?group=<id>`
is that cell's tile (a `view=` sub-view still counts as its parent cell). The Student's «Викладачі»
tile (#6696) leaves the app for `/practitioners`, which lives on `LandingLayout` and never sits under
this sheet, so it is never current. A page that no tile opens (the calendar, a profile) marks nothing.
The #6107 ruling below said no tile could ever be current, because the page unmounted before its
destination rendered. That reasoning belonged to the page and ends with it.

**Focus and keyboard.** The sheet is a `role="dialog"` with `aria-modal="true"` and the accessible name
«Меню». On open, focus moves to **the sheet itself** (`tabindex="-1"` on the dialog, no focus ring:
it is a container, not a control), so no tile is pre-focused and a screen reader announces «Меню».
Escape is heard from there. On close, focus returns to the dock's «Меню» key. Tab moves through the
tiles in visual order.

**Loading.** The sheet reads its tiles each time it opens, so counts are current. Until the read
returns it shows the grid's own footprint, empty: no skeleton flash for a read that is normally
instant, and no layout jump when the tiles arrive at the sheet's bottom edge.

**Not added:** a search field, a title or eyebrow on the sheet (the lit dock key already names it), a
close button on the sheet (#6392: the lit dock key is the ✕), any drag-to-resize or half-height detent (the sheet is either up or down), and the
Student upcoming widget (owner: icons only).

## Canon exception — scoped, and narrower than it first looked

**`component-canon.md` §0 (law 3) forbids a rectangular content box:** *"Lines and tone, not cards
(the default for everything)... never stacked rounded boxes/cards... If you reach for a box, stop."*
The approved design is **not** the violation the first iteration proposed, though — three rounds of
live feedback narrowed it to something already inside canon's own stated exception:

1. **First proposal**: filled/coloured iOS-style tiles — squarely the forbidden shape, would have
   needed a brand-new, unprecedented exception.
2. **Owner correction 1**: no boxes at all — bare/ringed icons, no fill. Explored three options
   (circular ring · neutral crest · bare glyph); owner picked a **squircle outline**, closer to §7's
   avatar-ring language (circular avatars already carry a thin `currentColor` ring) than to a card.
3. **Owner correction 2**: give the tiles the **same tone-fill** the nav-dock already uses
   (`--paper-1`/`--dock`). This is the version that ships.

**Why version 3 is not a new exception.** §0 already names one surface allowed a rounded `--paper-1`
fill: *"reserved for the dock / FlowPlate button-group and the Guide strip only; it is never a
content card."* A launcher grid **is** a button group — the same category the dock and `FlowPlate`
already occupy — so filling its tiles with that same tone is an **application** of the existing
named exception, not a second one invented for this page. The precedent for a scoped, *named*
exception at all (rather than a silent violation) remains §3's email-CTA fill — this page's
cross-reference in §0 should say "button-group fill, same as the dock" rather than "second
exception," since that is the more accurate claim.

**What stays a hard rule, unchanged by any of this:** tiles carry **no per-tile colour** — monochrome
icon (`--sumi-2` stroke) on the shared tone, no discipline-hue coding. §7's element-colour language
(wood/fire/water/earth/metal) is deliberately **not** extended to this surface; a 20+-tile host grid
in five hues would read as decoration, not information — the hues mean something specific
(discipline) elsewhere and would mean nothing here.

### Rest vs. interaction fill (#6107) — the `--paper-1` tone is feedback, not permanent chrome

Version 3 above shipped the `--paper-1` fill **unconditionally on every tile, at rest** — #6107
(reported on staging) found that this is exactly what reads as "selected"/"current" to an actual
user: with 4–19 tiles all
permanently in the one visual state this app uses elsewhere for an active
dock key (`FlowDock.razor.css` `.dk-key.is-on`) or a pressed control, a user cannot tell "a
destination" from "the destination I'm on" — there is no such thing on a launcher page (Workspace
unmounts the instant a tile navigates you away, so no tile is ever actually "current" while the grid
renders), but the visual language said otherwise. **Superseded for the sheet (#6368):** the sheet
opens over a live page, so a tile CAN now be current, and the owner asked for it («Да, при повторном
открытии шторки») — see *The launcher sheet* → *Current tile*. The rest/press split below is unchanged.

**Ratified split, owner ruling (Danylo, 2026-09-23, asked directly in the implementing agent session
per this task's own DoD first checkbox — quoted rather than inferred, since the only other record on
#6107/PR #6119 was the implementer's own screenshot post):**
- Asked: *"The Workspace grid fills every tile identically (--paper-1, dock/button-group tone) with
  no per-tile 'currently open' state. Which direction for #6107?"* — chrome-as-is (close
  working-as-intended) vs. **"Add a 'current' state"** (reserve a distinct visual for the tile
  matching the current route, quiet the uniform fill at rest). Owner picked the latter.
- The agent then found the route-matching half of that answer structurally impossible on this page
  (Workspace unmounts before any tile's destination renders, so no href can ever equal the page's own
  route) and asked a follow-up: *"Given that, what should the 'distinct visual for a genuinely
  current/pressed tile' mean here?"* — **"Press/interaction state"** (proper hover/focus-visible/
  active states, no route matching) vs. flagging it back as blocked. Owner picked the former.

**Split:**
- **Rest** — no fill. A thin `--line-1` inset ring (`box-shadow: inset 0 0 0 1px var(--line-1)`),
  closer to the **squircle-outline** option explored and shelved during version 2 above (§7's
  avatar-ring language) than to a filled box. This is not a new exception either: an outline carries
  no tone-fill at all, so §0's rounded-fill law has nothing to say about it.
- **Hover** (`@media (hover: hover)` only — no sticky hover on touch): ring darkens to `--sumi-3`.
- **Active (press) and focus-visible** — the `--paper-1` fill returns, exactly as it looked
  permanently before this change. This is the **same token, the same visual**, now scoped to real
  interaction feedback instead of resting state — matching how `FlowDock` itself uses `--key-press`
  only on `:active`/`.is-on`, never as a resting tile fill. Focus-visible keeps its existing `--take`
  outline ring on top of the fill, for parity with the fill a touch/mouse press already gets.

The button-group-fill exception (§0, version 3's own reasoning above) still explains *why* `--paper-1`
is the right tone for this surface's interaction feedback — it does not license a *permanent* fill,
which was this task's actual finding.

**Superseded for the sheet — the dock's fill and the dock's press (#6368, owner 2026-09-27: «кнопкам в
меню нужно дать заливку как у дока, ну и эффект нажатия желательно»).** The split above answered one
problem: a uniform fill could not be told apart from "the tile I am on". The sheet now has an explicit
current state (*The launcher sheet* → *Current tile*: a `--take` ring, icon and label), so that
problem is answered by a signal of its own and the resting fill no longer has to carry it. The tiles
now speak the dock's key language, the same button-group family §0 names:
- **Rest** — the dock's own plane, `--dock`, no ring.
- **Hover** (`@media (hover: hover)`) — the icon and label darken to `--sumi`, as a dock key's label
  does. No fill change.
- **Press** — the piano-key press: `--key-press` layered over the plane, and the icon **sinks 1.5px**
  (the dock's `.dk-key:active .dk-inner` translate) while the squircle stays put.
- **Focus-visible** — the press tone plus the `--take` outline.
- **Current** — the plane stays, and the `--take` ring, icon and label mark it. A pressed current tile
  shows both.

## Rows — the owner's sketch (#6264), no groups and no lines

**Owner ruling, 2026-09-25/26 (epic #6263, live correction on #6264: «Порядок и вид как на скрине» —
«Без груп и линий»).** The grid has **no section headers, no hairlines and no section counts** for
any facet. It is a set of **explicit rows** read top-down, with nothing between them but the row gap.
This supersedes *Grouping and count badges (#6138)* → *Sections* and *Header pairing* below for the
grid; the ring has no sections either since §6a-group was superseded (#7184).

The owner's Host sketch, top to bottom:

| Row | Host |
|---|---|
| 1 — the studio's day | Розклад (the `studio` cell, relabelled by #6269) · Викладачі · Клієнти · Бронювання |
| 2 — money and goods | Оплати · Абонементи · Оренда · Товари · Замовлення · Повідомлення |
| 3 — the consumer lenses | Актуальне · Сторінки · Навч. плани (no «Обране», 2026-09-30) |

**#6616 — «Навч. плани» closes the last row for Host and Teacher** (owner, 2026-09-29: «перенеси
учебные планы ... вниз, за "страницы"»). On the 8-column tier the Host flow had nine business tiles: an
eight-tile line and «Навч. плани» alone on the next, three lines in all. Named in the last row it leaves
the flow, which fits one line, and the launcher is two rows. «Повідомлення» stays in the money cluster
(owner: «может» — open; moving it down is one id in `HostGridOrder.Last`).

«Повідомлення» (#6266) is not in the sketch; the epic keeps it for Host, so it closes row 2. «Pro»
(non-Pro tenant only) closes row 2 as well.

**The same rule for the other facets** — work first, the consumer lenses last. The Teacher audit
(#6273, owner ruling 2026-09-26) took the studio-business cells off Teacher (#6299, below), and #6298
finalised the Teacher rows once #6293–#6296 had landed. The set below is the ruled one, no longer interim:

**#6295 — «Простори» left row 1 entirely, not just its position in it.** It is no longer a workspace tile at all: the retired cell folded into «Розклад»'s «Вільні» sub-view (`docs/ui/pages/me/feed/spec.md` → «Простори»), the same treatment «Заняття» got in #6269. Opening «Розклад» from this row reaches it exactly as before, one segment tap away rather than a separate tile.

| Row | Teacher | Student |
|---|---|---|
| 1 | Розклад · Бронювання · Учні · Студії (+ «Досягнення», unnamed — see below) | — |
| last | Актуальне · Сторінки · Навч. плани · Оплати (no «Обране», «Оплати» closes it, 2026-09-30) | Актуальне · Досліджуйте · Викладачі · Навчання (no «Обране», #6368; «Викладачі» replaces «Дисципліни», #6696) |

**#6298 — the Teacher rows, measured** (`FeedGroupPolicy.GridRowsFor` over the ids `Resolve` emits for
`[Student, Teacher]`; pinned by `FeedGroupPolicyTests`). `Resolve` depends on roles alone — the tenant only
decides which resolved cells *bind*, and for the Teacher facet the one that needs a tenant is «Досягнення»
(a Pro-tenant cell, `DefaultActiveFeedStore`). So the two account shapes differ by that one tile:

| Account shape | Tiles | Business flow (row 1) | Last row |
|---|---|---|---|
| (a) a teacher with no tenant | 8 grid tiles (9 ring cells) | Розклад · Бронювання · Учні · Студії (4) | Актуальне · Сторінки · Навч. плани · Оплати (4) |
| (b) a studio owner as Teacher, non-Pro | 8 | the same as (a) | the same as (a) |
| (b′) a studio owner as Teacher, Pro | 9 | (a) + «Досягнення» appended at the end (5) | the same as (a) |

«Досягнення» stays unnamed until #6274 replaces it with the plans-linked gamification; the
append-never-drop rule below keeps it reachable meanwhile.

**The ring's `GroupingThreshold` outcome (7): sectioned for both shapes.** `Resolve` arranges the
descriptors, so tenant-gated binding cannot move the outcome: the Teacher ring is 10 cells (9 without the
Pro cell), past the threshold either way, and `Arrange` sections it into `SectionMoney/People/Classes/
Community`. The grid stays flat regardless (*Rows* above draws no sections).

**2026-09-30 — no «Обране» tile for Teacher or Host either** (owner, on a phone screenshot: «у учителя в
мобильном представлении нужно оставить 2 ряда кнопок, думаю стоит скрывать из панели кнопку "избранное",
у хоста тоже убираем "избранное"»). Same treatment as the Student's (#6368 below): «Обране» stays a ring
cell, one swipe from «Актуальне», and `GridRowsFor` does not append it back. For the Teacher that alone
left five business tiles and three lenses — 4+1 then 3, three lines — so «Оплати» moves to the end of the
last row: eight tiles, two full lines of four, «Актуальне» still bottom-left. Host is unchanged otherwise.

**#6696 — «Викладачі» replaces «Дисципліни» for the Student** (owner, 2026-09-30: «можно сделать вместо
дисциплин, они итак есть в настройках»). A student who knows a teacher, or has just registered through a
teacher's link, had no stable way from the app to the public teachers' directory `/practitioners` — the
only edge was the teacher's name inside an open class. A fifth tile would wrap to 4 + 1 on a phone, the lone
tile #6368 removed for «Обране», so the tile takes «Дисципліни»' place instead and the row stays four,
one line at every width. «Дисципліни» loses nothing: it is the settings-ring tab
`/me/settings?active=disciplines` (Налаштування → Дисципліни), which is where a student changes it. The
tile is an **external** destination: `/practitioners` is a public page on `LandingLayout`, so the tile
navigates out of the shell like any other tile navigates, and is never marked current. The label is the
public directory's own name, «Викладачі», the same word the public header uses (`PublicHeader.Practitioners`),
so the two entrances to one page read alike; it is NOT the Host's «Викладачі» feed cell (`practitioners`,
the studio's own roster) — a different id (`public-practitioners`) and a different destination, and a
student never holds the Host's cell.

**#6368 — no «Обране» tile for the Student** (owner, 2026-09-27: «одинокая кнопка "избранное" никуда
не годится, можно ее просто убрать, у студента не так много фидов»). On a phone the #6351 sequence
below wrapped to 4 + 1, leaving «Обране» alone on a second line. The Student's sheet now carries four
tiles, **Актуальне · Досліджуйте · Дисципліни · Навчання** («Дисципліни» became «Викладачі» in #6696,
below), one line at every width, so «Актуальне»
sits in the thumb row next to the dock again. «Обране» stays a **ring cell** on «Актуальне»
(`StudentRankOrder` is unchanged), one swipe from where every Student lands. This is the one
place a feed cell is deliberately left out of the grid: `FeedGroupPolicy.GridOmitsFor` names it, so
the "never drop an unnamed cell" rule below does not append it back. The #6351 paragraph that follows
is the record of the five-tile sequence it replaced.

**#6351 — the Student tiles are ONE sequence** (owner ruling 2026-09-26). The Student grid is a
single row in the owner's order, **Актуальне · Досліджуйте · Дисципліни · Навчання · Обране**, filled
left to right. **The grid geometry does not change** (owner ruling 2026-09-26): the row wraps inside
itself on the normal grid, so a 4-column phone shows **4 + 1** (Обране alone on the second line), and
the 6- and 8-column widths show all five on one line. A one-line phone row was considered and rejected
by the owner: five tiles need 5·74 + 4·8 = 402px on the standard track, and making them fit would
have meant a Student-only narrower track, which changes the ratified *Layout*. One consequence is
stated rather than hidden: on a phone the second line holds only «Обране», so «Актуальне» sits
**top-left**, not bottom-left next to the dock as *Why the consumer row is last* below describes for
the other facets. The owner's order puts «Актуальне» first; the bottom-left promise holds for the
Student facet only from 600px, where the sequence is one line.

**#6299 — «Клієнти», «Абонементи», «Товари» and «Замовлення» are Host-only.** The owner ruled them
studio business, not a teacher's job (#6273). In production a Teacher facet only ever bound them for
a studio owner wearing the Teacher hat, because a tenant is provisioned together with the Host role.
For that owner they ran the same studio-wide query as their own Host facet. So no tile becomes
unreachable: each stays on the same account's Host grid, and a `?group=` link to one of them from the
Teacher facet switches to Host (`FeedPage.SwitchToFacetOwningAsync`). No alias is added, because
aliases are reserved for folds (component-canon §6a-subview). «Оплати» and «Бронювання» stay on
Teacher: the owner ruled them facet-oriented, and #6293/#6294 re-scope them to the teacher. #6294
shipped: Teacher «Бронювання» shows the bookings of the classes the teacher owns or leads, and binds
with no tenant (`docs/ui/pages/me/feed/spec.md` → «Бронювання»).

**Why the consumer row is last.** The block stays bottom-anchored (*Layout*), so the LAST row sits
next to the dock, under the thumb — «Актуальне» is bottom-left for every facet.

**The business cells are one flat, packed flow — not one `.ws-row` per semantic cluster, and not a
fixed row-count split either (#6490/#6518).** Rendering "the studio's day" and "money and goods" as
two independent `.ws-row` containers meant each wrapped *within itself* and never merged onto a
shared line, so a cluster shorter than the column count rendered its own under-filled line even at 6
or 8 columns where the width to continue packing was sitting right there — the literal "не
заповнювали всю можливу сітку" the owner reported (Slack, 2026-09-28). `FeedGroupPolicy.GridRowsFor`
emits exactly **two** flows: `Business` — every cluster concatenated, in the owner's own top-to-bottom
sequence, each cluster's own left-to-right member order untouched — and `Last`, the fixed consumer
row, unchanged. Both are still rendered as `.ws-row`, so the wrap mechanism (`--ws-cols`-bound
`.ws-grid` width, `.ws-row`'s own `flex-wrap: wrap`) is unchanged CSS, applied to one business
container instead of several. The gap between the business flow's own wrapped lines, and between it
and the fixed row, is the same 44px as before — nothing marks a boundary except a fresh left edge,
deliberately, per «без груп».

A same-day follow-up correction tried a fixed 3-row balanced split instead (PR #6514,
`GridOrder.BusinessRows`/`PackBalanced`) — but dividing a facet's tiles as evenly as possible across a
fixed row COUNT stops filling each row to the grid's actual column CAPACITY: Teacher's 6-tile business
set split `3+3` instead of `4+2`, and Host's 10-tile set split `3+3+4` instead of `4+4+2`. That is the
opposite of "заповненість сітки" — #6518 reverts to the flat, column-capacity-packed flow described
above. «Pro» stays retired as a ring/grid cell (*below*) — that half of PR #6514 was unrelated to row
math and is not reverted.

**Grouping survives as an ORDERING key, not a rendering boundary.** The two clusters are concatenated
rather than merged into a rank-order flow: this preserves the owner's own "work first, then money and
goods" sequencing exactly as before, it is only no longer guaranteed to start a fresh visual line —
column capacity decides line breaks now, not cluster membership.

**Superseded by #6490 below.** The resequencing this paragraph used to describe existed to compensate
for independent per-cluster wrapping; once the business portion is one flat packed flow, the pathology
it fixed — a shorter row rendering above a fuller one — is structurally impossible, and the algorithm
is deleted rather than adapted. Kept as the record of the defect it answered.

**A row a missing named id shrinks never sits above a fuller row that isn't the fixed last row**
(#6472 — owner report, Telegram: a facet with a feature-gated or not-yet-present cell showed a short
row above full ones, «нужно заполнять с левого нижнего угла и вверх»). A named id absent for a given
account — feature-gated, or the account has nothing to show yet — shrinks only its own row; nothing
here rebalances membership across rows. So before rendering, every row **except the fixed last row**
(the consumer lenses, always full — see *Why the consumer row is last* above) is resequenced by
ascending length: the shortest row surfaces topmost, farthest from the thumb, and no row below it is
ever shorter. Ties keep the template's own order (a stable sort). **Only the row order changes —
member ids never move between rows**, so each row's own left-to-right order (already the owner's
most-used-leftmost pick) is untouched. Source of truth: `FeedGroupPolicy.GridRowsFor`.

**A cell the grid order does not name** — «Досягнення» on Host and
Teacher (#6270/#6274) — is appended to the end of the second-to-last row, never dropped, so an
unfolded cell stays reachable. «Види абонементів» is no longer a cell: #6267 made it the «Види»
sub-view of «Абонементи», and #6955 then moved the catalogue to settings («Простір → Абонементи»). «Заняття» likewise:
#6269 made it the «Чернетки»/«Усі» sub-views of «Розклад». «Черга» likewise: #6268 made it the
«Черга» sub-view of «Бронювання», reached from that tile — the grid carries no waitlist tile at all
now, on Host or Teacher.

Source of truth: `FeedGroupPolicy.GridRowsFor(ids, roles)`; pinned by `LauncherSheetTests` from the
rendered DOM (not from the policy alone — a page that ignored the policy would pass a policy test;
`WorkspacePageTests` was this suite's name before #6368 retired the page in favour of the sheet).

### Business portion is column-packed, not row-templated (#6490); a fixed row-count split was tried and reverted (#6518)

**Owner report, Slack, 2026-09-28:** «у учителя на телефоне кнопки не заполняли всю возможную
сетку, из-за этого было 3 ряда, хотя спокойно помещалось 2 … для веба думаю хосту і вчителю
робимо кнопки в два ряди.» A template row hard-capped at 3-4 ids rendered as its own `.ws-row`
regardless of how many columns the current tier actually offered (4/6/8, *Layout* below), wasting
width whenever a template row was shorter than the tier's column count — on a phone whenever an id
shrank a row (#6472's case) or simply because a cluster was authored shorter than 4, and on 6/8-column
desktop tiers for every fully-populated cluster, since none of the owner's sketch clusters happen to be
a multiple of 6 or 8.

**The fix reuses the existing width mechanism, adds none.** `.ws-grid`'s width is already bound to
`--ws-cols` (4/6/8 by the same media queries as before) and `.ws-row` already wraps inside that width
— the bug was never a missing CSS capability, it was that the business ids were split across several
independent `.ws-row` containers that could not merge onto a shared line. `FeedGroupPolicy.GridRowsFor`
concatenates every business cluster into one ordered list and renders it as a single `.ws-row`; the
fixed last row (consumer lenses) keeps its own, separate `.ws-row`, untouched — merging it into the
business flow risks splitting it across two lines depending on remainder math, which would break "Актуальне
is bottom-left for every facet" below. No JS, no viewport interop: Blazor Server has no live knowledge
of the browser's width and needs none here — CSS media queries already decide the column count, and a
flat `flex-wrap` line is real column-capacity packing at whichever count applies.

**A same-day follow-up correction (PR #6514) replaced this with a fixed 3-row balanced split**
(`GridOrder.BusinessRows`/`PackBalanced`), after the owner reacted to that first fix's own screenshot
— a 10-tile Host business set still wrapped to 3 uneven lines at 4 columns (4 lines total once the
fixed last row is counted, not the "два/три ряди" asked for): «нет!! лучше убрать кнопку Pro и
разместить в три ряда». That version divided each facet's business tiles as evenly as possible across
exactly 3 rows regardless of viewport column count — Teacher's 6 tiles became `3+3` (not `4+2`), Host's
10 became `3+3+4` (not `4+4+2`). **#6518 reverts this:** dividing evenly across a fixed row COUNT is a
different goal from filling each row to the grid's actual column CAPACITY, and the owner's literal
description of the desired shape (Slack, 2026-09-28, this task) — 4 tiles per row, row count a natural
consequence of tile count (Student 1, Teacher 2, Host 3 at current counts) — matches column-capacity
packing, not a fixed row target. The flat, `.ws-row`-based packing above is restored; only the «Pro»
retirement from PR #6514 (*below*) is kept.

**Ruling (no live owner reachable at the time of #6490 — reasoned from the owner's own words and the
existing §0/#6189 divider-label precedent, flagged here as that task's own call, and unaffected by
#6518's revert of the row-count experiment): semantic grouping is preserved as an ORDERING convention,
dropped as a RENDERING rule.** The owner's own words name grid *fullness* as the goal, in the same
sentence as the two-row phone ask — a row *count*, not a cluster *boundary*. Nothing in the report
asks that "the studio's day" and "money and goods" stay visually separated, and #6264 never claimed
that either; it asked only that the ring's scrambled fan-out be replaced by an explicit, owner-authored
order. That order is exactly what survives: the clusters are concatenated in the owner's own
top-to-bottom sequence, each cluster's own left-to-right member order intact. What is dropped is only
the accidental consequence of the previous implementation — that a cluster started a fresh DOM row —
which was never itself a requirement.

**Ruling: #6472's shortest-row-topmost rule is SUPERSEDED, not simplified.** That rule compensated for
a structural defect: independent per-row wrapping let one row's own line render shorter than a
**different**, later row's line. A single greedy-packed flow makes this impossible by construction —
every line is exactly the column count except the trailing one, which can only ever be equal or
shorter, never can an earlier line be shorter than a later one. There is no "which row goes on top"
decision left to make, because there is only one business flow to pack. This is a stronger guarantee
than #6472 asked for, and costs less code: the ascending-length resequencing step is deleted, not
rewritten. One consequence is stated rather than hidden: the trailing (possibly partial) line now sits
CLOSEST to the thumb, next to the fixed row — not farthest, as #6472's placement did. This is not
treated as a regression: the fixed row itself has always rendered as a partial line (3 ids) immediately
next to the thumb at every column tier, with no report that this reads as broken — the same placement
the business flow's own trailing line now takes.

**Why Pro leaves the grid instead of shrinking to fit — kept from PR #6514, not reverted by #6518.**
The retired ring/grid cell (`FeedGroupPolicy.ProUpgradeId`/`FeedRole.ProUpgrade`, #3183) read as
clutter competing for a tile slot with real destinations. It moved to `FlowAccountMenu` as a plain nav
row under «Налаштування» (`docs/ui/components/FlowAccountMenu/spec.md` → its own #6490 entry) rather
than staying a grid/ring cell. This shrinks Host's business count by one (11 → 10, before whatever the
"unnamed cell" append adds) and does not affect Teacher (Pro was Host-only).

Source of truth: `FeedGroupPolicy.GridRowsFor` (§ ids concatenated per `GridOrderFor`, not resequenced).

## Grouping and count badges (#6138)

> **Superseded for the grid by *Rows* above (#6264):** the grid draws no sections, headers,
> hairlines or section counts. The rulings below are kept as the record of why they existed; the
> tile badges (*Badges*) still apply, the section-header sum does not.

Two asks from a live tester (2026-09-23 ~20:45): tiles should be structured/grouped with a counter
like the feed ring's, and should carry a fill like the dock's. The `flowos-ux-designer` agent's
findings were put to the owner directly (Danylo, 2026-09-24, this task's own implementing session,
via three structured questions) rather than resolved silently, because the fill ask directly
contradicted the #6107 ruling above, ratified the *same day* the tester's fill report landed (~34
minutes after PR #6119 merged) — plausibly the same tester reacting to that exact change. Owner
rulings:

- **#6107 stands.** No resting fill. If the grid reads as flat, the fix is real information to
  differ tiles by (sections, badges below) — not fill on every tile regardless of state, which is
  the exact problem #6107 was filed over.
- **Group now.** The "no group pauses" ruling (2026-09-08, below) is revisited: reuse
  `FeedGroupPolicy`'s own sectioning rather than inventing a page-local one.
- **Badge scope: reuse the ring's exact counted set**, not the mockup's older illustrative sketch
  (see *Badges* below).

### Sections

`FeedGroupPolicy.Arrange` already sections any role's cell set into `SectionMoney/People/Classes/
Community` once the count exceeds `GroupingThreshold` (7) — the ring does this today for Host and for Teacher (10 cells, 9 without the Pro-only «Досягнення»,
measured by `FeedGroupPolicyTests`); Student (4 cells) never crosses the threshold and is unaffected, one flat
run exactly as before. `IActiveFeedStore.GetGroupsAsync` already returns each `FeedGroup` with its
`SectionId` stamped (§6a-group, `ArrangeInSections`); `WorkspacePage.LoadAsync` previously dropped
this field on the way into `Tile` — the only change needed was carrying it through and rendering a
header where it changes.

A cell with no section (`SectionId` null — «Актуальне» always, everything below the threshold) draws
with no header, exactly as before; it is not artificially forced into a section of its own. Where a
lone unsectioned cell happens to sit immediately before a sectioned block in the underlying fan-out
order (e.g. «Актуальне» ahead of the Фінанси block on Host), it renders un-headered directly above that
block's own tiles rather than under a header of its own — this reads as belonging to neither group,
which is correct: it isn't in `SectionById` at all.

**Header placement is a consequence of `.ws-grid`'s `wrap-reverse` (#5387), not a new layout law.**
`wrap-reverse` puts the FIRST DOM line at the BOTTOM of the block and stacks later lines upward — so
a section's header, to draw ABOVE its own tiles, must sit AFTER them in DOM order, the opposite of a
normal top-down list. `.ws-section-hdr` forces its own line with `flex-basis: 100%`, same technique
the fixed-track tile sizing already uses elsewhere on this page. The wrapping `.ws-section` div is
`display: contents` (`role="group"`/`aria-label` for the section's own name, `role="presentation"`
for a null-section block) — it exists only to carry that ARIA grouping; its children are direct flex
items of `.ws-grid`, exactly like an ungrouped tile.

Labels are the same resx keys the ring's own section chips already localize with
(`FeedGroupPolicy.SectionLabelKey`: `Feed.SectionMoney/People/Classes/Community`) — no new copy.

**A header hugs its OWN tiles; it does not use the same gap that separates it from a different
group (#6164 follow-up).** `.ws-grid`'s `row-gap: 44px` is a single value applied uniformly between
every pair of adjacent flex lines, so the shipped grid gave the space below a header (to its own
tiles) and the space above it (from the *previous, unrelated* section's tiles) the identical 44px —
measured live, both gaps were exactly 44px regardless of which section, with no distinguishing UA
header/paragraph margin involved (`.ws-section-hdr` is a `<span>`, computed `margin: 0` on both
edges before this fix). A header separating equally from its own content and from a stranger's reads
as belonging to neither, which is the layout-level version of the readability complaint #6164 was
filed over.

**Reuses the Settings section-heading treatment (`SettingsShell.razor.css` `.ss-section`, #2908)
rather than inventing a page-local header style**: a quiet hairline (`border-top: 1px solid
--line-1`) above a small uppercase eyebrow (`font: 700 10px/1 var(--sans); letter-spacing: .06em;
color: --sumi-3`), instead of the previous plain 13px serif text with no rule. The hairline itself
*is* the "separates from a different group" signal, which is what lets the space below the header
shrink further than a text-only header could read as tight without looking cramped: `margin-bottom:
-38px` on `.ws-section-hdr` pulls its own tiles up to a **6px** hugging gap (matching `.ws-tile`'s
own 5px icon-to-label gap) rather than the wider 12px a first pass used, while the 44px
`row-gap` between ordinary tile rows — #5387's own measurement, confirmed not crowded — is
untouched. The visually topmost section (`.ws-grid > .ws-section:last-child` — DOM-*last* under
`wrap-reverse`, verified live: whichever section ends up DOM-last renders at the very top of the
grid with nothing above it) carries no hairline and no top padding, matching `.ss-section:first-
child`'s own rule that the first heading in a list needs no rule above it.

**Superseded by #6189 below.** The "44px stays untouched" and "6px hugging gap" claims in the
paragraph above were never verified against a render — they described what the `margin-bottom:
-38px` rule was *meant* to do, not what it measured as. #6189 found the actual numbers, found why
they drifted, and replaced this treatment; read *Header pairing and the topmost hairline (#6189)*
below for the current, live-verified rule.

### Header pairing and the topmost hairline (#6189)

A live owner screenshot (dark theme, Host facet) read the grouping above as "chaotic" for three
reasons, none of them a new pattern — all three are this same header treatment not doing what its
own comment above claimed:

1. **The eyebrow label didn't read as belonging to its own hairline.** `padding-top: 10px` sat the
   label *farther* from the line that is supposed to be its own divider than the shipped
   `margin-bottom: -38px` sat it from the tiles below — i.e. the label was numerically closer to a
   group it doesn't name than to the one it does, backwards for a divider-plus-caption pattern.
2. **The topmost section's missing hairline read as a defect, not a convention.** The
   `.ss-section:first-child` analogy this borrowed from Settings doesn't transfer: a Settings ring
   sits at the literal top of a scrollable list, so a first heading needs no rule above it because
   there is nothing to separate from. Workspace's topmost section sits under the page's own top bar
   instead, with no scrollable "list start" context to lean on — so the missing rule reads as "one
   of four groups is broken," which is exactly what the screenshot showed.
3. **The gap from a section's own last tile row up to the *next, different* section's header read
   as oversized.** This turned out to be a real, live-verified regression the shipping comment
   missed: the paragraph above claims the 44px `row-gap` between different sections is "untouched"
   by the header's `margin-bottom: -38px`. Measured live (mockup.html served locally, driven headless
   over CDP, `getBoundingClientRect` on every `.section-hdr`/tile line, Host facet, 11 section-header
   instances) that gap is **not** 44px — it renders at **61px** for an ordinary headed section and
   **72px** for the topmost, border-less one. `margin-bottom` beyond roughly −20px on a `flex-basis:
   100%` line leaks extra space into the gap on the *opposite* side of the line as well as the side
   it names — an emergent Chromium flex-wrap-reverse interaction, not anything either the original
   `#6164` fix or its own comment accounted for. This is also why the same live sweep found a
   **fourth**, undocumented defect: Host's fan-out order can end a *trailing unsectioned* tile (e.g.
   `pro`, which carries no `SectionId`) after the last real section, and because the topmost section
   used to render no hairline anyway, that stray tile floated at the very top of the grid with no
   divider above or below it at all — indistinguishable, before this fix, from "the topmost section's
   own tile." The ruling below removes the exception that was masking it, which resolves it as a side
   effect rather than needing its own carve-out.

**Ruling (no live owner reachable — reasoned from the measurements above and the existing §0/Settings
divider-label precedent, flagged here as this task's own call):**

- **Every section gets the identical hairline + eyebrow, including whichever one is topmost.** The
  `.ss-section:first-child`-style exception (`border-top: none; padding-top: 0` on
  `.ws-grid > .ws-section:last-child .ws-section-hdr`) is **removed**, not merely revised — per
  finding 2, the analogy that justified it does not hold on this page, and per the trailing-tile
  finding above, removing it also closes a floating-tile gap that had no dedicated fix of its own.
  A hairline sitting directly under the page's top bar is not a defect — a rule under a masthead is
  an ordinary pattern, not an orphaned one.
- **`.ws-section-hdr` gets three corrected values, verified live rather than assumed** (same
  methodology as above; tile labels cross-checked against `SECTION_OF` so "above"/"below" are
  identified by which section a line actually belongs to, not by DOM-order guesswork):
  - `padding-top: 10px → 4px` — fuses the eyebrow to its own hairline (fixes finding 1). Pure box
    padding, no interaction with the margin/row-gap mechanics below.
  - `margin-bottom: -38px → -16px` — the gap from the header down to its **own** tiles measures
    **28px** live (down from the old 44px baseline, still a clear hug, and inside the verified
    leak-free range: below roughly −20px combined with `margin-top`, this value stays linear and
    predictable — see the measurement note below).
  - `margin-top: 0 → -4px` (new) — the gap from a **different**, preceding section's tiles up to
    this header measures **45px** live: a correction of the broken 61/72px down towards (not fully
    to) the nominal 44px, because finding 3's own framing is that even the *intended* 44px reads as
    oversized once the thing that follows is a thin divider row rather than another tile row, not
    only that the actual 61/72px was a bug.
  - **Why both margins, not one bigger one:** `margin-bottom` alone, pushed far enough to hit a
    28px own-tiles gap from the 44px baseline, crosses the point (empirically, combined
    `|margin-top| + |margin-bottom|` past roughly 20–24px) where Chromium starts leaking extra space
    into the *other* side's gap instead of only the named one — the exact mechanism behind finding 3's
    61/72px. Splitting the reduction across both margins, in this ratio, stays inside the verified
    linear/leak-free zone; an implementer changing either value independently should re-measure both
    gaps live rather than assume the split still holds.
- **Net effect:** own-tiles gap (28px) stays clearly smaller than the different-section gap (45px),
  which is what makes a header read as belonging to the content below it rather than floating between
  two neighbours equally — finding 1's fix (tight `padding-top`) reinforces the same direction from
  the opposite end of the header.

`mockup.html`'s `.section-hdr` rule and its `:last-of-type` exception are updated to match (this task).

### Badges

**Since #6257 a count is UNREAD notifications, not a state total** — the rule, the counted set and the
read actions are one, in [`FlowFeedGroupBar`](../../components/FlowFeedGroupBar/spec.md) → *A count is
UNREAD*; this page reads the same `IActiveFeedStore.GetRingCountsAsync` map the ring does and adds no
rule of its own. `WorkspacePage` passes every tile's id; the map carries only cells that have a mapped
notification.

**A section header carries its section's sum (#6257).** The ring's section cell shows the sum of its
cells' counts (§6a-group); this page used to badge only the tile, so «Оплати» carried a number the
section «Фінанси» did not, while the ring showed it on both (#6257's report). The header now carries
the same sum, as a quiet numeral after the eyebrow (`--sumi-2`, 10px, the eyebrow's own font), not a
pill — the header is a label, not a target, and a second filled pill on the same number would draw
the eye twice to one fact.

**Visual is the mockup's own filled corner-pill sketch (`--sumi`/`--paper`), not the ring's bare/peek
numeral.** The ring's badge has two tones because a ring cell can be the *active* one (filled) or a
*peek* (bare, muted) — a distinction that answers "is this the feed I'm reading right now." A
Workspace tile has no equivalent state (the page unmounts before any tile's destination is ever
"current," same reasoning as *Rest vs. interaction fill* above), so there is nothing for a peek/active
split to carry here; the filled pill is simply the tile's one and only badge treatment. No per-tile
colour, matching the icon.

## Content — real destinations, not placeholders

Feed tiles are drawn from `FeedGroupPolicy`'s per-role rank order
(`src/Web/FlowOS.Web.UI/Feed/FeedGroupPolicy.cs`) — same source of truth the ring itself resolves from,
so the grid is a second projection of the same destination set, not a competing one.

| Role | Feed tiles (`FeedGroupPolicy`) | + role-specific extra | Total | Lines (packed, #6490/#6518) |
|---|---|---|---|---|
| Student | Актуальне · Досліджуй · Навчання (`StudentRankOrder` less «Обране», which stays a ring cell only, #6368) | **Викладачі** (`/practitioners`, the public directory, #6696; was «Дисципліни» → `/me/settings?active=disciplines`) | 4 | 1 line at every width (unaffected by #6490 — already one flat row, #6368) |
| Teacher | `TeacherRankOrder` (9 as of #6490's Pro removal — includes «Учні»/`NewStudentsId`, restored by #4953; «Простори» left the tile set entirely by #6295; «Запити»/`CollaborationRequestsId` and «Оренда приміщень»/`LeasedHallsId` merged into one «Студії»/`StudioRelationsId` entry by #6296; «Досягнення» is Pro-gated, so a non-Pro studio owner sees 8 — no `ProUpgradeId` on Teacher, so its count is unaffected by #6490's removal beyond the shared drift note below) | — | 9 | `ceil(business/cols) + 1` — 2 + 1 = 3 lines at 4 cols, fewer at 6/8 (business = 6/7 ids depending on Pro; verify live rather than trusting this arithmetic, #6490/#6518) |

| Host | `HostRankOrder` (15 as of #6490 — `ProUpgradeId` removed; the table's prior "19"/"16" both predate this change and each other, see #6136's own note above — verify live via `FeedGroupOrderTests`/`LauncherSheetTests` rather than trusting any historical count here) | — | 15 | `ceil(business/cols) + 1` — verify live rather than trusting this arithmetic (business = 9/12 depending on Pro; #6490/#6518) |


**#6136 — Дослиджуй/Навчання are removed from the Teacher and Host tile sets, owner ruling
2026-09-24.** Both cells were unconditionally present on every practitioner facet because
`FlowOSRoles.Student` is universal (#5246's "always also a student" placement) — a live tester read
this as student-only content leaking into the Host/Teacher grid. Owner ruling: learning happens in
the Student facet, and a Host/Teacher's own discovery needs are already served by dedicated pages
(«Викладачі», studio-scoped, #2543, for a host — the internal/code name is «Практики»,
`PractitionerDiscoveryFeedSource`; the on-screen label is «Викладачі», `Feed.GroupPractitioners`, see
PractitionerDetail/spec.md → "Relationship" for the naming note — the teacher/studio-side search pages for the rest), so
neither cell belongs on a Host/Teacher grid or ring. `FeedGroupPolicy.Resolve` now gates both ids on
the pure-Student facet only — see the `#6136` comment there. This reverses #5246's placement for
Host/Teacher without touching the Student facet, whose own «Навчання»/«Досліджуй» (`me/feed/spec.md`)
are unaffected.

**This table's prior counts (Teacher 17, Host 19) were already stale before #6136** — verified live
against `FeedGroupPolicy.Resolve` while making this change: both facets actually resolved **21**
cells each pre-#6136 (Teacher's rank-order array already had 21 entries; Host's count of 21 was the
one figure this table got right, and only by coincidence — `FanOut_DropsNoCell_AndAddsNone` pinned
it directly, while Teacher had no equivalent test to catch the drift). Removing Дослиджуй/Навчання
(2 cells) from each brings both to 19, which is what the row above now states — not 15/17, which
would have propagated the pre-existing error forward instead of fixing it.

**The extra tile is Student-only, and deliberately not a generic per-role filler.** The first
attempt at fixing Student's sparse 3-tile screen added 4 *universal* app tiles (Calendar/Profile/
Settings/Support) to every role. The owner rejected this on sight: Calendar and Profile are already
**dock keys**, so repeating them in the grid is the exact "same button twice on one screen" problem
being solved.

**#5335 implementation review found the second attempt made the same mistake for a different
reason.** The corrected fix as drafted here added four of the Student's "own existing pages"
(`Components/Pages/Student/{MyMembershipPage,MyBookingsPage,MyHistoryPage,
DisciplinesSettingsPage}.razor`), on the claim that they were real, shipped routes with no entry
point outside settings/profile. Three of the four are not: `MyMembershipPage`/`MyBookingsPage`/
`MyHistoryPage` are dead-end redirect stubs to `/me/profile` and `/me/feed` respectively, folded
there by #2903/#2912 — well before this spec was drafted. Wiring tiles to them would have reproduced
the exact duplicate-destination problem this section already rejected once, just via a stale
premise instead of a universal-filler one. Only the Дисципліни surface is a real, standalone,
currently-unsurfaced destination, so it is the Student's only extra tile — Student's grid is 4
tiles (1 row), not 7. Teacher and Host get nothing added: they were never sparse, and inventing
filler for them would reproduce the same mistake in the other direction.

**#5799 — the tile must land on the settings-ring tab, not the onboarding gate.** The tile pointed
at `/me/settings/disciplines` (`DisciplinesSettingsPage` — the first-run `DisciplineGate`: full-screen
chip picker + Закрити/Довідка/Зберегти dock). For an already-onboarded student that route still
renders the gate UI (only its *hard*-gate lock is conditional on onboarding — the screen itself is
not), which reads as being sent back through first-run onboarding and contradicts the #5728 dock rule
(dock only while the hard gate holds; here Закрити was enabled but the gate wasn't really holding).
The tile now points at `/me/settings?active=disciplines` — the same settings-ring Disciplines tab
`RoleBasedFeedAssistProvider.Routes.StudentDisciplines` already uses for this reason.

## Upcoming widget — Student only (#5605) — RETIRED by #6368

**Not in the sheet (owner, 2026-09-27: «В шторке толькл иконки», «Без ближайших занятий»).** The
widget lived on the `/me/workspace` page; when the page became a sheet, the owner chose icons only.
Its component code, its source (`WorkspaceUpcomingSource`) and its two strings
(`Workspace.UpcomingEyebrow`/`UpcomingEmpty`) were removed. The section below is the record of what
the page shipped, kept so a future request to bring upcoming classes back starts from the reasoning
already done (one row per teacher, no lit line, the no-disciplines guard).

Owner-reported on staging 2026-09-13: a Student's workspace is four tiles at the bottom of an
otherwise empty screen. The field above the grid now carries **what is coming up in the disciplines
this student chose** — the one question a student opening the app most plausibly has, and one the
grid cannot answer because every tile is a *door*, not content.

- **Who.** The Student facet only (`Facets.Active is null or Student`, the same test the Дисципліни
  extra uses). Teacher and Host are not sparse — their grids fill the field — and a
  discipline-filtered discovery list means nothing for a facet that has no student disciplines.
- **Where.** The **top** of the content field, above the bottom-anchored grid, at the **grid's own
  width** (320 / 476 / 648px) so the two blocks share one left edge. This is the space the
  bottom-anchoring already leaves free (*Layout* below: the per-facet difference moves to the top
  edge) — the widget occupies exactly that edge and nothing else moves. On a viewport too short for
  both, the grid's `margin-top: auto` resolves to 0 and the page scrolls top-down: widget, then grid.
- **Width floor (#6339).** The 320px (4-col) formula assumes a viewport with enough side padding to
  spare — true at the canon's own documented floor, 375px (`ux-foundation.md`'s device matrix,
  "hardest case, lower bound"), verified live via `/verify` at 320/375/390/1440, both themes: the
  eyebrow reads cleanly on one line at every one of those widths, contradicting the original report's
  "unreadable / overflows" framing at face value. What **does** reproduce, measured via a live DOM
  probe rather than a screenshot (a screenshot at exactly the clipping boundary can look fine by eye
  while the box is already past the edge): below ~342px viewport width the fixed-width block's right
  edge sits past the viewport edge, clipped invisibly by an ancestor's `overflow: hidden` — no
  scrollbar, no wrap, the content is simply gone. That viewport is narrower than this app's own
  documented floor, but the fix costs nothing at any supported width, so the formula is bounded rather
  than left to clip on a device narrower than assumed: `width: min(calc(...), 100%)` on both this
  widget and `.ws-grid` (the two share the formula, so both get the bound). Below the floor, this
  degrades to the block shrinking to the viewport and the eyebrow/labels wrapping onto an extra line —
  ordinary text reflow, not a redesign.
- **What.** **At most 3** upcoming classes in the next **14 days**, soonest first, and **at most one
  per teacher** (#6351, below). The source is the same query
  Discover-by-slot uses — `GetPublicOpenSlotsQuery` with the student's `DisciplinePreferences` as the
  HARD filter (page-canon §6c A, #2500), via `DiscoveryFeedSource`.
- **One row per teacher (#6351, owner ruling 2026-09-26).** Staging showed one teacher's weekly class
  as three identical rows on three different days: the same eyebrow, avatar, title and place, so the
  three rows read as one row printed three times. The widget now keeps only **each teacher's nearest
  matching class**, then applies the cap of 3. So one teacher is one row, and three rows are three
  teachers. The key is the slot's `InstructorActorId`. A slot with no named instructor has no teacher
  to repeat, so it is never merged with another slot. The dedupe runs **before** the cap, so a busy
  teacher cannot push a second teacher off the list. The window and the discipline filter are
  unchanged. Source: `WorkspaceUpcomingSource.NearestPerTeacher`.
- **No heading (#6351, owner ruling 2026-09-26).** The block has **no eyebrow and no heading**. The
  old eyebrow («Найближче за вашими дисциплінами», 13px serif in `--sumi-2`) was the only heading on
  the screen and was too small to read. The owner chose to remove it rather than enlarge it: each row
  already carries the class, the teacher, the time and the place, so a caption adds nothing a row does
  not already say. The string stays as the `<section>`'s `aria-label`, so a screen reader still hears
  what the block is. It is no longer drawn.
- **Row.** `FlowCard` — the live event row (component-canon §6), already used standalone outside the
  feed drum by `FlowCalendar`. Not `ProfileEventRow`: that row is **static by its own spec** («a
  record, not a next-move»), and an upcoming class is precisely a next-move. Tapping a row opens
  `/me/event/{slotId}`, the event detail deep-link.
- **No lit line under every row (#6351).** A standalone `FlowCard` with no `Depth` renders as the
  «зараз» focus (`fc-focus`), which draws a full-width 2px `--take` line with a glow. With every row at
  Depth 0, every row claimed to be «зараз», so three rows showed three identical bright rules. That is
  decoration, not information, and it breaks §0, where emphasis must mean something. The widget renders
  its rows `BeltManaged`, which emits no depth or focus class, so each row keeps only the quiet `--line`
  hairline every row carries. The row's `--fd-row` view-timeline is unresolved outside the feed belt,
  so the belt animation does not apply here (see the `FlowCard.razor.css` belt-path note). The one
  accent left is the hover and press line (`.fc-card--clickable:hover/:active::after`). It carries
  meaning, because it marks the row under the pointer or finger.
- **Guest marker.** The row is `FlowCard`, so it inherits `IEventFeedItem.IsGuestInstructor` from
  `DiscoveryFeedSource` — but per DEC-131 (#5740) the eyebrow's `" · гість"` append is suppressed
  when the slot's tenant equals the viewer's own operating tenant (`FlowClaimTypes.TenantIdSnakeCase`,
  already resolved into `TenantId? tenantId` on this page). A host viewing their own upcoming class
  must never read it as a guest class at a studio they run.
- **Empty.** When nothing matches — or the student has chosen **no** disciplines — one quiet line
  says so (it needs no heading above it, #6351): `Workspace.UpcomingEmpty` — «Ми в пошуку відповідних подій за обраними
  дисциплінами.» (owner's wording). The no-disciplines case must **not** reach the query: an empty
  filter there means *unfiltered* (it backs the followed cells too), which would show every class on
  the platform under a heading that promises the student's own.
- **Loading.** Nothing renders until the read returns — the grid is bottom-anchored, so content
  appearing at the top edge shifts nothing below it.
- **Error.** Degrades to the empty line and logs; a launcher must not fail because a preview did.
- **Not added:** a «see all» link (Досліджуй is now person-projected, #2519, so it is not "more of
  this list"; the tile is one row below), counts, a per-discipline split, and any Teacher/Host variant.
- **Future work, not this widget: learning plans and achievements.** Showing the student's plan
  progress or recent achievements on the workspace is planned for later (owner, 2026-09-26). It
  depends on #6305 (teacher-authored plans) and #6274 (gamification linked to plans), and is tracked
  as its own Feature, #6353. #6351 neither builds it nor reserves space for it.

## Layout

Revised by owner design review 2026-09-08 (#5387), iterated live as an Artifact preview — the same
process that produced the page originally. The numbers below were **measured on that preview**, not
computed; where a figure appears it is a rendered measurement at the stated viewport.

- **No page header.** There is no eyebrow and no `<h1>`. A home screen does not caption itself, and
  the dock key that names this surface is already lit while it is open (since #6368: «Меню», lit and
  reading «Закрити» while the sheet is up) — a title would be
  the surface's name printed twice on one screen, which is the same duplication this page's Content
  section already rejected once for tiles. Removing it also returns ~105px of vertical field, which is
  what makes the bottom-anchoring below fit on a phone at all.
- **Squircle tile: 54×54px at every width, permanently.** `border-radius: 22%`. Since #6368 it rests
  on the dock's plane (`--dock`) and presses like a dock key (`--key-press` + a 1.5px icon sink) — see
  *Rest vs. interaction fill* above, whose #6107 ring-only rest this replaced. Icon: 32px line glyph,
  `--sumi-2` stroke, 1.6px weight, no fill — monochrome, no per-discipline colour. **The tile never
  grows**: what changes with viewport is the number of columns, never the tile. Ratified 2026-09-08
  against the alternative of a one-time 54→72px desktop step.
- **Fixed 74px column track, not a stretched `1fr`.** Tile centred in the track; `column-gap: 8px`,
  `row-gap: 44px`. This is a correction, not a preference: the shipped grid used
  `grid-template-columns: repeat(4, 1fr)` with `gap: 14px 4px`, which *reads* as "columns nearly
  touching" but is not what renders — the tile is 54px centred in an ~86px column, so the real gap
  between tiles on a 390px screen is ≈36px horizontally against 14px vertically. A tile-with-label is
  a vertical object, so rows must breathe more than columns; the shipped grid had it inverted. With a
  fixed track the declared numbers are the ones you see.
- **Columns: 4 (<600px) · 6 (<1024px) · 8 (≥1024px), capped at 8.** Grid width is therefore
  `n·74 + (n−1)·8` → 320 / 476 / 648px, and past the cap the grid simply stops widening and keeps its
  side fields. Since #6490, the business portion packs to full column capacity at every tier, so a wide screen's line count for any facet is whatever `ceil(business/cols) + 1` comes to at that tier — verify live rather than citing a fixed number here, since it moves every time a cell is added, removed, or Pro-gated (the Content table above has already drifted from the live count at least twice). PR #6514 briefly replaced this with a fixed 3-row split (independent of viewport); #6518 reverted it back to column-capacity packing, since dividing tiles evenly across a fixed row count stops filling each row to what the tier's own column width allows. This resolves the
  "widening the grid on desktop is open follow-up" question the previous revision left open, and it
  does mean the desktop no longer holds the 4-per-row phone rhythm the original reference named —
  a deliberate trade, not an oversight.
- **In the sheet (#6368), the bottom anchoring holds by construction.** The sheet is sized to its
  content and sits on the dock edge, so the grid's last row is always next to the dock, whatever the
  facet. The page-era reasoning below (`margin-top: auto`, the short-viewport fallback) is kept as the
  record of why the rows are ordered as they are; in the sheet, a grid taller than the viewport scrolls
  inside the sheet instead of falling back.
- **The grid is anchored to the BOTTOM of the content field; its rows read top-down (#6264).** The
  block sits on the dock edge (`margin-top: auto`), and inside it the rows run top to bottom in the
  order *Rows* above gives, each a left-aligned wrap line of its own. Until #6264 the grid filled
  bottom-up (`flex-wrap: wrap-reverse`, #5387) so the FIRST tile landed bottom-left; with explicit rows
  the same reach is bought by putting the most-used row LAST, which also lets the page read top-down
  the way the owner's sketch does.
  - **What this buys, measured.** The bottom row — the one the thumb reaches — sits at an *identical*
    offset for a 4-tile facet and a 19-tile facet: **0px apart, against 467px when top-aligned**
    (390×852). The per-facet difference does not vanish; it moves to the **top** edge, which is the
    edge nobody reaches for. That is the whole argument for the change.
  - **Horizontal:** the grid is balanced as a block; rows fill left→right and the last partial row
    stays left. Rows are not centred — a centred orphan row reads as a mistake.
- **Short-viewport fallback is mandatory.** The offset resolves to `0` (top-aligned) when the block
  does not fit, exactly as `margin-top: auto` does. A plain bottom-pin would push the top of the grid
  above the viewport with no way to scroll back to it. Host's 19 tiles at 4 columns still do not fit a
  667px-tall phone and legitimately fall back — the longest grid loses the bottom-anchoring guarantee,
  and that is stated rather than hidden.
- **Label: up to 2 lines, ellipsis only past that.** `display: -webkit-box; -webkit-line-clamp: 2;
  -webkit-box-orient: vertical; overflow: hidden` — the **74px track** stays exactly as-is (it is
  load-bearing for `.ws-grid`'s column-count width formula and shared verbatim by the Student
  upcoming widget's own width formula; widening it is not viable — `column-gap` is only 8px, leaving
  ≈4px/side of slack, nowhere near enough to fit a two-word compound label). This corrects, rather
  than reuses, the previous single-line `AssistRow` rule (#5169): that rule was measured (#6164) to
  still truncate ordinary production copy — `Feed.GroupMembershipPlans` ("Види абонементів") renders
  as "Види абоне…" at the 74px/11px combination the single-line rule claimed had "bought back" the
  ellipsis. **#5169's row-height-stability concern does not transfer to this grid**: `AssistRow` is a
  fixed-height list row, where a taller line breaks the row law; `.ws-grid` is a wrap flow with no
  fixed row height (`row-gap: 44px` between wrap lines, not a row container with a set height,
  #5387), so a tile's second label line is simply absorbed — no other tile's position is affected.
  A natural word-break (space) is all this needs: every current label either fits one line or has a
  space to wrap on (`Feed.GroupMembershipPlans` → "Види" / "абонементів"); no production label is a
  single unbroken word wider than the track at this font, so the line-3 ellipsis is a documented
  fallback, not something any label hits today. `.ws-grid` additionally sets `align-items: flex-start`
  so a 2-line tile sharing a row with 1-line tiles does not stretch its neighbours' boxes (a plain
  `wrap` since #6264, so `flex-start` is top-flush again — the #6188 `flex-end` swap was a
  `wrap-reverse` artefact).
- No search, no toolbar — this is a scan-and-tap surface, not a filtered list.

## States

The sheet: `closed` · `open` (the dock key lit, «Закрити»/✕). It opens only from the nav-mode dock and
closes on the dock key, the scrim, Escape, a downward swipe from the top of its scroll, and any
navigation (*The launcher sheet* above).

The grid: `ready` only. `loading`/`empty`/`error` are open for it — an "empty" grid barely exists
(Student's 4-tile floor, three feed tiles + the Викладачі extra, is the minimum any facet resolves) but is not
yet designed. There is no upcoming widget in the sheet (#6368).

## Discrepancies / backlog

- **Business portion column-packed, per-cluster row-splitting retired (#6490, owner report
  2026-09-28); «Pro» retired as a ring/grid cell (kept); a fixed row-count split was tried and
  reverted (#6518, same-day follow-up).** See *Business portion is column-packed, not row-templated*
  above. Corrects the "не заповнювали всю можливу сітку" complaint: a template cluster shorter than
  the tier's column count no longer renders its own under-filled `.ws-row` — every business cluster
  concatenates into one flat, greedily-packed flow. A same-day PR (#6514) briefly replaced this with
  a fixed 3-row balanced split (`PackBalanced`) at the owner's own request, but dividing tiles evenly
  across a fixed row count stopped filling each row to the tier's actual column capacity (Teacher's
  6 tiles became `3+3` instead of `4+2`); #6518 reverted the row-count split back to column-capacity
  packing, per the owner's own literal description of the desired shape. The «Розблокувати Pro» tile
  (`FeedGroupPolicy.ProUpgradeId`, #3183) stays retired from the grid AND the ring, moved to
  `FlowAccountMenu` (`docs/ui/components/FlowAccountMenu/spec.md` → its own #6490 entry) — that half
  of #6514 is unaffected by #6518. Supersedes #6472's ascending-length resequencing (the pathology it
  fixed is now structurally impossible) and reframes semantic grouping as an ordering key rather than
  a rendering boundary, per this task's own ruling (no live owner reachable at #6490's original time).
- **Page → sheet, route removed (#6368, owner ruling 2026-09-26).** The dock's «Робочий простір» key
  became «Меню», which raises this grid as a sheet over any nav-mode page. `/me/workspace`,
  `WorkspacePage.razor` and `FacetRoutes.Workspace` are gone, and the home landing is «Актуальне»
  (`/me/feed`) again (page-canon §4, reversing #6318). What #5335 solved stays solved: the ring's
  paging limit is still answered by the grid, which is now one tap away from every surface instead
  of being a page. The sheet carries icons only: the Student upcoming widget was not carried over
  (owner, 2026-09-27) and its code was removed. The mockup shows the sheet over a page, both forms, and
  the current tile. The page history below keeps its own names and routes, because that is what those
  changes shipped.

- **Header pairing corrected, topmost-hairline exception removed (#6189).** See *Header pairing and
  the topmost hairline* above. Corrects two things #6138 shipped without live verification: the
  claim that a different-section gap stays at the nominal 44px `row-gap` (it measured 61/72px), and
  the `.ss-section:first-child`-style no-hairline exception on the topmost section (the Settings
  analogy it borrowed doesn't hold here, and removing it also closed an undocumented floating-tile
  gap on a trailing unsectioned cell). `component-canon.md`'s own divider/hairline language is
  untouched — this is a page-local pixel correction to an existing, already-cited pattern, not a new
  exception.
- **Grouped into sections + count badges (#6138).** See *Grouping and count badges* above. Reopened
  the 2026-09-08 "no group pauses" ruling (below) on a live tester ask; the #6107 fill ruling was
  re-affirmed, not reopened.
- **Tile fill scoped to interaction feedback, not resting state (#6107).** See *Rest vs. interaction
  fill* above.
- **Dock label renamed «Воркспейс» → «Робочий простір»** (owner, 2026-09-19, #5892): the anglicism was an
  unfinished part, not a choice. Canon, mockups, resx (`Nav.Workspace`, `Workspace.PageTitle`) and the guard
  tests changed together. The history bullets below keep the old name, because that is what #5335 shipped.
- **Wired (#5335).** `WorkspacePage.razor` implements `/me/workspace`; the dock's first key is now
  literally labelled "Воркспейс" and routes there (below resolves the nav-entry-point question this
  section used to leave open).
- **`docs/ui/pages/me/feed/mockup.html`'s illustrative dock updated** (this task) to show
  `Воркспейс · Календар · Профіль`, so the two mockups agree.
- **Icon set replaced (#5381).** 13 of 21 tile glyphs (`WorkspaceTileIcons.cs`) were weak or outright
  duplicated: `new-students` (Учні) had no glyph of its own and reused `clients`'s path verbatim since
  #4953, `practitioners` was near-identical to `clients`, `bookings` was a bare checkmark
  indistinguishable from any generic "done" state, `slots` (Записи) read as an apps/dashboard grid
  rather than time slots. Replaced with verbatim Lucide (lucide.dev, MIT) path data, re-stroked to this
  page's 1.6px convention — not hand-retraced. `mockup.html`'s `ICONS` updated to match; also fixed
  `EXTRA_IDS`/`FEED_IDS` there, which still listed the three dropped Абонемент/Мої записи/Моя історія
  extras and was missing `new-students` from the Teacher ring (both pre-existing staleness, unrelated
  to the icon swap, caught only because removing the orphaned icon defs would have broken the mockup).
  Iterated with the owner live via an Artifact preview before landing, matching this page's own
  original design process.
- **«Сповіщення» renamed to «Повідомлення», with a new glyph (#6266).** The cell shared both its word
  and its bell glyph with the header bell (`page-canon.md` §1), despite naming opposite things — this
  cell is the studio's OUTBOUND log, the header bell is INCOMING. Owner ruling 2026-09-25: rename the
  label and replace the glyph with `lucide: mail` (same #5381 verbatim-Lucide convention), so the two
  surfaces no longer read as the same thing twice. `mockup.html`'s `ICONS`/`LABEL` updated to match;
  the header bell itself (glyph and word) is untouched.
- **`page-canon.md` §1's dock law (line ~26) updated for the dock key only (#5335); the post-login/`/`
  redirect stays untouched.** The dock destination sentence now names Воркспейс as the dock's home
  key. `AccountRedirectTests` (guards `/` and post-login resolving to `/me/feed`) was deliberately
  **not** touched — replacing the actual landing route is the bigger, separately-scoped change this
  section originally flagged (mirroring #2230's own scope when it made the *opposite* change,
  calendar→feed), and #5335's acceptance criteria named only the dock key. **Resolved by #6318**
  (owner ruling 2026-09-26): the workspace is now the post-login, `/`, facet-switch and Host-activation
  landing (page-canon §4), and `AccountRedirectTests` asserts `/me/workspace`.
- **Layout revised (#5387).** Page header removed, grid bottom-anchored and filled bottom-up,
  columns 4/6/8 on a fixed 74px track. See *Layout* above for the reasoning and the measurements.
  Three things this task deliberately did **not** do at the time, two of which #6138 later revisited:
  - **No group pauses — REVISITED, now grouped (#6138).** Owner ruling 2026-09-08 held the grid as
    one undivided run "for now," recording *why* it was cheap to revisit rather than an unexamined
    default: a ratified grouping source already existed and was already in the page's hands —
    `FeedGroup.SectionId` arrives populated (the ring sections itself above 7 cells via
    `FeedGroupPolicy.ArrangeInSections`), with localized labels `Feed.SectionMoney / SectionPeople /
    SectionClasses / SectionCommunity`. A live tester ask (2026-09-23) was the trigger to revisit it;
    see *Grouping and count badges* above for what shipped. Note it is **four** sections, not the
    three a reader might guess from the tile order: `HostRankOrder` is frequency-ordered, and money
    and people interleave through it repeatedly.
  - **Tile growth rejected.** 54px is now permanent (see *Layout*), against a proposed one-time
    54→72px desktop step.
  - **Vertical centring rejected in favour of bottom-anchoring.** An optically-centred block was
    measured first: it put the grid's start 210px apart between the Student and Host facets, on the
    edge the eye lands on. Bottom-anchoring moves that difference to the top edge instead.
- **`mockup.html`'s `.note` paragraph was stale and is fixed here.** It still promised Student
  «Абонемент, Мої записи, Моя історія, Дисципліни» long after #5335 dropped the first three and
  `EXTRA_IDS` in the same file was reduced to `disciplines` alone. #5381 corrected the *data* in that
  file and left the *prose* beside it untouched — the same class of drift #5381 itself caught in
  `FEED_IDS`.
- **FIXED (#6264) — the grid inherited the RING's fan-out order (#5387).** The grid rendered
  `FeedGroupPolicy.Arrange`'s ring order (centre anchor, alternating fan-out), which a grid without a
  centre or a swipe can only scramble — measured at 390px, Student: `Досліджуй · Актуальне · Обране ·
  Дисципліни`. The grid now takes its own row order (*Rows* above); the ring is untouched.
- **Open questions for the owner:**
  - The consent sheet is bottom-anchored too, so on a first visit it now sits **on top of** the grid
    rather than below it as it did when the grid was top-aligned. It is transient (one dismissal, and
    it is gone for good), so nothing was changed for it here — but it is the one place this layout
    collides with an existing surface.
  - Does `FlowFeedAssist`'s empty-state catalog interact with this page at all, or is it purely a
    ring concern now that the ring is one tap away instead of the landing surface? Not addressed here.
  - **Host's 19-tile short-phone overflow (#5387) is now worse, not addressed by #6138.** Section
    headers (above) add vertical space to a grid that already didn't fit a 667px-tall phone even
    without them, so that facet falls back to top-aligned there (loses the bottom-anchoring guarantee)
    sooner than before. Fixing it means either fewer tiles, a smaller row gap, or a scrollable grid —
    all three are design decisions rather than defects, so none was taken here.
- Related: `../me/feed/spec.md` (the ring this now sits in front of), #2902/#2904 (ring fan-out),
  #2230 (feed-is-home — superseded as the landing by #6318 — the workspace is now the post-login home, see Discrepancies above), #5330 (epic),
  §0/§7 (`component-canon.md`).
