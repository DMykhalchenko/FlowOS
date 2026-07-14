# RolesSettingsBody — spec (folded)

| field | value |
|---|---|
| **Type** | `RolesSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/RolesSettingsBody.razor` *(path corrected — canon-rot sweep #2460; the component is alive, only the recorded path was dead)* |
| **Status** | **folded** → see [`Profile`](../Profile/spec.md) |

Settings-drum CONTENT (role activation), not a primitive — see #1890.

This component is **not a separate blueprint** — its behaviour is documented under **[Profile](../Profile/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

## Behaviour — the chosen role LASTS (#2583)

Switching the active role is an **explicit** act, and the choice **stands until the next explicit switch** (owner ruling, 2026-07-08) — including across a full page load, a new session, and a different device. It is stored on the **person** (`FlowOSUser.ActiveFacetRole`), not in the browser: a teacher is a teacher on their phone too.

This is written down because its absence was invisible. The role lived only in `ActiveFacetState`, which is `Scoped` — and in Blazor Server one scope is one **circuit**, so every reload silently handed the user a fresh one and made them a Student again. The switch worked, the label updated, the screenshot looked right; only pressing F5 could tell the difference. A spec that says what a control *does* but never that its effect *persists* is a spec a bug can live inside.

**A stored facet is a LENS, never an authorisation.** The role may have been revoked since it was chosen, so the shell re-checks the person still holds it and otherwise falls back to the default. Only a facet role (Student / Teacher / Host) can be worn — a platform role is authorisation, and has no shell to render.

## Behaviour — role activation visibility (#2232)

The activation block lists **only the roles the user does not yet hold**. A role's card drops out the moment that role is active (no redundant "already active / go to X" card — navigation between held facets lives in the header's [`FlowAccountMenu`](../FlowAccountMenu/spec.md), not here — moved out by #2611). When **all** roles are active the entire activation block (title + cards + "all set" line) is hidden. Note: the standalone `ActivateFacetPage` (`/account`) still renders the older "already active" cards — a separate surface, not reconciled here.

## Behaviour — Collaborations link (#2325)

When the **Teacher facet is active**, an `AssistRow` links to `/practitioner/collaborations` (the practitioner's invite lifecycle — pending/active/paused, grant Poruka), resolving that route's #2311 orphan-route finding. Gated on the active facet (`ActiveFacetRoles.IsActiveAsync`), **not** on merely holding the Teacher role (corrected #2762 — see page-canon §1's gate rule). This component is shared verbatim across `/me/settings`, `/practitioner/settings`, and `/admin/settings`; the earlier reasoning that a membership check "scopes the link correctly regardless of which surface hosts it" was the bug — the surface was never the question. A person with a Teacher role reading their **Student** settings is not a teacher right now, and the collaborations link is a teacher's working surface, so they must not see it. The facet-activation cards lower in the same component still gate on membership, and correctly: that is an *offer* of a hat not yet worn, which is exactly the `HoldsAsync` case.
