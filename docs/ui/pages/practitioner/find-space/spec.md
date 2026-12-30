# Find a studio (`/practitioner/find-space`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/find-space` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/FindSpacePage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Board** | `canvas/FindHall.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Redrawn 03.11 (#9444, boards `FindSpace`, `FindSpaceSheet`, `FindSpaceSentSheet`, `FindSpaceEmpty`, `DeskFindSpace`)

This section is the current shape of the page and **wins over the older sections below wherever they disagree** (the tile grid, the selected-tile dock, the discipline tags and the «Надіслати запит» dock key are gone).

- **Kicker** «Викладання» above the title (the sibling page `/practitioner/collaborations` carries the same one, #13433).
- **Header line** «За вашими напрямами: …» with the link «змінити» (→ `/practitioner/settings/disciplines`). Two flat groups with a count: «Рекомендація» (the space a student recommended, #6771/#6780, pinned first, caption «<ім'я> рекомендує цей простір») and «Простори». A row = a square mark with the logo of the space (its initials when there is none or the file does not load, D52-P7, #13789) · name · the disciplines the space is waiting for.
- **The pill «Запропонувати» proposes at once**: the row reads «запит надіслано» and the command is held by the shell's deferred toast «Запит надіслано · Скасувати» (`ShellNotices.ShowDeferredToast`, D52-R11). It goes when the toast ends; «Скасувати» is the one way it does not. A refusal (`practitioner.collaboration_already_exists`, …) takes the row back to the pill and is shown above the list. A space that has already invited this teacher says «запрошення» (a link to «Співпраця з просторами») and has no pill.
- **A row opens the space's sheet** (`FindSpaceSheet`; the DETAIL of `FlowMasterDetail` (#9444 layer 4b): a right panel beside the list from 768 px (board `DeskFindSpace`), a sheet over it below; its keys are the panel's foot (`FlowPanelActions`) or the sheet's dock, handed over through `ShellDockState`, and a ✕ in the panel's head closes it from 768 px): `Сторінка` (→ `/s/{slug}`) · the main key with a label (aria «Запропонувати співпрацю») — or, once a request is sent, `Сторінка` · `Відкликати` (rose; the initiator's own transition). The recommended space also carries `Відхилити` (#6780): secondary, not rose, and it has no board of its own.
- **Empty**: no disciplines → «Щоб знайти простори, що чекають саме вас, вкажіть свої напрями …» and the one action «Вказати мої напрями».
- **Not on screen yet, no source for them:** «Ведучих N · Залів N» and the locality of a space in the sheet (`SpaceSearchResultDto` carries only the name, slug and welcomed disciplines).

## Purpose

Discovery surface for a teacher **not yet** collaborating with a studio: searches studios whose welcomed disciplines overlap the practitioner's own disciplines, so they can find a place to teach. Distinct from `/practitioner/spaces` (studios already collaborating with).

## Component inventory

Hand-rolled `.fsp-tile` result cards, each with a discipline-chip row (`.disc-tag--<element>`, colour keyed to the discipline's у-сін element via `IDisciplineTaxonomyReader` — same colour-only-signal convention as the canon `DisciplinePicker`, component-canon §2). No `FlowIcon`/empty-state icon on this page (unlike its siblings). **Since #5609** each tile is itself selectable (`role="button"`, `.fsp-tile--selected`) and carries one nested `<a class="fsp-tile-name">` to the studio's public page (`/s/{slug}`, `@onclick:stopPropagation` so opening it does not also select the tile) — the same two-affordance shape `.sh-teacher`/`.pub-fd-row` use elsewhere on the public surfaces (a row is both a link and, independently, a selectable unit).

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
- Otherwise searches `DiscoverClient.SearchSpacesAsync` by the practitioner's discipline names and renders one tile per matched studio, each tile's discipline chips restricted to `space.DisciplinesWelcomed` (the studio's welcomed set, not the practitioner's own). It also loads `CollaborationClient.GetOwnCollaborationsAsync` and seeds a tenant-keyed dictionary of this practitioner's own, still-`Invited`, `InitiatedBy: Practitioner` requests — the **sent state is a read of the aggregate, not page-local memory**, so it survives a reload (#5609; before this it reset to "not sent" on every navigation away and back, `practitioner.collaboration_already_exists` on the next attempt included).
- **A practitioner who also hosts a studio never sees that studio as a result tile** (#5744): the page filters it out of `SearchSpacesAsync`'s results by comparing each tile's tenant id against `CollaborationPartyResolver.From(user).TenantId` — the same Host-role-gated tenant identity `ProposeAsync`/`WithdrawAsync` already resolve for the caller. This is a UI convenience, not the invariant itself: `StudioCollaboration.Invite` independently refuses `studio_collaboration.cannot_be_own_studio` whenever the caller's own actor id and Host tenant id are exactly the pair a collaboration would carry, from either initiating side (a practitioner asking their own studio, or a host inviting their own practitioner actor onto their own roster) — so the filter only prevents offering a tile that would always be refused; it does not gate anything on its own.
- A tile's name is a link to the studio's public page (`/s/{slug}`, #5609 item 1) — independent of everything below.
- **Tapping the tile itself selects it** (`role="button"`, keyboard-activatable, `.fsp-tile--selected`); tapping again, or the dock's Close key, deselects. Selecting a tile morphs the contextual nav-dock (`ShellDockState`, `FlowDock` §3) the same way `EventDetail`/`HostLeaseDetail` do — **the propose/withdraw action lives on the dock, not on the tile** (#5609 item 2, owner ruling 2026-09-14: a tile-select→dock morph, not a per-tile button and not a dock action on the anonymous `/s/{slug}` public page).
  - No sent request for that studio → the dock's primary key is **Request collaboration**, calling the same `InviteCollaborationCommand` a host uses to invite a practitioner (`CollaborationClient.InviteAsync`), but with the *viewing* practitioner's own actor/profile id and the tile's tenant id — its `practitioner.collaboration_already_exists` guard is reused as-is. **Since #5544 the handler DOES record which side initiated** — the request carries this practitioner's own identities, and the aggregate resolves them into `InitiatedBy`, which is what makes a request from here answerable by the studio and withdrawable only by the practitioner who sent it (DEC-129). A domain refusal (e.g. a request already live) is shown inline on the tile (`role="alert"`), not swallowed. On success the tile switches to the sent state below and the dock key switches to Withdraw.
  - A sent request → the tile carries **"Requested `<date>`"** (`StudioCollaboration.InvitedAt`, #5609 item 3) and the dock's primary key is **Withdraw proposal**, calling `StudioCollaboration.Withdraw` (`ICollaborationClient.WithdrawAsync`, shipped #5544/domain-tested already) with the *viewing* practitioner's own identities — the aggregate itself refuses a caller who is not the request's own initiator (#5609 item 4). On success the tile returns to the unsent state.

## «Рекомендована студія» — where a student's recommendation lands (#6771, canon #6778)

A student who follows both this practitioner and a studio may recommend that studio to the practitioner (`CollaborationRecommendation`, direction `StudioToPractitioner`, TRC-COLLAB-RECOMMEND-001). The practitioner is told by notification (#6777) — **there is no inbox** — and the notification's link lands **here**, on the page that already offers «Запросити співпрацю». The recommender's own side is specified in [`PractitionerDetail`](../../../components/PractitionerDetail/spec.md) → *«Порадити»*; mockup: the **«Рекомендація»** state of `./mockup.html`.

**No new component.** The recommended studio is an ordinary `.fsp-tile`; the action is the dock key the page already has; «Відхилити» is one more dock key.

- **Pinned and pre-selected.** When the link carries a recommendation that is still **Open** and addressed to this practitioner, that studio's tile is **first in the list and already selected** (the existing `.fsp-tile--selected` → dock morph). It is pinned **even when its welcomed disciplines do not overlap the practitioner's own** and so it would not appear in the search at all — the recommendation is the reason it is shown, and dropping it would make a notification lead to a page that does not contain what it announced. A pinned tile that is also a search result is not shown twice.
- **The tile carries the recommendation**, as a read-only line under the studio's name and disciplines: **«\<Ім'я Прізвище\> рекомендує цю студію»** (the recommender's name resolved at render time from their `PlatformActorId`, never a snapshot), the note as a quote when there is one, and «Надіслано \<date\>».
- **Dock.** The selected tile's own keys are unchanged — «Запросити співпрацю» / «Відкликати пропозицію» — plus **«Відхилити»**: secondary, not `Danger` (it deletes nothing and takes no confirmation), pressed once. Pressing it removes the recommendation line and the pinned tile (unless the studio is also a search result, in which case it stays as an ordinary tile) and shows a transient «Рекомендацію відхилено.»; the recommender is not told.
- **Acting on it needs no new code path.** «Запросити співпрацю» is the existing `InviteCollaborationCommand`; the recommendation closes by itself once the collaboration exists (`Superseded`, #6776).
- **Degrades to the plain page** — no pinned tile, no line, no «Відхилити» — when the recommendation is not Open or not addressed to the viewer (a stale or foreign link). The page does not say why.

**The link (#6780):** `/practitioner/find-space?recommendation=<id>` — one query value, read by the page and resolved for the viewer through `GetRecommendationForRecipientQuery` (Open, not past its lifetime, addressed to this practitioner; anything else is the plain page). The pin works with no disciplines configured yet. A studio that is **not** also a search result is pinned from the recommendation's own facts, so its tile carries the name only — no public-page link and no welcomed-discipline chips, because the search read that supplies them did not return it.

## Discrepancies / backlog

- **Result tiles are cards** (`.fsp-tile`) — same component-canon §0 law-3 gap as `/practitioner/spaces`. Selecting a tile no longer grows a second bordered-card CTA inside it (the action moved to the dock, #5609), but the tile itself is still a card and does not itself flatten the gap.
- ~~**Raw exception message shown to the user** on error (`@_error` = `ex.Message` verbatim).~~ **STALE (canon-rot sweep #2449)** — `FindSpacePage.razor:104-107` catches the `InvalidOperationException` and sets a fixed generic string ("Something went wrong while searching for studios. Please try again."); no `ex.Message` reaches the page. *(The copy is still English-only, and the error panel is still not canon-shaped — but that is a different, smaller finding than a domain-message leak.)*
- ~~**"No disciplines" and "zero matches" share one empty message.**~~ **STALE (#2449)** — `:38-45` branches on `_noDisciplinesConfigured` into two distinct messages ("Set your disciplines…" vs "No studios currently welcome your disciplines…").
- ~~**No action from a result tile**~~ **FIXED (#4785)**, moved from the tile to the dock (#5609) — see Behaviour above.
- ~~**The request action's copy is English-only.**~~ **STALE** — every `FindSpace.*` key (this page's own error/empty copy included) carries a `uk` translation in `AdminResource.uk.resx`; the request/dock/sent copy added by #5609 does too.
- ~~**The domain refusal text was surfaced verbatim** (`ex.Message`, e.g. `practitioner.collaboration_already_exists`) — a shared, page-independent gap (domain error keys carried no localization anywhere yet).~~ **FIXED (#5744)** — `ProposeAsync`/`WithdrawAsync` now show `DomainErrorLocalizer.Localize(ex.Message)`, the same pattern `InstructorsPage` already used for the reverse (host-initiated) direction.
- ~~**A sent proposal does not yet appear in the practitioner's own feed**~~ **FIXED (#5655)** — it has its own cell now, «Запити» (teacher facet), carrying the still-`Invited`, `InitiatedBy: Practitioner` requests as non-time rows with a withdraw dock key of their own. See [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Запити» and [`CollaborationRequestDetail`](../../../components/CollaborationRequestDetail/spec.md). The tile's own sent/withdraw state above is unchanged — the two surfaces read the same aggregate and say the same thing in the same words.

## The head stays, the rows scroll (#9462, page-canon §2)

A list page on the shared mechanism: the title, the notice and the line of the teacher's disciplines stay under the app header; «Рекомендація» and «Простори» are the one scroller. The page root carries `flow-list-page` around the master-detail of the space's panel. The column keeps the position it had (title at 32 / 86 on a phone, 94 from 768).
