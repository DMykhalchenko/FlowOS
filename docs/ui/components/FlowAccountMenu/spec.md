# FlowAccountMenu — spec

| field | value |
|---|---|
| **Type** | `FlowAccountMenu` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowAccountMenu.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §1 · TRC-SHELL-001 |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — built (#2609, extended #2611) |

The header's single account trigger — supersedes the flat logout/language/gear/theme row #2132 put in the top-bar, and (#2611) the display-only facet label `RoleFacetMenu` used to render alongside it (now **retired**, see [`RoleFacetMenu`](../RoleFacetMenu/spec.md)).

**#2691 (owner ruling, live on staging 2026-07-13) reverses #2609/#2611's "neutral avatar, no aura" trigger.** The trigger now renders the **active facet's role icon** (§2653's family) instead of `FlowAvatar` — the header itself signals which role you're in. The popover opens with an **identity header row** (role icon + active facet label) instead of burying the active facet as one indicator row among the switchable ones — the shape a familiar account-switcher menu takes (identity up top, switch options below). Then, for multi-facet users, the **other** held facets below a hairline; then — for any facet the user does **not** yet hold — an **activation row** (**#2890**: «стати викладачем» / «відкрити студію»); then **ONE «Налаштування»** entry, a hairline, **«Зворотній зв'язок» (Feedback)**, a hairline, then **Вийти** (Sign out) at the bottom.

**#5404 — «Зворотній зв'язок» (Feedback), a new row after «Налаштування».** TRC-UI-FEEDBACK-001. The header bar itself stays exactly two elements (the bell + this trigger — #2609/#2611/#2691/#2908, unchanged); a feedback entry point does **not** become a third bar icon, it is a row inside this popover, the same way Settings and Sign out already are. Placement is deliberately **after Settings, before the final hairline+Sign-out** — grouping "manage my account" (Settings) with "tell us something" (Feedback) ahead of the terminal action, rather than before the account-management rows. Renders unconditionally (not gated on facet, held-facet count, or activation state) — every authenticated user, in every facet, can leave feedback. Icon: `FlowIcon Name="feedback"` (a new generic line-icon, not a role icon — see `icon-system-spec.md`), same 18px `.s-crest` sizing as the Settings/Sign-out rows. Destination: `/me/feedback` (`docs/ui/pages/me/feedback/spec.md`) — a plain `<a class="fam-item">` link, closing the popover on click, same idiom as the Settings row (not a POST form; nothing here mutates server state on click, the destination page does that on its own submit).

**#6944 — «Профіль», a new row directly before «Налаштування» (epic #6941, owner 2026-10-04; reverses #6368's «Профіль» dock key).** The nav-dock now carries Актуальне · Меню · Календар ([`../FlowDock/spec.md`](../FlowDock/spec.md)), so the person's own profile page is reached from here: an `<a role="menuitem">` to `FacetRoutes.Profile(activeFacet)` (`/practitioner/profile` for Teacher/Host, `/me/profile` for a student) — the same facet-resolved destination the dock key used, so it still agrees with the identity header above it. It sits in the same group as «Налаштування» (identity/account rows, no hairline between them): both are "my own page" entries, and the profile is a *view* while settings is the editing surface. Renders unconditionally — every authenticated user, in every facet, has a profile. Icon: `FlowIcon Name="profile"`, the 18px `.s-crest` of its sibling rows. Under a hard gate the menu row is not special-cased: the gate's own surface (page-canon §5) already withholds the body, and the dock lock covers navigation. The student's membership fact-row on `StudentProfilePage` (#2903) stays reachable through this row.

**#2908 — one «Налаштування», routed by the ACTIVE facet.** The single settings entry's href is `FacetRoutes.Settings(activeFacet)`: Host → `/admin/settings`, Teacher → `/practitioner/settings`, else → `/me/settings`. A host-active user therefore lands on their studio ring (personal + studio categories, owner-grouped under «Ваш акаунт» / «Студія: {name}» — see `SettingsShell`); a student/teacher on their personal ring. This **retires the second «Налаштування студії» entry #2842 added**: that split settings by AUDIENCE (me vs my studio), the same anti-pattern the `.me-tabs` fold (#2903) removed one level up — one visual surface (the SettingsShell ring, shared by all three routes) sliced into parallel menu entries. The owner boundary now lives **inside** the ring as sections, not as two menu items. The three routes survive as deep-link targets (not #1890 route unification); only the menu entry unifies.

**#2890 — activation moved here from the retired «Роль і студії» settings category.** Activating a facet is a quick identity action, not a setting — the same reasoning that moved the *switch* here (#2611). The menu now offers, for each facet the account does **not** hold, its activation: **«стати викладачем»** is a full-page **POST** `<form action="/account/activate-teacher">` (it refreshes the auth cookie server-side, which a circuit callback cannot — same reason as the sign-out form), and **«відкрити студію»** is a plain `<a href="/onboarding/host">`. An account holding every facet sees no activation section (mirrors the switch section vanishing at one facet). The teacher **Колаборації** working link did **not** move here — it becomes a teacher-feed assist row (§6a); the account menu carries identity/activation, not a facet's working surfaces.

**#6490 — «Розблокувати Pro», a new row directly after «Налаштування», for a Host on a non-Pro
tenant.** Owner correction, Slack 2026-09-28, on this same issue's first shipped shape (the workspace
grid's business-cell packing): «нет!! лучше убрать кнопку Pro и разместить в три ряда» (drop the
tile from the packed grid entirely) followed by, on the follow-up question of where it should go
instead, «Лучше убрать полностью, и сделать отдельно, как меню айтем в выпадающем списке при
нажатии на роль. Под меню айтемом с найтроками» (remove it completely; make it a separate menu item
in the role-switcher dropdown, under the settings item). The affordance itself is unchanged — a
non-Pro studio still has one discoverable path to `/admin/settings/billing/plans` — only its
*surface* moves, from a ring/grid cell (`FeedGroupPolicy.ProUpgradeId`/`FeedRole.ProUpgrade`, #3183,
retired by this same task) to a plain nav row here. Gated the same way the ring cell was
(`ISubscriptionBillingClient.GetForTenantAsync(tenant).GrantsPro` — the Web-layer client the Pro
"«Підписка»" settings body itself reads, ADR-0014-compliant, resolved once by `MainLayout` alongside
`HeldFacets`/`PlatformLinks` above and passed down as `ProUpgradeHref`, null for a Pro tenant, a
Teacher/Student facet, or a tenant-less account), not gated on which facet is *active* beyond that —
if a Host account is non-Pro, the row shows whichever facet is currently worn, matching how
Налаштування itself resolves by active facet rather than by held role. Icon: `FlowIcon Name="crown"`
(a new case, reusing the exact Lucide "crown" path `WorkspaceTileIcons`' retired tile drew, for visual
continuity with the surface it replaces) — a role-neutral generic icon like Settings/Feedback, not a
role-icon эталон. Label reuses the existing `FeedAssist.ProUpgrade.Title` string («Розблокувати Pro»)
rather than a new resx key, since it is the same offer in a new location. Placed immediately after
Settings and before the `#5612` PlatformLinks group — both #5612 and #5404 already establish "directly
after Settings" as this menu's slot for a projected, gated capability; this is a third instance of the
same slot, not a new placement rule.

