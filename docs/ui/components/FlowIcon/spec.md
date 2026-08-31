# FlowIcon — spec

| field | value |
|---|---|
| **Type** | `FlowIcon` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowIcon.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §8 — Icons · TRC-ICON-SYSTEM-001 / TRC-ICON-ADAPTER-001 |
| **Vocabulary** | *(icon primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Washi icon system — thin **mono-line** icons, round caps/joins, `stroke: currentColor`, `viewBox 24×24` (2px padding, live 20×20). Requested by **semantic name** via the **Solar adapter** (`IIconRegistry`, embedded JSON, inline SVG, offline-safe) — never a Solar glyph name at the call site.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Name` | `string` | — | **EditorRequired.** Semantic name (`feed`, `calendar`, `profile`, `class`, `payment`, `students`, `bell`, `search`, `settings`, …). |
| `Size` | `int` | `20` | Px. Optical tier: **sm ≤18** (minimal) · **md 19–27** (moderate) · **lg ≥28** (full detail). |
| `Decorative` | `bool` | `false` | When `false` the SVG is self-labelled (`role="img" aria-label="{Name}"`) — the default, correct for a standalone icon. Set `true` when the icon only decorates an **already-labelled** parent (an icon-button with its own `aria-label`); it then renders `aria-hidden="true"` and drops `role`/`aria-label`, so a screen reader announces the parent once instead of the parent **and** the icon (#2790). |

## Behaviour (§8)

- **A11y:** a `FlowIcon` labels itself by `Name` by default. Inside a labelled control the icon is redundant to that label and must be `Decorative="true"` — otherwise the control double-announces (its `aria-label` **and** the icon's). Standalone icons stay self-labelled (default).

- Stroke-width context-driven; one accent fill permitted, otherwise no fills. `currentColor` — inherits state colour; optional take-glow only when the icon **is** the accent (never colour-as-meaning alone).
- **The `role-*` set is the one exception to "stroked, not filled" (#4798).** Those three are the owner's own drawings traced as outlines, so they are `fill: currentColor` and the svg's `stroke-width` does not reach them; they carry their own fit transform and their own tier-varying outline weight instead. Rules for changing them — the reference file first, never the path data — are in `icon-system-spec.md` → *Role icons*.
- **Container shapes are one family:** type → **squircle** (thin contour, type colour); person → **nebula/circle** (not from the icon set — see [FlowAvatar](../FlowAvatar/spec.md)); shell-chrome / standalone / empty-state lead → **crest** (thin `currentColor` ring via the global `.s-crest` utility). **NavDock keeps bare icons.** Never containers on data-dense list rows.

## Composition

- **Composes:** the Solar registry SVG (inline).
- **Composed by:** `FlowButton`/keys, `FlowDock`, `FlowFeedItem`, fields (search lead), empty states — everywhere an icon appears.

## Discrepancies / backlog

- Some surfaces still inline raw `MarkupString` SVGs instead of `FlowIcon` semantic names — `FlowDock.razor:158-163` (close/guide/check) and `FlowRing.razor:124-130` (lock/check). Route them through `FlowIcon`/`IIconRegistry` for one source. (#1884) *(citation corrected, canon-rot sweep #2460: the lock/check glyphs are no longer in `SettingsCategoryDrum` — that is now a ~20-line `FlowRing` adapter with no SVG; the raw glyphs moved into `FlowRing`.)*
- Confirm the `.s-crest` utility is the single source (canon §8) and used for shell/empty-state lead icons. (#1884)
