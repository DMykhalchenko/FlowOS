# FlowThemeSwitch — spec

| field | value |
|---|---|
| **Type** | `FlowThemeSwitch` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowThemeSwitch.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §9 — light + dark, one law |
| **Vocabulary** | *(chrome control)* |
| **Board** | `canvas/Profile.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

Light ↔ dark toggle — a bare icon button showing the **target** state's glyph (moon when light, sun when dark). Backed by JS (`flowosTheme.get`/`set`), which flips the `[data-theme]` token set (§9); no reload.

## API

No parameters — self-contained. Reads/sets theme via `IJSRuntime` on first render.

## Behaviour

- Light active → **moon** glyph (tap = go dark); dark active → **sun** glyph (tap = go light). `currentColor`, thin line (matches `FlowIcon`).
- A press turns the theme that is on screen, read at the press: the system may have changed it since the glyph was drawn (#13842).
- `aria-label`/`title` state the action, in the page's language. No fill; press = tone (keyed-surface language where docked).

## Composition

- **Composed by:** top-bar chrome (Вигляд moved out of settings entirely per decision #2132 — `AppearanceSettingsBody` was the settings-surface composer and has since been deleted).

## Discrepancies / backlog

- ~~Glyphs are inline SVG, not `FlowIcon` semantic names — route through `FlowIcon` (`sun`/`moon`) for one source (§8). (#1884)~~ **RESOLVED (#1962)** — `FlowThemeSwitch.razor:10` renders `<FlowIcon Name=…>` (`sun`/`moon`); no inline SVG remains (canon-rot sweep #2460).
