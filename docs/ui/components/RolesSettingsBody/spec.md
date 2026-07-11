# RolesSettingsBody — spec (folded)

| field | value |
|---|---|
| **Type** | `RolesSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/RolesSettingsBody.razor` *(path corrected — canon-rot sweep #2460; the component is alive, only the recorded path was dead)* |
| **Status** | **folded** → see [`Profile`](../Profile/spec.md) |

Settings-drum CONTENT (role activation), not a primitive — see #1890.

This component is **not a separate blueprint** — its behaviour is documented under **[Profile](../Profile/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Behaviour — role activation visibility (#2232)

The activation block lists **only the roles the user does not yet hold**. A role's card drops out the moment that role is active (no redundant "already active / go to X" card — navigation to a held facet lives in the active-role switch above). When **all** roles are active the entire activation block (title + cards + "all set" line) is hidden, leaving only the switch. Note: the standalone `ActivateFacetPage` (`/account`) still renders the older "already active" cards — a separate surface, not reconciled here.

## Behaviour — Collaborations link (#2325)

When the user holds the Teacher facet, an `AssistRow` links to `/practitioner/collaborations` (the practitioner's invite lifecycle — pending/active/paused, grant Poruka), resolving that route's #2311 orphan-route finding. Gated on `_hasTeacher` (not a new parameter): this component is shared verbatim across `/me/settings`, `/practitioner/settings`, and `/admin/settings`, so the facet check alone scopes the link correctly regardless of which surface hosts it — a pure student never sees it, and a host who also holds the Teacher facet sees it from any of the three.
