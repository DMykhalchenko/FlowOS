# RolesSettingsBody — spec (folded)

Board: `canvas/Access.html`, `canvas/AccessSheet.html`, `canvas/DeskSettings.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `RolesSettingsBody` |
| **Source** | ~~`src/Web/FlowOS.Web/Components/Shared/Settings/RolesSettingsBody.razor`~~ — **deleted (#2890)** |
| **Status** | **RETIRED / deleted (#2890)** — the «Роль і студії» settings category is gone. |

> ⚠ **This component no longer exists.** #2890 finished the consolidation begun by #2611 (the facet SWITCH): facet **activation** («стати викладачем» / «відкрити студію») moved into the header **`FlowAccountMenu`** — it is a quick identity action, not a setting — and the teacher **«Колаборації»** link moved to a **teacher-feed assist row** (page-canon §1/§6a). With both, the settings category held nothing, so it was removed from all three settings surfaces and this component was deleted. A live spec for deleted UI is bait (cf. `DisciplinePicker`); this page is kept only as the historical record. See **[`FlowAccountMenu`](../FlowAccountMenu/spec.md)** for where activation lives now.

## Behaviour — the chosen role LASTS (#2583)

Switching the active role is an **explicit** act, and the choice **stands until the next explicit switch** (owner ruling, 2026-07-08) — including across a full page load, a new session, and a different device. It is stored on the **person** (`FlowOSUser.ActiveFacetRole`), not in the browser: a teacher is a teacher on their phone too.

This is written down because its absence was invisible. The role lived only in `ActiveFacetState`, which is `Scoped` — and in Blazor Server one scope is one **circuit**, so every reload silently handed the user a fresh one and made them a Student again. The switch worked, the label updated, the screenshot looked right; only pressing F5 could tell the difference. A spec that says what a control *does* but never that its effect *persists* is a spec a bug can live inside.

**A stored facet is a LENS, never an authorisation.** The role may have been revoked since it was chosen, so the shell re-checks the person still holds it and otherwise falls back to the default. Only a facet role (Student / Teacher / Host) can be worn — a platform role is authorisation, and has no shell to render.

## Behaviour — role activation visibility (#2232)

The activation block lists **only the roles the user does not yet hold**. A role's offer drops out the moment that role is active (no redundant "already active / go to X" row — navigation between held facets lives in the header's [`FlowAccountMenu`](../FlowAccountMenu/spec.md), not here — moved out by #2611). When **all** roles are active the entire activation block is hidden.

**Each offer is an [`AssistRow`](../AssistRow/spec.md), on the same row law as the Колаборації row above it (#2760)** — an action is a row, not a bespoke card with its own `<h2>`, and the block carries **no** «Розширте присутність» heading of its own (the rows are self-explanatory, exactly as the Колаборації row needs no heading). The two offers use two different row shapes because their actions differ: **Teacher** activation is a full-page **POST** (`/account/activate-teacher` refreshes the auth cookie, which a circuit callback cannot) → an `AssistRow Submit` inside a `<form method="post">`; **Host** onboarding is a **navigation** → an `AssistRow Href="/onboarding/host"`. The activation offers still gate on **membership** (`HoldsAsync`), and correctly: an offer of a hat not yet worn is exactly the `HoldsAsync` case, unlike the active-facet gate on the Колаборації row.

Note: the standalone `ActivateFacetPage` (`/activate`) still renders the older unstyled `facet-card` markup — a separate live surface (reached from `/practitioner/settings` when no profile exists), the same C-class divergence on another page, not reconciled by #2760.

## Behaviour — Collaborations link (#2325)

When the **Teacher facet is active**, an `AssistRow` links to `/practitioner/collaborations` (the practitioner's invite lifecycle — pending/active/paused, vouch for a collaborator), resolving that route's #2311 orphan-route finding. Gated on the active facet (`ActiveFacetRoles.IsActiveAsync`), **not** on merely holding the Teacher role (corrected #2762 — see page-canon §1's gate rule). This component is shared verbatim across `/me/settings`, `/practitioner/settings`, and `/admin/settings`; the earlier reasoning that a membership check "scopes the link correctly regardless of which surface hosts it" was the bug — the surface was never the question. A person with a Teacher role reading their **Student** settings is not a teacher right now, and the collaborations link is a teacher's working surface, so they must not see it. The facet-activation cards lower in the same component still gate on membership, and correctly: that is an *offer* of a hat not yet worn, which is exactly the `HoldsAsync` case.
