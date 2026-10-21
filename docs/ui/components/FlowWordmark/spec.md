# FlowWordmark — spec

| field | value |
|---|---|
| **Type** | `FlowWordmark` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowWordmark.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §9 (themes) · [`./brand/`](./brand/) |
| **Vocabulary** | *(brand primitive)* |
| **Board** | `canvas/Welcome.html`, `canvas/LandingPhoneHero.html`, `canvas/LandingHero.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | [`./brand/wordmark-mono.svg`](./brand/wordmark-mono.svg) |
| **Status** | spec-done |

The "flowOS" wordmark — inline SVG, canonical geometry from `wordmark-mono.svg`. Paths use `currentColor` → washi ink token (`--sumi` via `--logo-color`), so it flips with the `[data-theme]` toggle.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Size` | `FlowWordmarkSize` | `Nav` | `Nav` / `Header` / `Splash`. |
| `Class` | `string?` | `null` | Extra CSS (`flow-wordmark-{nav,header,splash}`). |

## Behaviour

- Single-colour ink mark (`currentColor`); no fill variants. Flips light/dark via token, not two assets.
- Sizes: `Nav` (top-bar), `Header` (page/section), `Splash` (cold-start seal — see [FlowLoadingScreen](../FlowLoadingScreen/spec.md)).
- `role="img"`, `aria-label="FlowOS"`, `focusable="false"`.

## Composition

- **Composed by:** the top-bar, `FlowLoadingScreen` (Splash), landing/auth headers.

## Discrepancies / backlog

- Geometry is a large inline path — keep it identical to `wordmark-mono.svg` (single source); guard against drift. (#1884)
