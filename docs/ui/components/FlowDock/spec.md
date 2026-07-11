# FlowDock — spec

| field | value |
|---|---|
| **Type** | `FlowDock` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowDock.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — contextual dock · §3 dock-plate keys |
| **Vocabulary** | Dock *(shell chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The floating bottom pill — the shell's single nav/action surface. A `FlowPlate` sibling in the ratified [FlowButton](../FlowButton/spec.md) key language (flat cells, boundary = panel boundary, panel-through press). Reads its mode from the injected `ShellDockState`, not parameters.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Locked` | `bool` | `false` | Hard-gate: keys non-navigable, dock dims + lock glyph (page-canon §5). |
| `LockedHint` | `string` | "Спочатку завершіть налаштування" | Tooltip on the lock. |

Mode & actions come from `ShellDockState` (injected): `ContextActive`, `Current` (`CloseLabel`/`CloseEnabled`/`OnClose`, `GuideLabel`/`OnGuide`, `SaveLabel`/`OnSave`), `GuideOpen`, `CanSave`. Subscribes to `Dock.Changed` + `Nav.LocationChanged` to re-render.

## Modes

1. **Default nav** — three fixed keys: **Стрічка** (`/me/feed`) · **Календар** (`/calendar`) · **Профіль** (`/practitioner/profile` for Teacher/Host, else `/me/profile`). Active key = `is-on` (lit). `aria-current="page"` on the active key.
2. **Contextual** (`ContextActive`, §4a) — the three keys are replaced by **Закрити · Guide · Зберегти**; **Зберегти = the lit key** (`dk-act--save`, disabled unless `CanSave`); Закрити disabled during a hard gate; Guide toggles the help panel (`is-on` when open).
3. **Locked** (`Locked && !ContextActive`) — dock dims, shows a lock glyph, keys non-navigable until the gate is satisfied. A contextual dock is never lock-dimmed (its Close key carries the gate).

## States

Per **key/cell**, ratified language: `hover` · `press` (content sinks 1–1.5px via the inner wrapper; separators static) · `active/is-on` (lit) · `disabled` · dock-level `locked` (dim + glyph). Piano-key press (`--key-press` tone).

## Accessibility

- `<nav aria-label>`; `aria-current="page"` on the active key; `aria-disabled` on the locked dock.
- Keys are links (nav mode) / buttons (contextual) — native semantics.

## Composition

- **Composes:** `FlowIcon` (feed/calendar/profile + close/guide/check glyphs).
- **Composed by:** the app shell (single instance). Sibling of `FlowPlate` (same key language).

## Discrepancies / backlog

- ~~**No visible separators between dock keys today** — align the dock to the plate (add static slits). Candidate under #1885.~~ **RESOLVED** — `FlowDock.razor.css:52-62` renders the tapering hairline slits between keys (canon-rot sweep #2460).
- Glyphs are inline `MarkupString` SVGs, not `FlowIcon` semantic names, for close/guide/check — consider routing through `FlowIcon`/`IIconRegistry` for consistency (§8).
