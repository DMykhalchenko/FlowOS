# FlowDock — spec

| field | value |
|---|---|
| **Type** | `FlowDock` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowDock.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — contextual dock · §3 dock-plate keys · [`../../page-canon.md`](../../page-canon.md) §1 — the shell fade + bottom-reserve law |
| **Vocabulary** | Dock *(shell chrome)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The floating bottom pill — the shell's single nav/action surface. A `FlowPlate` sibling in the ratified [FlowButton](../FlowButton/spec.md) key language (flat cells, boundary = panel boundary, panel-through press). Reads its mode from the injected `ShellDockState`, not parameters.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Locked` | `bool` | `false` | Hard-gate: keys non-navigable, dock dims + lock glyph (page-canon §5). |
| `LockedHint` | `string` | "Спочатку завершіть налаштування" | Accessible name of the lock glyph (`role="img"`), never a `title=` (#6289). Sighted users read the reason on the gate surface itself (page-canon §5). |

Mode & actions come from `ShellDockState` (injected): `ContextActive`, `Current` (`CloseLabel`/`CloseEnabled`/`OnClose`, `GuideLabel`/`OnGuide`, `SaveLabel`/`OnSave`), `GuideOpen`, `CanSave`. Subscribes to `Dock.Changed` + `Nav.LocationChanged` to re-render.

## Modes

1. **Default nav** — three fixed keys: **Робочий простір** (`/me/workspace`) · **Календар** (`/calendar`) · **Профіль** (`/practitioner/profile` for Teacher/Host, else `/me/profile`). Active key = `is-on` (lit). `aria-current="page"` on the active key. **Робочий простір replaces Стрічка as the home key** (#5335, [`../../pages/workspace/spec.md`](../../pages/workspace/spec.md)) — «Актуальне» is now an ordinary tile inside the Workspace launcher grid, not a dock destination; the post-sign-in landing route itself (`/me/feed`) is unchanged (page-canon §1, out of this task's scope).
2. **Contextual** (`ContextActive`, §4a) — the three keys are replaced by **Закрити · Довідка · Зберегти**; **Зберегти = the lit key** (`dk-act--save`, disabled unless `CanSave`); Закрити disabled during a hard gate; Довідка toggles the help panel (`is-on` when open).
   - **`GuideLabel` is optional and its fallback is LOCALIZED, never a literal** (#3011). It used to be `?? "Guide"`, so every surface that did not pass a label rendered an English word beside two translated ones — including the onboarding gate, the first screen a new account sees, where the help panel is collapsed by default and that word was the only way in. A default nobody passes explicitly is what everyone sees, so a literal there is not a small omission: it is the app's behaviour. `StudioSettings.GuideHeading` had already settled the term as **«Довідка»**; the dock simply never used it. Pass `GuideLabel` only to say something *other* than «Довідка».
3. **Contextual, morphed keys** (`Current.Keys` is set, #2004) — the dock renders that list instead of the Close·Guide·Save triple, so a surface can carry arbitrary actions (an event detail's «Записатися»/«Скасувати», an editor's «Закрити · Довідка · Опублікувати»). One dock, keys by context; `CanSave`/`SaveLabel`/`GuideLabel` are ignored in this mode and each key carries its own state.
   - **`DockKey(Label, IconName, OnClick, Kind, Enabled, Title)`.** `Kind` tones the key (`Primary` = the lit one, `Danger` = destructive). `Title` is a native tooltip added by #5122 for exactly one shape — a key that is **permanently** disabled, where the tooltip is the only thing saying why. A key greyed out mid-request explains itself by relabelling and needs none.
   - **A key's `OnClick` runs on FlowDock's event context, not the surface's.** So the surface does **not** re-render when its own key fires: it must call `StateHasChanged()` itself, or a mutation succeeds while nothing on screen moves (`CreateClientPage.razor`, `EventDetail.razor`, and #5122's content-hub editors all carry this note — the third one after re-learning it). For the same reason **`Enabled: !_busy` cannot prevent a double press**: the flag flips inside the async handler, after the surface's last render, so the key stays live for exactly as long as the work is in flight. Guard re-entry in the handler.
   - **A key is not a form submit.** Replacing a `type="submit"` button with a dock key drops `EditForm.OnValidSubmit` (validate through a held `EditContext` instead) and drops implicit submission (Enter in a field), which needs a submit button left inside the form.
4. **Locked** (`Locked && !ContextActive`) — dock dims, shows a lock glyph, keys non-navigable until the gate is satisfied. A contextual dock is never lock-dimmed (its Close key carries the gate).

## States

Per **key/cell**, ratified language: `hover` · `press` (content sinks 1–1.5px via the inner wrapper; separators static) · `active/is-on` (lit) · `disabled` · dock-level `locked` (dim + glyph). Piano-key press (`--key-press` tone).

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
- Keys are links (nav mode) / buttons (contextual) — native semantics.

## Composition

- **Composes:** `FlowIcon` (feed/calendar/profile + close/guide/check glyphs).
- **Composed by:** the app shell (single instance). Sibling of `FlowPlate` (same key language).

## Discrepancies / backlog

- ~~**No visible separators between dock keys today** — align the dock to the plate (add static slits). Candidate under #1885.~~ **RESOLVED** — `FlowDock.razor.css:52-62` renders the tapering hairline slits between keys (canon-rot sweep #2460).
- Glyphs are inline `MarkupString` SVGs, not `FlowIcon` semantic names, for close/guide/check — consider routing through `FlowIcon`/`IIconRegistry` for consistency (§8).
