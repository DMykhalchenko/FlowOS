# SettingsCategoryDrum — spec (folded)

| field | value |
|---|---|
| **Type** | `SettingsCategoryDrum` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SettingsCategoryDrum.razor` |
| **Status** | **folded (behaviour) — but the file still exists, dead**: a ~20-line `FlowRing` adapter with **no call site** left in the tree. The retirement was decided, not executed. |

The settings category drum → FlowRing (cell=filled/lock).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowRing](../FlowRing/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Discrepancies / backlog

- **"Folded" describes the design, not the tree — the file was never deleted.** `src/Web/FlowOS.Web/Components/Shared/SettingsCategoryDrum.razor` still exists: it is now a thin adapter that maps `SettingsCategory` → `FlowRingItem` and renders `<FlowRing Variant="FlowRingVariant.Settings" />`, i.e. the fold *into* FlowRing did happen — but **nothing composes it any more** (the only remaining mention in `src/` is a prose reference in `FlowRing.razor:5`). So it is dead code, and a reader who takes "folded" to mean "gone" is wrong. The remaining work is a one-line deletion (plus the `FlowRing.razor` comment), not a migration. Verified `SettingsCategoryDrum.razor` + zero call sites (canon-rot sweep #2460).
