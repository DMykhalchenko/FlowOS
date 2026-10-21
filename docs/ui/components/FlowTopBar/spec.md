# FlowTopBar — spec (bug-fix pass, not a new component)

| field | value |
|---|---|
| **Type** | **Not a component** — the top-bar markup lives in `MainLayout.razor` + `MainLayout.razor.css`. There is no `FlowTopBar.razor` and there is not meant to be one. |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 (the OS shell — top-bar) |
| **Board** | `canvas/NavPhoneHost.html`, `canvas/NavPhoneStudent.html`, `canvas/NavDesk.html`, `canvas/NavDeskItems.html`, `canvas/NavRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **shipped** — #1973 merged and closed. Retained as the historical record of that fix; the **law** is page-canon §1, and this folder does not make the top-bar a component. Under the [canon-coverage rule](../../README.md#canon-coverage--which-components-get-their-own-spec) a layout surface is governed by page-canon §1, not by a component spec — resolved 2026-07-11 (#2442). |
| **Related** | #1970 (bug batch), #1973 (this fix), #1962 (separate: lang/theme icon-system unification, not in scope here) |

## Why this doc exists

Per team process (2026-07-03): visual fixes need spec+mockup before code, even bug fixes. This covers only the two **confirmed, canon-restoring** defects below — not a redesign. The former `15-calendar` top-bar reference illustration was **stale** relative to current `page-canon.md` §1 (it showed a role-switcher chevron and a centre context label, both since removed from canon — "Doc wins over mockup") and has since been **retired** (superseded by `../../pages/calendar/mockup.html`, ratified 2026-07-07); it was not a reliable current reference, hence a fresh minimal mockup here.

## Confirmed defects (this fix)

### 1. Header↔ring divider doubled

`MainLayout.razor.css` draws a fade-hairline via `.flow-header::after` (bottom edge of the header). On pages whose content starts with a `FlowRing`-based bar (`FlowFeedGroupBar` on Feed/Calendar, the settings category drum), that component's own top edge can read as a second line directly below it — no intentional single-hairline handoff between the two elements. Fix: confirm only one hairline renders at the header/ring seam (either the header's own `::after`, or the ring's — not both), consistent with the "system strip" description in canon §1 (a single top-bar, not a stacked pair of bars).

### 2. Action-cluster icons over-spaced on desktop (text labels always visible above 640px)

`MainLayout.razor.css` (`.flow-hact-lb { display: none }`) only hides the bell/gear/logout text labels **below** 640px — above that width all three show icon **and** text ("Сповіщення", "Налаштування", "Вийти"), which is wider/denser than the icon-only tray canon §1 already describes for this cluster. Confirmed against the settings-gear treatment (icon-only, no adjacent label — as carried into the ratified `../../pages/calendar/mockup.html`; the retired `15-calendar.html` `.gear` showed the same, even though it predated other since-changed parts of the top-bar). Fix: apply the existing icon-only treatment at all viewport widths, not just mobile — this is extending an already-decided pattern consistently, not introducing a new one.

### 3. Gap + non-canon panel between header and ring

Reported alongside #1 above; likely the same root cause (an unintended visual gap opens where the doubled/misaligned divider sits) rather than a separate defect — to be confirmed once #1 is fixed and re-screenshotted.

## Explicitly NOT in scope for this fix

- **Role label ("Учень") and language switcher ("UA") text** — page-canon §1 explicitly documents the role label as **left-side display text** ("flowOS · роль (display)"), separate from the right-side icon cluster covered above. Whether the language switcher's text-code display (`FlowLanguageSwitcher`, "OS-style: shows the active language, cycles on click") should also go icon-only is a real open design question, not a restoration of documented canon — raised with the team separately (#1962 already covers the lang/theme icon-*system* question; this fix does not touch either component).
- Any redesign of the icon set, spacing scale, or divider treatment beyond "restore single hairline + apply the existing icon-only rule at all widths."

## Mockup

`./mockup.html` — static HTML/CSS, washi tokens, shows the top-bar action cluster **before** (current: doubled-adjacent lines, text labels always visible) and **after** (single hairline, icon-only bell/gear/logout at every width) side by side. Desktop width only (the defect is desktop-specific; mobile already matches the "after" state).
