# SettingsShell — spec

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
| `Categories` | `IReadOnlyList<SettingsCategory>` | — | **EditorRequired.** The role's categories: `Id`, `Label`, `Filled` (✓ when complete), `Locked` (a gated sibling). |
| `ActiveId` | `string?` | `null` | The open category. |
| `OnActivate` | `EventCallback<string>` | — | Raised when a category is picked (ring or list). A `Locked` category never raises it. |
| `AriaLabel` | `string` | «Налаштування» | Names both the ring (tablist) and the master list. |
| `ChildContent` | `RenderFragment` | — | **EditorRequired.** The active category's body — a `Settings/*Body` component, or a discipline gate. |

## Structure

- **Ring** (`FlowRing Variant=Settings`) — the same ring law as the feed (§6a): active centred, neighbours peek, full-width above the split on desktop. `Filled`/`Locked` are carried through as ring-item state.
- **Master–detail** (`FlowMasterDetail`, `DetailOpen` always true) — **wide (≥ 880px)**: the category list beside the body; **narrow**: ring + body only. A CSS breakpoint, never `if (IsMobile)`.
- **One tablist, one nav.** The **ring** is the ARIA tablist; the wide master list is a **plain navigation** (`aria-current="page"` on the active row), deliberately *not* a second tablist — two tablists for one selection would be a screen-reader trap.
- **Locked categories** show inert in both (disabled button, no activation) — a gate is visible, not hidden.

## States

`Locked` / `Unlocked` per category; `Filled` (✓) when a category is complete. The shell itself has no loading or error state — each body owns its own.

## Where it is used

`/account/settings` (the gear), and the role settings pages (practitioner, admin) — same shell, different `Categories` and bodies. The bodies (`Settings/*Body`) are governed by this § plus the line-row law, not by their own component specs — see [`../../README.md`](../../README.md) → *Canon coverage*.

## Discrepancies / backlog

- **The settings page itself has no page spec.** `docs/ui/pages/account/settings/` contains only a `security/` sub-page — there is no `spec.md` for the surface this component *is*, even though page-canon §5a ratified it (#2132). So the shell is now specced (here) while the page it fills is not: the categories a role actually gets, their order, and which are gated live only in code. Found during the canon-coverage audit (#2442) and filed there; not fixed here, because writing a page spec from the code alone would document the implementation rather than the intent — the category set is a product decision that needs the source, not a reading of `SettingsPage.razor`.
- The component itself matches §5a as ratified in #2132 (ring + line-rows + master-detail on web + no dock). Stated explicitly because "no discrepancies" is a claim someone checked, not an omission.
