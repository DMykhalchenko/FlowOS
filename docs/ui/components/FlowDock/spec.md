# FlowDock — spec

> **#8935 (owner report 2026-10-28):** `?menu=me` is the AVATAR's request for the person's sheet, and it belongs to the avatar: the sheet shows the person alone only when it was ASKED for it by whoever opened it, never by reading the address afterwards. The «Меню» key — the dock's and the rail's — always shows the places; pressed while the avatar's sheet is up it takes the request off the address (`replace`, no history entry), which closes that sheet, and opens one sheet — not a second beside it. Closing a sheet takes the request off the address too, so a later opening is never asked for the person again.

> **D46 (DEC-349, owner 2026-10-13):** the phone and tablet dock is **three keys — Актуальне · Календар · Меню** (the four-key «Профіль» variant of DEC-203 is superseded); the avatar and «Вхідні» are in the header; on the desktop (≥ 1024) a rail `FlowRail` replaces the bottom dock behind a default-off flag.

> **Superseded in part by DEC-203 / DEC-207 (D13-N1, N2, A3, owner 2026-10-12):** the phone dock is **Актуальне · Календар · Меню · Профіль** — «Профіль» is added as a fourth key (extends #6944) and «Актуальне» stays the start screen with «Потребує дії» at its top (the key carries no counter, D14-H10); **«Меню» opens the Меню screen / panel, not a launcher sheet**; from 768px the dock is a vertical glass rail, bottom-up Меню · Календар · Актуальне · Профіль. The dock is above the sheets (DEC-202 D13-L1) and is glass (L4). The keys below describe the pre-D13 dock.
>
> **Owner 2026-10-21 — a contextual dock holds at most THREE keys** (boards `EventOwner`, `EventTeacher`, `RentRequest`, `HostingRequest`, `EditOverview`): more are pushed off the pill's edges and cannot be pressed. The limit is the code's, not the CSS's — `DockContext.MaxKeys`, enforced by `ShellDockState.Enter`/`EnterOver`: an exception in Development and in every test (so each test that opens a surface checks it), an error in the log elsewhere; keys are never cut silently. The pill is capped at `calc(100vw - 32px)` as a net only. A surface that cannot yet meet the limit names itself in `DockContext.OverLimitWaiver` («<surface> — #<task>»); `DockKeyLimitGuardTests` makes every waiver name its task and lets the list only shrink (today: `EventDetail`, whose keys are redone by the boards in #7960). The sheet's own «Назад» key is not needed: a sheet is closed by a swipe or a tap on the scrim (owner 2026-10-21).
>
> **No exemption, and the surplus goes behind «Ще» (owner 2026-10-21, 21:39 — «предел держит код, прокрутка дока не допускается»).** A first version let a surface name itself in an `OverLimitWaiver` and let the pill scroll sideways; EventDetail kept five keys and the guard stayed green (the guard was strict only in `Development`, and the component tests run in `Test`). Now `ShellDockState` throws on more than three keys everywhere except Staging and Production (where it logs), there is no waiver and the pill does not scroll (`DockKeyLimitGuardTests`). A surface whose state has more actions than three keys puts the rest on the card as rows — never behind a key: **«Ще» (`DockKeyLimit`, `DockMoreSheet`) existed only as a stopgap on the screens not yet redone by their boards and was removed by #8251** (owner 2026-10-21, 22:48; EventDetail, SlotDetail, ClientDetail, StudentDetail). `DockKeyLimitGuardTests.NothingHidesDockKeysBehindAMoreKey` keeps it from coming back under another name.

> **The app (#13874):** its shell draws the same dock with `WithMenu="false"`: «Актуальне» · «Календар» · «Дії» of the open screen. The app has no «Меню» screen yet, so the key is not there. The dock is not drawn while a sheet is open: in the app the keys are the sheet's own foot. The phone's «back» closes the open «Дії» / «Фільтр» column one step at a time (`OnColumn`, `StepBack`) and only then leaves the screen.

| field | value |
|---|---|
| **Type** | `FlowDock` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowDock.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — contextual dock · §3 dock-plate keys · [`../../page-canon.md`](../../page-canon.md) §1 — the shell fade + bottom-reserve law |
| **Vocabulary** | Dock *(shell chrome)* |
| **Board** | `canvas/DockFour.html`, `canvas/NavPhoneHost.html`, `canvas/NavRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

> **Key look — D52-K2 (owner 05.11, boards `KeyStyleActual`, `KeyStyleCalendar` + `Dark`; layer 1 of #9601).** The NAV dock (Актуальне · Календар · Меню) has **no plate**: three separate raised round keys (circle 56 px (`--key-size-dock`, D52-K4), the key's own surface `--key-face`, double shadow `--glyph-raise`, no outline, label 12/600 under it, 90 px cells, 10 px gap, no separators), standing on a soft gradient (`.dock-fade`, which ends in `--key-face`). The **current key is pressed in** — `--glyph-sunk` (inset), icon and label `--take-ink`, label 700; press shows the same inset on the circle and nothing on the cell. The contextual dock of D52-K1 (ActionRow) is unchanged. Tokens are `--key-face`, `--glyph-raise`, `--glyph-sunk` (the decision text says `--key-raise` / `--key-press`; those names are taken by the old dock plane, so the existing `--glyph-*` family of D52-K1 carries the shadows). The pill/slits text below describes the older look and applies to the contextual dock only.

The floating bottom pill — the shell's single nav/action surface. A `FlowPlate` sibling in the ratified [FlowButton](../FlowButton/spec.md) key language (flat cells, boundary = panel boundary, panel-through press). Reads its mode from the injected `ShellDockState`, not parameters.

## Phone: the screen's primary action (D52-K22, #13531 — built behind `Release.Shell.DockPrimaryAction`)

Boards `docs/ui/redesign/canvas/DockPrimary*`. The fourth slot holds the screen's primary action — the create action, or the consumer's main task («Знайти», «Залишити запит») — with its own glyph and one word; it replaces the «Дії» key and its column. One or two other actions are text buttons in the title's line; three or more sit behind «⋯». The slot stays empty where there is no action (D52-K5b geometry). 

With the flag on, below 1024 px:

- the fourth key is the first `DockPageAction` with `IsPrimary` (`Create`, or `Primary`); a tap runs it, there is no column; a create action is written in green;
- `CompactLabel` / `CompactIcon` give the word and glyph below 1024 px (`megaphone` «Запит», `compass` «Знайти»); an empty `CompactIcon` leaves the word alone;
- the other actions are drawn by `FlowHeadActions` in the screen's title line: one or two as text keys, three and more behind «⋯»; a disabled one stays in place, pale;
- on an empty «Актуальне» the second task «Залишити запит» is a key in the empty state;
- the filter is the chip row under the title (`FlowFilter`).

With the flag off the sections below describe the dock. From 1024 px nothing changes either way.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Locked` | `bool` | `false` | Hard-gate: keys non-navigable, dock dims + lock glyph (page-canon §5). |
| `LockedHint` | `string` | "Спочатку завершіть налаштування" | Accessible name of the lock glyph (`role="img"`), never a `title=` (#6289). Sighted users read the reason on the gate surface itself (page-canon §5). |

Mode & actions come from `ShellDockState` (injected): `ContextActive`, `Current` (`CloseLabel`/`CloseEnabled`/`OnClose`, `GuideLabel`/`OnGuide`, `SaveLabel`/`OnSave`), `GuideOpen`, `CanSave`. Subscribes to `Dock.Changed` + `Nav.LocationChanged` to re-render.

## Modes

1. **Default nav** — three fixed keys, in this order: **Актуальне** (`/me/feed`) · **Меню** · **Календар** (`/calendar`). Актуальне and Календар are links; the active one is `is-on` (lit) with `aria-current="page"`. **«Профіль» is not a dock key (epic #6941, owner 2026-10-04, #6944 — reverses #6368's order «Календар · Меню · Профіль»).** The profile lives in the header account menu ([`../FlowAccountMenu/spec.md`](../FlowAccountMenu/spec.md)), reachable for every facet, next to «Налаштування». **«Меню» is a button, not a link (#6368, owner ruling 2026-09-26).** It raises the **launcher sheet** ([`../../pages/workspace/spec.md`](../../pages/workspace/spec.md)) over whatever page is open and does not navigate. **«Актуальне» is a dock key again and no longer a tile in the sheet (#6944)** — it is the home landing (page-canon §5), so it is one tap from anywhere, not two.
   - **«Меню» is lit on every page opened from a launcher-sheet tile (D52-K17, owner 2026-11-12, #8305; board `FindHall`).** The lit key names where the person is: Актуальне on the «Актуальне» feed, Календар on the calendar, Меню on a launcher destination (e.g. `/me/feed?group=<other>`, `/practitioner/find-hall`, and the student's «Навчання» tiles `/me/teachers`, `/me/memberships`, `/me/payments`, `/me/plans`, `/me/requests`, `/me/settings/disciplines`, #13428), with `aria-current="page"`. It stays a button: a tap raises the sheet and does not navigate.
   - **Актуальне is lit only on the «Актуальне» group itself.** `/me/feed` with no `group`, or `group=actual`, lights it; `/me/feed?group=<other>` (a tile the sheet opened) does not — the sheet's tile is the current one there.
   - **Tapping Актуальне always opens the «Актуальне» feed (D52-R14, #8851).** The key links to the bare `/me/feed`, so a tap from `/me/feed?group=orders` drops the group and `FeedPage` returns to «Актуальне»; when it is already the open feed, the tap scrolls it to the top.
   - **Owner answers (2026-09-26, quoted on #6368):** order — «Порядок такой»: Календар · Меню · Профіль *(order superseded by #6944: Актуальне · Меню · Календар — «Профіль» moved to the account menu)*. Label/icon — «Да, меню»: «Меню» with a grid glyph at rest, «Закрити» with ✕ while the sheet is up. Contextual dock — «Да, меню из обычного»: only the nav-mode dock carries «Меню».
   - **Sheet up.** While the sheet is up, «Меню» is the lit key (`is-on`, `aria-expanded="true"`) and reads **«Закрити»** with the **✕** glyph. Pressing it closes the sheet. Only one key is lit at a time: while the sheet is up, the page key under it (Актуальне or Календар) is not lit. «Меню» is **never** lit as "the current page" — there is no page behind it.
   - **Where the sheet's state lives.** `FlowDock` owns the open/closed state. The dock is the single shell instance and the only thing that opens the sheet. Any navigation (a tile, an Актуальне/Календар key, a browser back) closes it, so no state outlives the page it was opened over.
   - **No sheet-close key (component-canon §4d, owner ruling 2026-10-02).** While ANY sheet other than the launcher is up (an `OptionPicker` list, the time grid, the map picker, a confirm sheet…), the dock is untouched and keeps the page's own keys; a sheet closes by swipe-down and a tap on the scrim (Escape too), never by a dock key. There is no sheet layer in `ShellDockState`. **«Меню» is the one exception (#6916): it is disabled while any such sheet is up** — the launcher would stack over a sheet that owns the scrim; the page keys (Актуальне, Календар) stay live, since navigating drops the sheet. A sheet body reserves `--dock-fade-h` (the fade stays visible over it), like every resting-content body (#3315). A drill-in detail sheet keeps its «Назад» key.
2. **Contextual** (`ContextActive`, §4a) — the three keys are replaced by **Закрити · Довідка · Зберегти** (so there is no «Меню» here: the sheet is reachable only from the nav-mode dock, #6368); **Зберегти = the lit key** (`dk-act--save`, disabled unless `CanSave`); Закрити disabled during a hard gate; Довідка toggles the help panel (`is-on` when open).
   - **`GuideLabel` is optional and its fallback is LOCALIZED, never a literal** (#3011). It used to be `?? "Guide"`, so every surface that did not pass a label rendered an English word beside two translated ones — including the onboarding gate, the first screen a new account sees, where the help panel is collapsed by default and that word was the only way in. A default nobody passes explicitly is what everyone sees, so a literal there is not a small omission: it is the app's behaviour. `StudioSettings.GuideHeading` had already settled the term as **«Довідка»**; the dock simply never used it. Pass `GuideLabel` only to say something *other* than «Довідка».
3. **Contextual, morphed keys** (`Current.Keys` is set, #2004) — the dock renders that list instead of the Close·Guide·Save triple, so a surface can carry arbitrary actions (an event detail's «Записатися»/«Скасувати», an editor's «Закрити · Довідка · Опублікувати»). One dock, keys by context; `CanSave`/`SaveLabel`/`GuideLabel` are ignored in this mode and each key carries its own state.
   - **`DockKey(Label, IconName, OnClick, Kind, Enabled, Title, Role)`.** `Role` (#7752) is a name the shell and `js/confirm-step.js` find the key by (`data-dock-role`; `DockRoles`: `back`, `confirm`, `confirm-opener`) — it is not a style: the focus returns to the key that opened a confirmation step even though the dock was rebuilt in between. `Kind` tones the key (`Primary` = the lit one, `Danger` = destructive). `Title` is a native tooltip added by #5122 for exactly one shape — a key that is **permanently** disabled, where the tooltip is the only thing saying why. A key greyed out mid-request explains itself by relabelling and needs none.
   - **A key's `OnClick` runs on FlowDock's event context, not the surface's.** So the surface does **not** re-render when its own key fires: it must call `StateHasChanged()` itself, or a mutation succeeds while nothing on screen moves (`CreateClientPage.razor`, `EventDetail.razor`, and #5122's content-hub editors all carry this note — the third one after re-learning it). For the same reason **`Enabled: !_busy` cannot prevent a double press**: the flag flips inside the async handler, after the surface's last render, so the key stays live for exactly as long as the work is in flight. Guard re-entry in the handler.
   - **A key is not a form submit.** Replacing a `type="submit"` button with a dock key drops `EditForm.OnValidSubmit` (validate through a held `EditContext` instead) and drops implicit submission (Enter in a field), which needs a submit button left inside the form.
   - **The event wizard's docks are this mode (#7317, D13-W3/W4).** No new mode: each step publishes its own `Current.Keys`. Create — step 1 «Скасувати · Чернетка · Далі»; steps 2–4 «Назад · Чернетка · Далі»; step 5 «Назад · Чернетка · Створити» («Надіслати студії» for a foreign-studio organiser, «Активувати Pro» in place of «Далі» on step 3 when the week's online quota is taken). Edit — the overview «Скасувати · Зберегти»; one step opened by «Змінити» «Назад · Зберегти». Which key is lit and which `DockRoles` a key carries is the implementation's call under the existing rules of this mode (the lit key is the forward action). The set is written once in the page spec (`pages/admin/schedule/new/spec.md` → *Docks*), not here.
4. **Locked** (`Locked && !ContextActive`) — dock dims, shows a lock glyph, keys non-navigable until the gate is satisfied; «Меню» is disabled too, so the sheet cannot be raised past a gate. A contextual dock is never lock-dimmed (its Close key carries the gate).

## States

Per **key/cell**, ratified language: `hover` · `press` (content sinks 1–1.5px via the inner wrapper; separators static) · `active/is-on` (lit) · `disabled` · dock-level `locked` (dim + glyph). Piano-key press (`--key-press` tone).

## Typing in «Пошук» (D52-K5c, #12999)

The phone page shrinks when the keyboard opens (`interactive-widget=resizes-content`), so while the filter's search field is open the component is in a typing state (`Typing`): the dock pill and its paper fade are not drawn, the column keeps only the search row, and that row is one bar above the keyboard — 16 px side margins, a 48 px field, the lit «Пошук» key at its right (a press closes the field; Esc and a tap above do too), the value stays applied. No blur of the page; a 96 px fade under the bar. Boards `DockActionsSearchKeyboard` and `...Dark`. Not built: the «N з M» counter the board draws inside the field — the filter model carries no result count.

## Fade & bottom reserve (#3315)

The dock ships with `.dock-fade` — a fixed paper-tone gradient behind it (no blur, no pointer events) that rolls scrolled content off underneath the pill and fills the strips beside it. Its geometry is **one source**, shared with every scroll body on the page:

| token | is | used by |
|---|---|---|
| `--dock-h` | the pill's own footprint (`.dock-wrap`: pill + its floor) | the fade's opaque part; the feed's reserve |
| `--dock-fade-ramp` | the roll-off band above the pill (72px) | the fade's gradient |
| `--dock-fade-h` | `--dock-h + --dock-fade-ramp` — everything the shell paints over the bottom | the fade's height; every resting-content reserve |

The fade is **fully opaque from the top of the pill down**, so the only band that tints content is the ramp.

**A key grows sideways, never downwards (#3332).** `--dock-h` is a published constant that other surfaces reserve against, so the pill's height cannot be an emergent property of its labels — yet `.dk-key`/`.dk-act` declared a fixed `width: 80px`, and «Скасувати заняття» simply wrapped inside it: the contextual dock rendered **80.7px** against the nav dock's **66.8px**, so the pill visibly changed height the moment a feed item opened, and `--dock-h` had been calibrated to the *wrapped* height — leaving the persistent nav dock under-filling its own reserve by 14px. A key is therefore **`min-width: 80px`** with a **`white-space: nowrap`** label: a long label widens its key and the `width: max-content` pill with it, and the height stays `--dock-h` whatever any present or future label says. This is what the canon mockups always drew (`.navdock .k { min-width: 74px }` inside a `width: max-content` pill); the fixed `width` was the divergence.

- **A body that holds content at REST reserves `--dock-fade-h`** (`.flow-content`, `.flow-create-body`, `.flow-app-master`, `.cd-shell`, `.pf`, the settings `.ss-body`, the `FlowMasterDetail` sheet, the disciplines gate). Its last row then comes to rest above the fade at full tone — a field or an action key at the end of a form is not something to dissolve.
- **The feed reserves `--dock-h` only** — its rows are meant to recede under the dock, and the ramp is what that roll-off *is*. This half is not an omission; retiring it would retire the fade's purpose.

A reserve sized against the **pill** instead of the **fade** is the defect this replaced: 96-120px under a 300px fade that reached 219px above the dock left the last control of every form under 55-80% page tone, and #2404's 180px — chosen the same way — cleared the dock's hit area while still sitting at ~41% tone. Guarded by `DockBottomReserveGuardTests` (both halves, including the feed's exemption).

## Accessibility

- `<nav aria-label>`; `aria-current="page"` on the active key; `aria-disabled` on the locked dock.
- Keys are links (nav mode) / buttons (contextual) — native semantics. «Меню» is the one button in nav mode: `aria-expanded` + `aria-controls` point at the sheet, and its accessible name follows its visible label («Меню» / «Закрити»).

## Composition

- **Composes:** `FlowIcon` (feed/calendar/dashboard + close/guide/check glyphs); `LauncherSheet` (the «Меню» sheet, #6368).
- **Composed by:** the app shell (single instance). Sibling of `FlowPlate` (same key language).

## Discrepancies / backlog

- ~~**No visible separators between dock keys today** — align the dock to the plate (add static slits). Candidate under #1885.~~ **RESOLVED** — `FlowDock.razor.css:52-62` renders the tapering hairline slits between keys (canon-rot sweep #2460).
- Glyphs are inline `MarkupString` SVGs, not `FlowIcon` semantic names, for close/guide/check — consider routing through `FlowIcon` for consistency (§8).
