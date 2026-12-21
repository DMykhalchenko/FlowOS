# FlowRail — spec

> **Key look — D52-K2 (owner 05.11, boards `DeskKeyStyleActual`, `DeskKeyStyleMenu`, `DeskKeyStyleShort` + `Dark`; layer 2 of #9601).** The rail has **no plate**: separate raised round keys (circle 46 px, `--key-face`, `--glyph-raise`, label 11/600, 12 px apart; the bell and the envelope are 40 px circles with the badge on the circle). The current key is pressed in (`--glyph-sunk`), icon and label `--take-ink`, label 700. Below 860 px of window height the same rail is tighter (header keys 36 px, 6 px between keys); below about 680 px the key group scrolls inside the rail while the wordmark and the header keys stay. The avatar (a raised 40 px round key, the way into the person's sheet) stands first under the wordmark, as drawn on DeskKeyStyleActual (this supersedes «no avatar in the rail» of D52-N12 for the key; the person stays also the right part of the «Меню» panel).

> **P0 «Оболочка» (owner 2026-10-21, answers 2026-10-22; D46-N5 / DEC-349; boards `NavRules`, `NavDesk`, `NavDeskItems`).** The desktop navigation: from 1024 px the left rail replaces the header and the resting bottom dock. Always on: the release flag `Release.Shell.DesktopRail` and the old desktop header were removed (#10828 layer 7b).

| field | value |
|---|---|
| **Type** | `FlowRail` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowRail.razor` (+ `.razor.css`), mounted by `MainLayout` |
| **Below 1024 px** | not drawn (CSS); the header (wordmark · bell · avatar) and the three-key dock stay. 768–1023 is the phone's frame. |
| **Shape** | a floating glass plate: 12 px from the edges, 84 wide, radius 24, `--header-glass` + `--header-glass-blur`, a 1 px `--glass-border`, `--glass-shadow` — tokens only, both themes (boards `DeskActual`, `DeskCalMonth`, `DeskCalWeek`) |

## Contents, top to bottom

1. The wordmark (to the calendar).
2. ~~The avatar → «Акаунт».~~ **No avatar in the rail (D52-N12, #8861):** the person is the right part of the «Меню» panel, and a desktop's `/me/account` lands on `/me/feed?menu=me` with that panel raised.
3. The bell → «Вхідні», its name carries the count («Вхідні, 3 нових»).
4. At the bottom: **Актуальне · Календар · up to four items of the person's «Меню» · Меню**. «Меню» is the lowest and is not a page: it raises the launcher sheet (lit, reading «Закрити», while it is up).

**Tab order** (`NavRules`): the rail first — wordmark → bell → sections — then the content; «Перейти до вмісту» skips it (D41).

## Which items a person sees — role → rail items → where it comes from

An item shows only to the person whose role opens that group (the same source the launcher reads: `IActiveFeedStore.GetGroupsAsync`), never more than four.

| Role | Items after «Календар» | Group (`?group=`) | Source |
|---|---|---|---|
| Space (host) | Огляд · Учні · Зали · Магазин | `studio` · `clients` · `host-leases` · `products` | `NavRules`: «для простору: Огляд, Учні, Зали, Магазин»; the owner, 2026-10-22: «верно» |
| Teacher (no space) | the first sections of the «Меню» blocks — «Огляд», «Учні» | by the same mapping, those the role opens: «Учні» is the teacher's own `new-students` group (the host's is `clients`; a person holding both sees one, the host's), «Огляд» has no group yet (below) — #8927 | owner 2026-10-22: «у преподавателя: Огляд, Учні» |
| Student | none — Актуальне · Календар · Меню only | — | owner 2026-10-22: the student's sections («Навчання», «Обране», «Мої викладачі») are items of «Меню» |

«Оплати», «Розклад» and «Абонементи» are **not** in the rail: they are the tabs of one space (`FlowFeedGroupBar`), reached through «Меню → Мої простори».

## Contextual dock on ≥ 1024

Only the **resting** dock is hidden. A contextual dock (a form's Save, a detail's keys) stays until that surface carries its actions inside its panel (21j §3). The screens that still have one are listed in the dock spec's guard; it can only shrink — the calendar and the class detail go first.

## Open

- **Teacher's rail items.** The mapping above is the space's; what the teacher's «Огляд» opens (their own overview) has no group of its own today — the rail shows only what the role's groups already open.
- **Staging checks not done:** dark theme, 768–1023.
