# FlowMasterDetail — spec

> **Desktop panel look — D52-K2 (owner 05.11, boards `DeskKeyStyleActual`, `DeskKeyStyleMenu`; layer 4 of #9601).** From 768 px the detail panel is a **raised plate** in the key's own surface (`--key-face`, `--glyph-raise-sm`, radius 28, no glass, no outline) and its ✕ (`.fmd-close`) is a 36 px raised round key. This replaces the glass panel of D13-L5d for this component; the narrow sheet keeps `--sheet-grad`.

> **Owner 2026-10-22 (D46-N6): the feed column is not squeezed on the desktop.** With the rail on, from 1024 px, `.me-shell` is not a 720 px column centred in the window: it starts behind the rail with a 24 px gutter and runs to the right edge or to the side panel (measured 1440 px: `x = 132`, `width = 1284`; 1920 px: `1764` — the calendar's own box). Below that, and with the rail flag off, the 720 px column stays. The rule lives in one block of `MainLayout.razor.css`.

| field | value |
|---|---|
| **Type** | `FlowMasterDetail` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowMasterDetail.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §2 — layout law · TRC-SHELL-001 |
| **Vocabulary** | *(layout primitive)* |
| **Board** | `canvas/TabletSplit.html`, `canvas/TabletStudents.html`, `canvas/DeskActual.html`, `canvas/DeskChatTeacher.html`, `canvas/DeskStudents.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **ratified** (smith) — master=FlowFeed, VS-Code tone step |

The **layout law as a primitive** — narrow vs wide, decided by **CSS breakpoint only** (never a C# `IsMobile` branch, §9).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Master` | `RenderFragment` | — | The list column. |
| `Detail` | `RenderFragment?` | `null` | The detail pane. |
| `DetailOpen` | `bool` | `false` | Narrow: is the detail showing in place. |
| `Scrim` | `bool` | `false` | #9556 — the surface may open the detail as a SIDE SHEET over a full-width list (the calendar, by its container's width); with `Scrim` a backdrop is rendered and a tap on it dismisses the panel (`OnDismiss`). The page's css decides when it is drawn; elsewhere it is `display: none`. |
| `Sheet` | `bool` | `false` | Narrow behaviour: `false` → detail **replaces** the master (full swap, admin list→detail); `true` → detail is a **bottom-sheet** that pushes the master into a top band (feed item-open, #2004). Wide is master-detail either way. |

## Behaviour (§2)

- **Narrow → single column:** opening an item shows the **detail in its place** (`DetailOpen`), back returns to the list. Two narrow shapes: **replace** (default — detail swaps the master out) or **`Sheet`** — the detail rises as a **bottom-sheet that pushes the master into a faded top band** (never an overlay/scrim), the feed item-open drill-in (#2004, page-canon §82 "sheet pushes content"). **The faded top band is non-interactive** (`pointer-events:none`, #2703) — the mask fades it visually, but the sheet is the only tappable surface while it's open; rows still visible above the fade must not respond to taps.
- **The master is a `FlowFeed`** — the same perspective feed as everywhere («зараз» focus lit, rows scale + fade), just a bit wider in the master column. The **detail is the expanded feed-item** (§6: detail = same item expanded).
- **Wide → master-detail:** the feed master (the rest of the width) beside a **520 px detail** pane — with the desktop rail on, pinned 16 px from the top, right and bottom of the window (DeskActual, DeskBooked, DeskStudents, DeskCalMonthDetail; #8475), divided by a **quiet TONE STEP** (the detail sits on a `--paper-2` step from the master's `--paper`; §2 boundaries by tone — **not** a gradient bar or divider line).
- **The wide detail pane scrolls its own content** (`overflow-y:auto`, `min-height:0`) independently of the master — the shell clamps to viewport height when a detail is open, so a detail taller than the viewport (e.g. the client card with its private note + edit block) must scroll inside its own pane, not be clipped (#3300). The narrow sheet already owns its scroll; this is the wide counterpart.
- Breakpoint is CSS/container-query only.

## The panel's ✕ and its width on a tablet (#9556, owner 2026-11-05, boards `TabletSplit`, `TabletActualDetail`, `DeskActual`)

- **A dismissible panel carries its own ✕ in the head, from 768 px** (`Sheet` + `OnDismiss`): a tablet has no Esc, and a panel with no visible way out cannot be closed there (D52-K1). A phone closes the sheet by swipe, scrim or Esc and draws none. A detail that draws its own ✕ (`.as-close`, `.cs-close`, `.fss-close`, `.ldf-close`) hides this one.
- **The panel is 384 px with 12 px around it from 768 to 1365 px**, with and without the desktop rail; from 1366 px it is 520 px, 16 px from the edges (DeskActual). At 1180 px a 520 px panel left «Актуальне» ~500 px of list and the calendar ~560.

## Composition

- **Composed by:** admin list→detail pages (CRM, bookings), the calendar drill-in (wide), any list+detail surface.
- **Composes:** the caller's master + detail fragments.

## Nesting (#2467) — why every parent→child rule uses the child combinator

**This component must survive being nested inside itself.** §6b's nested create-menu is a *second-level* `FlowMasterDetail` living inside the feed's own — so its CSS may never reach past one instance into another.

It did. The parent→child rules were written as **descendant** selectors (`.fmd:not(.fmd-detail-open) .fmd-detail`), so a **closed outer** instance matched the **nested** instance's detail and set `display:none` on it: `CreateMenu` opened *invisibly* on wide — the DOM said open, the screen showed nothing (#2467). All five parent→child rules now use the **child combinator** (`>`), guarded by `FlowMasterDetailTests.ParentChildRules_UseTheChildCombinator_SoNestingSurvives`.

Worth recording *how* it was caught, because it is the argument for live verification: the unit tests were **green** (they assert markup, not layout), and the component test for the menu passed on both form-factors. Only the **live** check saw it — by measuring the opened pane's geometry (`width: 0`, `display: none`). A broken-but-open DOM screenshots exactly like a working one.

## Discrepancies / backlog

- **Overlaps `FlowAppView`** (toolbar + master + inspector = FlowMasterDetail + a toolbar row). Consolidate: `FlowAppView` = `FlowMasterDetail` + `Toolbar` slot. (#1885)
- ~~The "tonal fading separator" must be tone, not a hairline (§2). Verify. (#1885)~~ **Resolved (#2910):** the wide detail pane now sits on a `--paper-2` tone step (§Behaviour); the `::before` gradient hairline — the forbidden "divider line" — is removed. Boundary is by tone alone.

**Phone detail sheet height, D52-E13 (owner 17.11):** the sheet's top edge stands **96 px below the top of the screen** (`calc(env(safe-area-inset-top) + 96px)`), as every detail board draws it (`inset: 96px 0 0`) — not `top: 34%`. Content-fit sheets keep their boards' own heights.

**Phone detail sheet, D52-E9 (#8301).** Every detail sheet (`Sheet="true"`, under 768 px) has the family's grab handle (36 × 4, as `FlowSheet`'s) and a 20 px side gutter; the keys' foot pulls out by the same 20. The booked student's desktop panel draws no ✕ from 1024 px (it closes by Esc or a click outside); a tablet keeps its ✕. Components that render in this sheet and so change with the gutter and the handle: `EventDetail`, `ClassPlaceDetail`, `RecordPaymentSheet`, `AddStudentSheet`, `LeaderDetailFrame`, `LeaderRequestSheet`, `EventDetailPanel`, `PractitionerDetail`, `ClientDetail`, `BookingDetail`, and every other detail `FeedPage` and `CalendarPage` hand to `FlowMasterDetail`.

**Phone sheet: no scrollbar, no line above the key (#11389, board `Detail` and every phone sheet board, D52-X5).** Under 768 px the sheet's scroller (the sheet itself, or `.fmd-detail-body` when the keys stand in the sheet's own foot) draws no scrollbar — the boards' margins are 20 px either side — and the foot has no hairline: the key stands on a 72 px fade of the sheet's own ground (`--sheet-bottom`, the boards' `data-dock-fade`). The hairline above the foot is the wide pane's (`DeskDetail`, `TabletSplit`). Guard: `FlowMasterDetailPhoneSheetCssGuardTests`.