**#5612 — the `/platform/*` routes (legal documents, privacy requests, subscriptions, conversion leads), after Налаштування and before the platform-admin hairline.** Owner-reported 2026-09-14: an account holding the platform-admin role had no navigation to these pages — they existed and were reachable only by typing the URL. `PlatformAdmin` is authorization, not a facet (DEC-075) and `sitemap.md`'s own Platform section says why: *"there is no ring to project these into."* The same reasoning rules out `FlowDock` — it is guarded to exactly three keys (`NavDockThreeKeysGuardTests`, page-canon §1) — and #4899 already established the idiom for role/authorization-gated tools generally: a projection (a Settings row, a Feed-cell AssistRow, a chained button), never a bolted-on dock key. This account menu is the projection: it already carries the other authorization/identity-driven rows (#2890's activation, #5404's Feedback), so the four platform routes join it as one more conditional group, resolved by `MainLayout` (`AuthorizationPolicies.PlatformAdmin`) and passed down as `PlatformLinks` — empty, and therefore invisible, for every other account. Placed directly after Settings: both are "manage things" actions, same grouping logic #5404 used to place Feedback ahead of the terminal Sign-out.

**#5972 — the platform group collapses to one entry, «Платформа» → `/platform`.** The platform home (`pages/platform/home/spec.md`) now carries a row for every platform page — queues with their counts, and plain «Розділи» rows for the rest — so the account menu needs only the door, and stays one row long as the backoffice epic (#5878) adds a dozen pages. The four per-page entries of #5612 are removed, not kept beside it: two doors to the same page is the drift this spec exists to prevent. Same gate as before — resolved by `MainLayout` from `AuthorizationPolicies.PlatformAdmin`, empty for every other account. A page added to the backoffice reaches the menu by getting a row on the home, never a menu entry of its own; the «Користувачі» entry (#5879) described below is superseded by that rule — `/platform/users` is a «Розділи» row on the home.

