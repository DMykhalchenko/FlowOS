# FlowAccountMenu — spec

| field | value |
|---|---|
| **Type** | `FlowAccountMenu` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowAccountMenu.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 · TRC-SHELL-001 |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — built (#2609, extended #2611) |

The header's single account trigger — supersedes the flat logout/language/gear/theme row #2132 put in the top-bar, and (#2611) the display-only facet label `RoleFacetMenu` used to render alongside it (now **retired**, see [`RoleFacetMenu`](../RoleFacetMenu/spec.md)). `FlowAvatar` (neutral, no aura — page-canon §5a "the account header is the human, neutral avatar") opens a compact popover on click: the **facet switch** (multi-facet users only), a hairline, **Налаштування**, a hairline, then **Вийти** (Sign out) at the bottom.

## API
| Parameter | Type | Purpose |
|---|---|---|
| `FirstLetter` | string (required) | Avatar initial. |
| `AriaLabel` | string (required) | `aria-label` on the trigger and the popover. |
| `SettingsLabel` | string (required) | Localized "Налаштування" text. |
| `SignOutLabel` | string (required) | Localized "Вийти" text. |
| `HeldFacets` | IReadOnlyList\<FacetOption\> (required) | The facets this user holds — switch renders only when `Count > 1`. |
| `ActiveFacetValue` | AppFacet | The currently active facet — its row renders as a static indicator, never a button. |

## Behaviour

- **No JS interop** — same idiom as `CreateMenu` (component-canon §6b): a `bool` flips on trigger click. Closing: the trigger again, any item, `Escape`, or an invisible full-viewport catch-click behind the panel.
- **Facet switch (#2611).** Shown only when `HeldFacets.Count > 1` (nothing to switch between otherwise). The active facet renders as a non-interactive `<span aria-current="true">` with a trailing checkmark — **an indicator, not an action** (#2057's rule: you can't "switch to" the role you're already in). Every other held facet is a clickable row.
- **Role icons (#2653).** Each facet row's `.s-crest` renders a role-specific `FlowIcon`, not a borrowed generic icon: `role-teacher` (open palm holding a glowing lightbulb), `role-student` (person's bust with the same lightbulb near the head), `role-host` (building silhouette with the lightbulb visible inside). The shared lightbulb-and-light-emission motif is deliberate — it reads the three as one family rather than unrelated icons, per the owner's request.
- **Switching persists before navigating (#2583).** `ActiveFacetState.SetFacet()` fires first, then (if `AuthState` resolves a user id) `IActiveFacetClient.SetAsync` persists the choice to the person, and only then `NavigationManager.NavigateTo` — a full page load tears down the Blazor Server circuit, so persisting after navigating would lose the choice.
- **Settings** always links to `/me/settings` — the shared settings shell reachable from any facet.
- **Sign out** is a real `<form method="post" action="/account/logout">`, not a JS-driven click — see `LogoutControlPresenceGuardTests` (architecture tests), which enforces this control's presence across `MainLayout.razor` + this file.

## Discrepancies / backlog
- None currently tracked.
