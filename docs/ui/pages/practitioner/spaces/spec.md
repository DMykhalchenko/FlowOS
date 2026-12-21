# Practitioner spaces (`/practitioner/spaces`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/spaces` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/SpacesPage.razor` |
| **Layout** | `MainLayout` (base, no override) |
| **Auth** | auth (`[Authorize]`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing) |
| **Mockup** | *(the prior mockup described the retired card-grid UI; not superseded with a new one — the target surface is the Стрічка feed, already spec'd at `pages/me/feed/spec.md`, per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | TRC-SHELL-001, TRC-FEED-PROJECTION-001 |
| **Status** | deep-link fallback (#2322) |

## Purpose

Not a content-rendering page. `/practitioner/spaces` used to list each active collaboration as a tile with a permanently-disabled "Take slot" stub. Ratified resolution (#2315, shipped #2322): folded into a new **«Простори»** feed group in the practitioner's Стрічка ring (`/me/feed`) — each unclaimed open slot (no instructor assigned) across active collaborations is now a feed item with **«Зайняти»** (claim) as its next-move action, matching page-canon §6's feed-projection model instead of a card grid with a dead button. This route redirects there instead of rendering.

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` calls `Nav.NavigateTo("/me/feed?group=spaces", replace: true)` — `replace: true` so the fallback hop doesn't linger in browser history. `spaces` is `FeedGroupPolicy.SpacesId`, resolved by `FeedPage.razor`'s `RequestedGroup` query-param pre-activation (the same mechanism `#1986`'s Discover redirect uses).

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state. The target feed group (`/me/feed`) owns its own loading/empty/error states — see `pages/me/feed/spec.md`.

## Discrepancies / backlog

None outstanding for this route — see `pages/me/feed/spec.md` for the «Простори» feed group's own canon (component inventory, states, next-move wiring). Prior backlog items on this page (cards instead of feed-barrel rows, dead "Take slot" button, no error/retry, anonymised studio letters) are resolved by the fold into the feed: real studio names (`CollaborationDto.TenantName`), a working claim action, and the feed's own error/retry handling — not carried forward as separate items.