**#5879 — «Користувачі» joins that group** (`/platform/users`, `pages/platform/users/spec.md`), added with the page's implementation and not before: an entry pointing at a route that does not exist yet is a dead link, and a route without its entry is the #5612 defect again. Same gate as its siblings — resolved by `MainLayout` from `AuthorizationPolicies.PlatformAdmin`, empty for every other account.

**#6340 — the trigger's active-role icon (and the popover's identity-header echo of it) take `--take-ink` + glow, reconciling with `FlowRing`'s active-cell language (§6a).** `.fam-trigger-crest`'s `color` moves from the neutral `--sumi-2` to `--take-ink`, and its `FlowIcon` svg gets `filter: drop-shadow(0 0 4px var(--take-glow))` — an SVG can't take `text-shadow`, so this is the identical swap `FlowRing`'s `.fr-active .fr-check ::deep svg` already makes for its own active-cell glyph. The popover's identity row (`.fam-header`, crest + label) gets the same pair for the same reason: it is the same "you are this role" fact restated, not a second decision — `.fam-header`'s `color` moves from `--sumi` to `--take-ink`, its `FlowIcon` svg gets the same `drop-shadow`, and `.fam-header-label` gets `text-shadow: 0 0 8px var(--take-glow)` (the `FlowRing`/`FeedNowMarker` pairing, `.fr-active-label`/`.fd-now-label`). Every OTHER held-facet row (`.fam-item`) and every plain menu row is unchanged — this is scoped to the ACTIVE facet's own icon+label, nowhere else in the menu.

## Landing page after switch (#4794)

**Always the new facet's home (`FacetRoutes.Home(facet)`) — never the page the user was on.** Ratified in `page-canon.md` §1 (2026-08-31): returning to the previous page would require checking, for an arbitrary route, whether the new facet is permitted there before navigating — the same route-classification shape #4793 removed from `MainLayout` for drifting into an ever-growing exception list. Because the switch never targets the previous page, it never risks landing on a page the new facet cannot see — there is no 403 to fall back from.

## Refusal (#2715)

**This menu is in the header of EVERY page**, so a domain rejection escaping the facet switch does not kill one screen — it kills the shell, everywhere. Nothing was catching one.

The switch now **persists first** through `DomainAction`, and the circuit's facet only advances once the store accepted. That reverses the old order (set the in-circuit facet, then persist), which could leave the header showing a role the next page load contradicts.

There is nowhere in a trigger menu to phrase an error, and nothing worth phrasing: the only code this path can raise is `user.invalid_facet`, which fires when a facet maps to a role that is not a facet role — a Web-layer mapping bug, not a refusal a person can act on. So the switch simply **does not take**, and the page they are on survives.

