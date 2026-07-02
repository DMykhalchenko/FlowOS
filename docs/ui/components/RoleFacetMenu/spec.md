# RoleFacetMenu — spec

| field | value |
|---|---|
| **Type** | `RoleFacetMenu` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/RoleFacetMenu.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 · TRC-SHELL-001 |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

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
