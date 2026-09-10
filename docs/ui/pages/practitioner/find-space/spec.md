# Find a studio (`/practitioner/find-space`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/find-space` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/FindSpacePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Discovery surface for a teacher **not yet** collaborating with a studio: searches studios whose welcomed disciplines overlap the practitioner's own disciplines, so they can find a place to teach. Distinct from `/practitioner/spaces` (studios already collaborating with).

## Component inventory

Hand-rolled `.fsp-tile` result cards, each with a discipline-chip row (`.disc-tag--<element>`, colour keyed to the discipline's у-сін element via `IDisciplineTaxonomyReader` — same colour-only-signal convention as the canon `DisciplinePicker`, component-canon §2). No `FlowIcon`/empty-state icon on this page (unlike its siblings).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | 3 skeleton tiles (`.fsp-tile--skeleton`), `aria-busy="true"`. |
| empty (no disciplines set) | Empty panel with its own copy ("Set your disciplines to find studios that welcome them.") + a link to `/practitioner/profile` — a distinct branch on `_noDisciplinesConfigured`. |
| empty (zero search results) | The same panel shape with different copy ("No studios currently welcome your disciplines. Try adjusting them."). |
| error | A `role="alert"` paragraph carrying a fixed generic message ("Something went wrong while searching for studios. Please try again.") — the caught `InvalidOperationException`'s own message is never surfaced. Copy is English-only and the panel is not canon-shaped. |
| ready | Grid of studio result tiles. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- On init, loads the practitioner's own profile; if it has zero disciplines, short-circuits to the empty state without ever calling the search — `_noDisciplinesConfigured` selects the "set your disciplines" copy so the user is told *why*.
- Otherwise searches `DiscoverClient.SearchSpacesAsync` by the practitioner's discipline names and renders one tile per matched studio, each tile's discipline chips restricted to `space.DisciplinesWelcomed` (the studio's welcomed set, not the practitioner's own).
- Tiles are not otherwise clickable — no drill-in, no navigation to studio detail — but each now carries one explicit next-move: a **request-collaboration action** (#4785). It calls the same `InviteCollaborationCommand` a host uses to invite a practitioner (`CollaborationClient.InviteAsync`), but with the *viewing* practitioner's own actor/profile id and the tile's tenant id — its `practitioner.collaboration_already_exists` guard is reused as-is. **Since #5544 the handler DOES record which side initiated** — the request carries this practitioner's own identities, and the aggregate resolves them into `InitiatedBy`, which is what makes a request from here answerable by the studio and withdrawable only by the practitioner who sent it (DEC-129). Until then the two directions produced identical rows and neither side's rights could be told apart. A domain refusal (e.g. a request already live) is shown inline on the tile, not swallowed. On success the action swaps to a static "Collaboration requested" state for that tile.

## Discrepancies / backlog

- **Result tiles are cards** (`.fsp-tile`) — same component-canon §0 law-3 gap as `/practitioner/spaces`. The new request action is styled as a flat underlined text control (`.fsp-tile-action`, no border/box) to avoid compounding the gap with a second bordered-card CTA (§0), but does not itself flatten the tile.
- ~~**Raw exception message shown to the user** on error (`@_error` = `ex.Message` verbatim).~~ **STALE (canon-rot sweep #2449)** — `FindSpacePage.razor:104-107` catches the `InvalidOperationException` and sets a fixed generic string ("Something went wrong while searching for studios. Please try again."); no `ex.Message` reaches the page. *(The copy is still English-only, and the error panel is still not canon-shaped — but that is a different, smaller finding than a domain-message leak.)*
- ~~**"No disciplines" and "zero matches" share one empty message.**~~ **STALE (#2449)** — `:38-45` branches on `_noDisciplinesConfigured` into two distinct messages ("Set your disciplines…" vs "No studios currently welcome your disciplines…").
- ~~**No action from a result tile**~~ **FIXED (#4785)** — see Behaviour above.
- The request action's copy ("Request collaboration" / "Collaboration requested") is English-only, same gap as the rest of this page.
