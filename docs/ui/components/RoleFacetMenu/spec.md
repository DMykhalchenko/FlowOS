# RoleFacetMenu — spec

> **RETIRED by DEC-203 (D13-N5, owner 2026-10-12)** together with `FlowRoleBadge`: no global role/facet switch; the role is a filter category. Kept as a record until removed by the navigation issue.

| field | value |
|---|---|
| **Type** | `RoleFacetMenu` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/RoleFacetMenu.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 · TRC-SHELL-001 |
| **Board** | `canvas/RoleFilter.html`, `canvas/Calendar.html`, `canvas/FeedFan.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **retired (#2611)** — deleted from code; superseded by [`FlowAccountMenu`](../FlowAccountMenu/spec.md) |

**Retired.** The component (and this file's era of design) held a *display-only* label next to the wordmark and said switching lived only in settings. #2611 reversed that: the switch moved into `FlowAccountMenu`'s popover, so a separate top-bar indicator became a second, redundant surface for the same fact and was removed along with this component. See `page-canon.md` §1 and [`FlowAccountMenu`](../FlowAccountMenu/spec.md) for the live behaviour.

Top-bar **facet label** — display-only: shows the active facet (Учень / Викладач / Хост). **Role switching lives in settings** (§5a — anything mutable over time lives in settings). Pure.

## API
| Parameter | Type | Purpose |
|---|---|---|
| `Items` | list<FacetOption> | Facet options. |
| `Active` | AppFacet | Active facet. |

## Behaviour
- Quiet top-bar label of the active facet; not a switcher (switching = settings). Tone/text, no box.

## Discrepancies / backlog
- Stays display-only; switch belongs to `RolesSettingsBody`/unified-settings (#1890). (#1885)