## API
| Parameter | Type | Purpose |
|---|---|---|
| `AriaLabel` | string (required) | `aria-label` on the trigger and the popover. |
| `ProfileLabel` | string (required) | (#6944) Localized "Профіль" text. The own-profile entry; its href is `FacetRoutes.Profile(ActiveFacetValue)`. |
| `SettingsLabel` | string (required) | Localized "Налаштування" text. The one settings entry; its href is `FacetRoutes.Settings(ActiveFacetValue)` (#2908). |
| `SignOutLabel` | string (required) | Localized "Вийти" text. |
| `HeldFacets` | IReadOnlyList\<FacetOption\> (required) | The facets this user holds — must include the active one (its `Label` backs the header row); the switch section below renders only when `Count > 1`. |
| `ActiveFacetValue` | AppFacet | The currently active facet — rendered as the popover's header row, never a button. |
| `ActivatableFacets` | IReadOnlyList\<FacetActivation\> | Facets the user does **not** yet hold, each with its activation mechanism (#2890) — Teacher = POST `/account/activate-teacher`, Host = link `/onboarding/host`. Empty when the account holds every facet (no activation section renders). |
| `ProUpgradeHref` | string? | (#6490) The plan-comparison route, or `null` to hide the row. `MainLayout` resolves it to `/admin/settings/billing/plans` only for a Host-held, non-Pro tenant; null for everyone else. |
| `ProUpgradeLabel` | string | (#6490) Localized "Розблокувати Pro" text (`FeedAssist.ProUpgrade.Title`, reused). Required even when `ProUpgradeHref` is null, matching `SettingsLabel`'s always-required shape. |

## Behaviour

- **No JS interop** — same idiom as `CreateMenu` (component-canon §6b): a `bool` flips on trigger click. Closing: the trigger again, any item, `Escape`, or an invisible full-viewport catch-click behind the panel.
- **Identity header (#2691).** Always rendered, not gated on facet count: the active facet's role icon + label, non-interactive. Replaces the old in-list indicator row.
- **Facet switch (#2611).** The switch section (a hairline + rows) is shown only when `HeldFacets.Count > 1` (nothing to switch between otherwise). Only the **other** held facets get a row now — the active one is the header above, not a row (#2057's rule still holds: you can't "switch to" the role you're already in — it's just expressed as "not listed" rather than "listed but disabled").
- **Role icons (#2653, redrawn #4798).** Each facet row's `.s-crest` renders a role-specific `FlowIcon`, not a borrowed generic icon: `role-teacher` (a seated figure, hands joined, under a double halo arc), `role-student` (a standing figure in tree pose), `role-host` (the same seated figure with rising arrows around it). The shared motif is the FIGURE, not a light source — one person in three relations to a practice, which is what a facet is. These are the owner's own drawings used as drawn, kept as the эталон at `../FlowIcon/reference/role-*.svg`; see `icon-system-spec.md` → *Role icons* for what each posture carries and why it supersedes the flame/lighthouse family of #2691/#2692/#2828.
- **The trigger crest is a 24px box, matching the bell beside it (#4839).** It was 32px — inherited verbatim from the `FlowAvatar` this trigger replaced ("same footprint so the header layout doesn't shift", #2691), never an optical decision. Measured live, the bell is a 24px svg in a 24×24 wrapper with ~16px of ink (4px of breathing room a side) while the crest was a 20px svg in a 32×32 wrapper with 16.7px of ink (~7.6px a side): the ink already agreed within 4%, so the wrapper was the entire difference, and it is what the owner saw as "an invisible border of a few pixels" on the role icons.
- **The trigger's hover/press plate is the bell's shape (#6601).** `.fam-trigger` is a 44×44 box with `border-radius: 9px`, the same as the bell and the search toggle (`.flow-hact`) — it was `999px`, so its hover/open plate read as a circle beside two rounded squares, and the owner saw one control of three as odd. All three header controls now share box AND plate shape.
- **The trigger's own footprint is 44×44 (#6187), not the 40×40 #4839 fixed it at.** #4839's `.fam-trigger` padding (8px) was tuned to hold the footprint at 40px — matching the bell's footprint *as it was then*. #6172 (search, page-canon §1) later added a third top-bar control at a fixed 44×44 (`FlowHeaderSearch`'s `.flow-hact`), and the bell's own box (`MainLayout.razor.css` `.flow-hact`) was widened to 44×44 alongside it in the same fix — so 40px stopped matching either neighbour, which is what #6187 reported: three different box sizes sitting flush against `.flow-header-actions`' `gap: 0`. The fix is one footprint for all three, not a fourth number — 44×44 is the one FlowHeaderSearch already carried, so it is what the other two move to, not a new value picked for this fix.
- **Switching persists before navigating (#2583).** `ActiveFacetState.SetFacet()` fires first, then (if `AuthState` resolves a user id) `IActiveFacetClient.SetAsync` persists the choice to the person, and only then `NavigationManager.NavigateTo` — a full page load tears down the Blazor Server circuit, so persisting after navigating would lose the choice.
- **Профіль** (#6944) links to the active facet's own profile via `FacetRoutes.Profile(ActiveFacetValue)`, directly above «Налаштування».
- **Settings** links to the active facet's ring via `FacetRoutes.Settings(ActiveFacetValue)` (#2908) — one entry, the destination resolved by which hat is on; the shared settings shell is reachable from any facet.
- **Sign out** is a real `<form method="post" action="/account/logout">`, not a JS-driven click — see `LogoutControlPresenceGuardTests` (architecture tests), which enforces this control's presence across `MainLayout.razor` + this file.

## Discrepancies / backlog
- None currently tracked.
