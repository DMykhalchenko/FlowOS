# RolesSettingsBody — spec (folded)

| field | value |
|---|---|
| **Type** | `RolesSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/RolesSettingsBody.razor` |
| **Status** | **folded** → see [`Profile`](../Profile/spec.md) |

Settings-drum CONTENT (role activation), not a primitive — see #1890.

This component is **not a separate blueprint** — its behaviour is documented under **[Profile](../Profile/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Behaviour — role activation visibility (#2232)

The activation block lists **only the roles the user does not yet hold**. A role's card drops out the moment that role is active (no redundant "already active / go to X" card — navigation to a held facet lives in the active-role switch above). When **all** roles are active the entire activation block (title + cards + "all set" line) is hidden, leaving only the switch. Note: the standalone `ActivateFacetPage` (`/account`) still renders the older "already active" cards — a separate surface, not reconciled here.
