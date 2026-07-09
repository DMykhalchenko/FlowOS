# Practitioner spaces (`/practitioner/spaces`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/spaces` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/SpacesPage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Lists the studios the practitioner has an **active** collaboration with, one tile per studio, each carrying quick status indicators (active collaboration, Poruka/reputation vouch granted) and shortcuts into that studio's schedule.

## Entry point (target — #2315 canon decision, not yet built)

This route is **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit), and its "Take slot" action is a permanently-disabled stub. Ratified resolution: fold into a new **«Простори»** feed group in the practitioner's Стрічка ring — each unclaimed open slot across active collaborations becomes a feed item (`FlowCard`/`IEventFeedItem`) with **«Зайняти»** (claim, wired to the already-working `ScheduleClient.ClaimSlotAsync`) as its next-move action, matching page-canon §6's feed-projection model exactly instead of a card grid with a dead button. This route retires once the group ships. Tracked as **#2322**, which also folds in this spec's canon fixes below (feed-barrel/line-row instead of cards, error/retry handling, real studio names). See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

`FlowIcon` (room icon, empty-state icon). Studio tiles are hand-rolled `.sp-tile` cards with a status-dot indicator row and two action anchors — **not** the canon feed-barrel/line-row pattern (component-canon §0 law 3).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | 3 skeleton tiles (`.sp-tile--skeleton`), `aria-busy="true"`. |
| empty (no active collaborations) | Icon + title + hint + a link to `/practitioner/collaborations`. |
| ready | Grid of studio tiles. |
| partial / total failure | **Not handled** — `CollaborationClient.GetOwnCollaborationsAsync` is unguarded; a failure propagates to the shell `ErrorBoundary`. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- Filters the actor's collaborations to `Status == "Active"` only — a pending or ended collaboration doesn't produce a tile.
- Each tile's studio name is an **anonymised letter label** (`Studio A/B/…`, keyed by array index at query time — same pattern as `/practitioner/schedule`'s `StudioLabel`), not the real studio name.
- **"View schedule"** is a real, enabled primary link to `/practitioner/schedule` (the shared multi-studio calendar — it doesn't deep-link to that one studio specifically).
- **"Take slot"** is a **permanently disabled** button with a title-attribute tooltip — a stubbed action, not wired to anything yet.
- Poruka indicator only renders when `PorukaGranted` is true; the "active collaboration" dot always renders (redundant with the page already having filtered to active-only).

## Discrepancies / backlog

- **Studio tiles are cards** (`.sp-tile`, a bordered/shadowed box grid) — component-canon §0 law 3 forbids stacked boxes/cards for lists; this should be a feed-barrel or plain tonal line-rows.
- **"Take slot" is a dead, permanently-disabled action** shipped in the UI — either build it or remove it; a disabled button with no path to enablement is dead weight.
- **No error/retry state** — matches the same gap already flagged in `/practitioner/schedule`.
- **Studio name is anonymised to a letter** on a page whose whole purpose is "which studios do I work with" — this is the one page where seeing the real studio name matters most; worth confirming with the domain owner whether this is intentional.
