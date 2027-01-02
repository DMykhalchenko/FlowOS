# FlowButton — spec

| field | value |
|---|---|
| **Type** | `FlowButton` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowButton.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §3 — Buttons (NO fill) |
| **Vocabulary** | *(primitive)* |
| **Board** | `canvas/StatesLight.html`, `canvas/StatesDark.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | ratified — the reference interaction language for every keyed surface (FlowPlate / FlowDock) |

Native washi `<button>` (#839) — a plain button we fully own (no Radzen wrapper), so icon + label center directly. NO fill (canon §3).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Text` | `string` | `""` | Label. Empty ⇒ icon-only. |
| `Icon` | `string?` | `null` | `FlowIcon` name; renders leading icon. |
| `AriaExpanded` | `bool?` | `null` | `aria-expanded` of a button that opens a part of the page (#14115). |
| `Disabled` | `bool` | `false` | Disables the native button. |
| `ButtonType` | `ButtonType` | `Button` | `Button` / `Submit` / `Reset` → native `type`. |
| `Style` | `FlowButtonStyle` | `Primary` | `Primary` / `Secondary` / `Ghost` / `Destructive`. |
| `Size` | `FlowButtonSize` | `Medium` | `Small` / `Medium` (icon 15 / 16 px). |
| `Click` | `EventCallback<MouseEventArgs>` | — | Click handler. |
| `Class` | `string?` | `null` | Extra CSS appended to the computed class. |

`ChildContent` (#14115) — what stands inside instead of an icon and a label: a row that opens a surface, with a picture and two lines (`EventCreated` → «Картинка для сторіс»). Everything else uses `Text`.

## Variants

`flow-button` + one style + one size:

| Style | class | Size | class |
|---|---|---|---|
| Primary | `flow-button-primary` | Small | `flow-button-sm` |
| Secondary | `flow-button-secondary` | Medium | `flow-button-md` |
| Ghost | `flow-button-ghost` | | |
| Destructive | `flow-button-destructive` | | |

Content shapes: icon-only (`Text` empty, `Icon` set) · label-only · icon + label.

## Ratified interaction language (this session, smith)

The reference behaviour for **every keyed surface** — `FlowPlate` and `FlowDock` inherit it.

1. **Never a lone full-width button** (canon §4). A button never stands alone — especially not full-width on mobile. It is always: a **key grouped on a `FlowPlate`**, an action in the **contextual nav-dock** (`FlowDock`, §4a: Закрити · Guide · Зберегти swap in by context), or **one primary inline** with the rest deferred to a bottom-sheet. One primary (lit key) per surface; rest secondary/ghost.
2. **Flat, never convex.** No fill at rest, no raised/3D bump, no drop-shadow. The accent (confirm) key stands out by **take colour only** — **normal weight, no bold, no glow, no underline** (smith, this session — the green bold-text lit-key was rejected). Colour alone marks the primary.
3. **Key boundary = panel boundary.** A key **is a cell of the plate**: it fills its cell **edge-to-edge**, bounded by the **separators** and the plate's rounded outer edge (the plate clips — `overflow:hidden`). No per-key border, radius, or focus **outline**; no floating inner rectangle.
4. **Separators = vertical hairline slits** between cells (ratified variant A over diagonal), faded at the ends, and **static — they do not move on press**.
5. **Press/hover = the panel showing through.** The **whole cell** deepens in tone (a soft recess, `--key-through`), never a smaller rounded rectangle inside the key. **Content sinks 1–1.5px** (translate the content wrapper only, so separators stay put); the motion is a **weighted piano-key** press (spring settle), not an instant jump. Hover = a fainter version of the same cell-tone. `prefers-reduced-motion` → static tone, no travel.
6. **No focus outline** — keyboard focus reads as the same soft cell-tone, never a rectangle.

## States

`default` · `hover` (faint cell-tone) · `press` (full cell-recess + content sink) · `focus` (soft cell-tone) · `disabled` (dim, no interaction).

## Accessibility

- Native `<button>` with correct `type` (`button`/`submit`/`reset`) — keyboard + form semantics for free.
- Focus ring: inherit canon §1 / §9.
- ⚠ **Gap:** icon-only usage (`Text` empty) renders no accessible name — there is **no `AriaLabel` parameter**. Icon-only buttons are unlabelled to AT. → discrepancy below.

## Composition

- **Composes:** `FlowIcon` (when `Icon` set).
- **Composed by:** forms (`FlowForm`/`FlowField`), `FlowFeedAssist` (assist-buttons), `FlowDock`, `FlowCreatePanel`, and most surfaces — the base action primitive.

## Discrepancies / backlog

- **A11y:** add optional `AriaLabel` (or require `Text` as `aria-label` when visually icon-only) so icon-only buttons expose an accessible name. Candidate follow-up under #1882.
