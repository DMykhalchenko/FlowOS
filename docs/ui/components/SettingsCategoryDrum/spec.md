# SettingsCategoryDrum — spec (folded)

Board: `canvas/Settings.html`, `canvas/DeskSettings.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `SettingsCategoryDrum` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SettingsCategoryDrum.razor` |
| **Status** | **retired (#2469)** — **deleted**: the fold into `FlowRing` had already happened; the retirement never did, leaving a ~20-line adapter with no call site. Decided is not done. |

> ⚠ **This component no longer exists.** The file was deleted in #2469 — dead UI code with a live spec is
> **bait**: a future implementer reuses it, and the spec is what tells them it is real. This page is kept as the
> historical record of what the component was and why it went, not as a description of anything in the tree.


The settings category drum → FlowRing (cell=filled/lock).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowRing](../FlowRing/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Discrepancies / backlog

- **"Folded" describes the design, not the tree — the file was never deleted.** `src/Web/FlowOS.Web/Components/Shared/SettingsCategoryDrum.razor` still exists: it is now a thin adapter that maps `SettingsCategory` → `FlowRingItem` and renders `<FlowRing Variant="FlowRingVariant.Settings" />`, i.e. the fold *into* FlowRing did happen — but **nothing composes it any more** (the only remaining mention in `src/` is a prose reference in `FlowRing.razor:5`). So it is dead code, and a reader who takes "folded" to mean "gone" is wrong. The remaining work is a one-line deletion (plus the `FlowRing.razor` comment), not a migration. Verified `SettingsCategoryDrum.razor` + zero call sites (canon-rot sweep #2460).
