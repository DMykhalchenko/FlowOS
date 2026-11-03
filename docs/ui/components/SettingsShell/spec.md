# SettingsShell — spec

> **RETIRED (#9377).** The component was deleted: its last host, `/practitioner/profile/edit` (the gallery), now draws its own hero preview and panel (boards GalleryEdit, DeskGalleryEdit). The text below is kept as history only; `FlowRing Variant="Settings"` is unchanged.

| field | value |
|---|---|
| **Type** | `SettingsShell` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SettingsShell.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §5a — the Account screen (ratified #2132) · [`../../component-canon.md`](../../component-canon.md) §6a (ring law), §6b (master-detail) |
| **Composes** | [`FlowRing`](../FlowRing/spec.md) (`Variant=Settings`) · [`FlowMasterDetail`](../FlowMasterDetail/spec.md) |
| **Mockup** | none of its own — the surface's visual is pinned by page-canon §5a (the ratified #2132 Account screen). **There is no `pages/account/settings/spec.md`** — see Discrepancies |
| **Status** | spec — documents the shipped component (#2132, supersedes the retired `SettingsDrum`) |

The **settings surface itself**: a full-width group **ring** over the active category's body. It is the component that implements page-canon §5a's ratified Account screen, and it is reused by every settings-bearing page (account, practitioner, admin) — the page supplies the role's categories and the body, `SettingsShell` supplies the law.

**No dock.** Settings has no Save/Guide/Close keys — **each row saves itself inline** (§5a). This is what separates the *settings* archetype from the *form* archetype (§4a, which always ends in an action dock): nothing here is submitted as a batch, so there is nothing for a dock to confirm.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Categories` | `IReadOnlyList<SettingsCategory>` | — | **EditorRequired.** The role's categories: `Id`, `Label`, `Filled` (✓ when complete), `Locked` (a gated sibling), `Section` (the owner-boundary group, #2908). |
| `ActiveId` | `string?` | `null` | The open category. |
| `OnActivate` | `EventCallback<string>` | — | Raised when a category is picked (ring or list). A `Locked` category never raises it. |
| `AriaLabel` | `string` | «Налаштування» | Names both the ring (tablist) and the master list. |
| `ChildContent` | `RenderFragment` | — | **EditorRequired.** The active category's body — a `Settings/*Body` component, or a discipline gate. |

## Structure

- **Ring** (`FlowRing Variant=Settings`) — the same ring law as the feed (§6a): active centred, neighbours peek, full-width above the split on desktop. `Filled`/`Locked` are carried through as ring-item state.
- **Master–detail** (`FlowMasterDetail`, `DetailOpen` always true) — **wide (≥ 768px)**: the category list beside the body; **narrow**: ring + body only. A CSS breakpoint, never `if (IsMobile)`.
- **One tablist, one nav.** The **ring** is the ARIA tablist; the wide master list is a **plain navigation** (`aria-current="page"` on the active row), deliberately *not* a second tablist — two tablists for one selection would be a screen-reader trap.
- **The wide master list scrolls clear of the dock (#7123).** It reserves `--dock-fade-h` + `--space-4` as bottom padding, like the body does (#3315), so its last rows can always be scrolled above the dock fade whatever the height of the detail beside it.
- **Locked categories** show inert in both (disabled button, no activation) — a gate is visible, not hidden.
- **Owner-boundary sections (#2908).** When a ring genuinely spans two owners — a host's merged personal + studio ring, where the single «Налаштування» entry now lands (see `FlowAccountMenu`) — the master list groups categories under a quiet eyebrow heading (`.ss-section`) with the account-menu hairline (`--line-1`) between groups: «Ваш акаунт» (PLATFORM-scoped, about the human) and «Студія: {name}» (TENANT-scoped, about the studio — ADR-0009). The boundary stays legible even though the entry and visual surface are merged; the data model is untouched (each body keeps its own platform/tenant client). A **single-owner ring** (every personal facet: one distinct `Section`, or none) renders flat — a lone «Ваш акаунт» heading over the whole list is noise. The **ring** (the drum) stays a flat sequence of all cells; sections live in the wide master list only.

## States

`Locked` / `Unlocked` per category; `Filled` (✓) when a category is complete. The shell itself has no loading or error state — each body owns its own.

## Where it is used

`/account/settings` (the gear), and the role settings pages (practitioner, admin) — same shell, different `Categories` and bodies. The bodies (`Settings/*Body`) are governed by this § plus the line-row law, not by their own component specs — see [`../../README.md`](../../README.md) → *Canon coverage*.

## Discrepancies / backlog

- **RESOLVED (#2447).** The settings page itself now has a page spec — [`../../pages/account/settings/spec.md`](../../pages/account/settings/spec.md) — indexing the per-role category sets, their order, and gate rules, sourced from #2132 and its amending issues rather than reverse-engineered from the `.razor` files.
- The component itself matches §5a as ratified in #2132 (ring + line-rows + master-detail on web + no dock). Stated explicitly because "no discrepancies" is a claim someone checked, not an omission.
