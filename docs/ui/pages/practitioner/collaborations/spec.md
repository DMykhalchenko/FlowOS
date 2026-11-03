# Practitioner collaborations (`/practitioner/collaborations`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/collaborations` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/CollaborationsPage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | `[Authorize]` (any authenticated) + `PractitionerGateLayout` (redirects only a Draft practitioner with zero disciplines to onboarding — a person with no practitioner profile, e.g. a pure Host, is allowed through). Corrected #2761: this route is **not** RequireRole-Teacher gated. |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — variable-height record rows, container widens to 900px at desktop, stays single-column (no master-detail — page-canon §8 "Tenant-Desktop for a self-contained list/record surface", #4970) |
| **Board** | `canvas/Collaborations.html`, `canvas/CollaborationsEmpty.html`, `canvas/DeskCollaborations.html` (drawn 2026-10-27, #8761; cited only after the owner's approving review) — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | live — resolved (#2325); linked from Settings, invite-created notification trigger shipped; two of its three header links retired into the «Студії» feed cell (#6498) |

## Purpose

The practitioner's own list of studio collaborations across their full lifecycle (Invited → Active/Paused → Ended), with the state-transition actions available at each stage — accept/decline/withdraw an invite, pause/resume/end an active one, vouch for a collaborator. The one route the empty states of `/practitioner/schedule` and `/practitioner/spaces` both point to.

## Entry point — resolved (#2325, ratified by #2315)

This route was **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit), and mixes a time-relevant actionable concern (a pending invite) with ongoing relationship management (pause/resume/end, vouching). Ratified resolution shipped (product steer: reuse the existing Notifications module rather than a bespoke feed item): creating a collaboration invite raises a `NotificationRequest` (`CollaborationClient.InviteAsync`, `src/Web/FlowOS.Web/Practitioner/CollaborationClient.cs`) to alert the invited practitioner, reusing existing delivery infrastructure — the **first cross-module notification trigger in this codebase** (direct Web-composition pattern, mirrors `PractitionerScheduleClient`/#1904). Channel is `Email` with a new `"actor:<guid>"` `RecipientRef` scheme, not `Telegram` — a practitioner isn't a CRM client, so `Telegram`'s client-id-keyed identity binding can't resolve them, and `Email`'s own dispatcher doesn't exist yet either (#1967), so the request rests `Pending`: this records the intent now, full delivery is a forward dependency on #1967. The in-app accept/decline/manage surface **stays this route** — it is now a documented, linked destination (a row/link from the practitioner Settings ring's «Роль і студії» category, `RolesSettingsBody`, gated on holding the Teacher facet — see `../settings/spec.md`), not folded into the Стрічка ring itself. Once #2143 (the Сповіщення settings tab / in-app notification surface) ships, revisit surfacing the pending invite there directly as a next-move item — a forward dependency on #2143, not built now. See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

**Canon-fix claims in this spec's prior pass (filled status pill, ungrouped button stack, raw-GUID studio identity, `role="status"` on the error banner) were already corrected before #2325 — verified directly against the live code, not by this task.** The Behaviour/Discrepancies sections below reflect that verification.

## Way back (#7154)

The page is reached from Settings → Викладач → Контакти («Співпраці» assist row) and used to be a dead end. It now opens with a named toward-parent link **«← Контакти»** (`cl-back`, 44px hit area, the `VenuesPage` «← Налаштування» eyebrow shape) to `/settings?active=teacher-people` — movement toward a named destination, not a «Назад» arrow (page-canon §3). Unconditional: the page is also linked from the feed's assist row, but its parent in the settings tree is «Контакти», and a stable parent beats a browser-history guess. Spec of the row that links here: [`PeopleSettingsBody`](../../../components/PeopleSettingsBody/spec.md) → *Links out*.

## «Написати» on an Active collaboration (#9400 layer 9, board `CollaborationSheet` — the key «Написати»)

An **Active** card carries «Написати» (`Collaborations.Write`, `data-testid="collaboration-write"`) as the first action, before «Призупинити» / «Завершити»: a link to `/me/messages/c/new?space={tenantId}` — a personal chat of the teacher with the space (DEC-397 item 1, D24-I3). Invited, Paused and Ended cards do not carry it: the basis to write is an Active collaboration (a Paused one is the owner's open question, DEC-397 item 3). The link only navigates; the right to write is decided server-side on every send (see `docs/ui/pages/me/messages/spec.md`).

## Component inventory

Entirely hand-rolled: `.cl-card` per collaboration, `.cl-status-pill` status badge (colour+text only, no background), `.cl-btn` primary/secondary/ghost/danger variants grouped on `FlowPlate`, an inline `.cl-end-form` reason-code text input for the destructive "end" flow. No canon components composed for the list/card itself; `FlowPlate` is used for action grouping.

**#6272 (epic #6263) — `.cl-title-group` (title + `.cl-subtitle`).** Component-canon §4b rung 3: the
teacher-feed persistent assist row that links here («Колаборації», `Roles.Collaborations.Title`/
`.Detail`, `SharedResource`) used to carry its own Detail line; that fact — «Керуйте запрошеннями та
співпрацею зі студіями» — matters at the moment of arriving here, not at the moment of choosing the
row, so it moved to this page's own header as a quiet subtitle under `<h1>`. The row keeps only its
title. Wrapped in `.cl-title-group` rather than left a direct child of `.cl-header` so the title and
subtitle stack as ONE flex item beside the header's three link chips, instead of the subtitle becoming
its own wrapping chip. `Roles.Collaborations.Detail` is unchanged — the same key, now read here via
`IStringLocalizer<SharedResource>` instead of the feed row's `AssistRow`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["Collaborations.Loading"]`, `aria-busy="true"` — no skeleton. |
| empty | Title + hint text. **No CTA inside the empty block itself** — a practitioner can't self-initiate a collaboration, it can only be studio-invited (studio → practitioner is the only invite direction the domain models; owner ruling 2026-07-15). The header's «Запросити» invite link (→ the Host-only «Викладачі» browse) is shown **only while the Host facet is active** (#2761): a Host viewing this page can invite a practitioner to their studio, a Teacher viewing the studios that invited *them* cannot. Gated via `ActiveFacetRoles.IsActiveAsync(Host)` per page-canon §1's gate rule — before this, the link rendered unconditionally and a pure Teacher who clicked it fell silently through to «Актуальне» (the Викладачі group is Host-only and a Teacher has no facet that owns it). **#4715** closed the "then what" gap this left for a practitioner with no studio at all: the header's always-visible «Відкрити студію» link (below) sits right beside this empty state, so it isn't a dead end — see the discrepancy note below, now resolved. **#4968** corrected the hint COPY, which until then read «Студії зможуть запросити вас до співпраці, щойно ваш профіль стане активним …» — a precondition every viewer of this page has already satisfied. `PractitionerProfile.Activate()` requires exactly one thing, at least one discipline, and `SettingsPage.SubmitDisciplinesAsync` calls it in the same submit that saves the disciplines, while `PractitionerGateLayout` redirects anyone still lacking them to `/practitioner/settings/disciplines`. So the copy named an external blocker that does not exist, and was meaningless for the pure Host this route deliberately admits (no practitioner profile to activate at all). It now states who initiates instead — the studio sends the invitation — and keeps the second clause that names the #4715 fork. **Still no CTA in the block**: the ruling above is unchanged, and this was a copy fix, not a relaxation of the one-action cap. |
| mutation pending | Per-row `_busyId` disables that row's buttons and swaps the clicked action's label to "Saving…". |
| mutation success | Inline status banner (`role="status"`, green/success styling) + the row's data updates in place from the transition response. |
| mutation failure | Inline banner (**`role="alert"`**, correctly conditional on `_isSuccess`) showing the domain error localized through `DomainErrorLocalizer.Localize(ex.Message)`. |
| destructive confirmation (End) | An inline reason-code form appears under the card (not a bottom-sheet); Confirm is disabled until non-blank, Cancel resets it. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- Loads all of the actor's collaborations regardless of status (no filter/tab by status — Invited, Active, Paused, and Ended collaborations all render in one flat list).
- Action set is status-gated: `Invited` → **Accept/Decline OR Withdraw, by who sent the invitation** (see the #5544 bullet below); `Active` → Pause, End; `Paused` → **Resume only if this side paused it** (see below), End. `Ended` collaborations show a status pill only, no actions. Every status branch groups its buttons on `FlowPlate`.
- **#5544 — an `Invited` row shows one side's move, not both sides'.** This page is the practitioner's, so they are offered **Accept/Decline** on a studio's invitation and **Withdraw** on their own request for space (`/practitioner/find-space`, #4785). All three rendered on every row until DEC-129, which is the disagreement #5505 flagged: the page offered the practitioner a Withdraw the blueprint attributes to the studio. Neither was wrong — they described different directions of the same row, and nothing recorded which one a row was. A row invited before `InitiatedBy` was recorded keeps the old three-button rendering, matching what the aggregate still allows for it. **The other side of a request sent from here lives on the studio's roster** (`docs/ui/pages/practitioner/instructors/spec.md` → *Pending collaboration requests*): the studio answers it there, and building that block is what stops this ruling from stranding #4785's find-space flow.
- **#5544 — a `Paused` row offers Resume only to the side that paused it** (owner ruling, DEC-129 point 3). A pause the other party can lift on arrival is not a pause. When the **studio** paused, this page renders a quiet `.cl-hint` line in the action plate saying so, rather than leaving a silent gap where a key used to be — a missing key reads as a broken row. **End stays on that row**, which is what keeps the asymmetry fair: whoever cannot resume can always leave. A row paused before `PausedBy` was recorded keeps the old rendering.
- **#5544 — Vouching is GONE from this page**, and is not coming back. It is the studio's endorsement, staked on the studio's own Довіра (DEC-020), and it lands in an append-only trust ledger keyed to the **studio's** actor — so the practitioner pressing it here was staking the studio's Довіра on themselves. It now lives on the studio's own roster (`/practitioner/instructors`), beside the End key #5505 put there. The ⭐ badge stays: being vouched for by the studio is exactly what this page should show.
- Every transition (`Accept/Decline/Withdraw/Pause/Resume/End`) round-trips through `RunTransitionAsync`, which sets a page-level `_busyId`/success-or-error message and replaces just that row's DTO in place on success.
- Studio name is rendered as the **real studio name** (`c.TenantName`, batch-resolved once per distinct tenant in `CollaborationClient.GetOwnCollaborationsAsync`, #1911) — falls back to a localized "unknown studio" label only if resolution somehow returns empty.
- Vouching is shown as a **⭐ + «Студія ручається» text badge** beside the status pill — the meaning used to live only in a `title` tooltip, invisible on touch (#6289, component-canon §4b). Still not a canon status dot+text. Read-only since #5544: this page shows that the studio has vouched, never grants it.
- **#4642/#4646 — RETIRED (#6498), not just re-pointed.** The header used to carry two always-visible links beside the conditional «Запросити»: `/practitioner/rent-charges` («Розрахунки», #4642) and the practitioner's own lease surface («Оренда приміщень», #4646, renamed through #5953/#6296 to name the merged «Студії» feed cell's `leases` sub-view directly). #2325 kept this whole page off the ring in the first place, and #6296 (two months later) gave the Teacher facet a real «Студії» feed cell for exactly this adjacent data without revisiting these two links — the owner flagged the resulting duplication directly (team chat, 2026-09-28: «не пойму почему эти кнопки не в фіді 'студії' у вчителя»). Ruling: both move into the `LeasedHalls` (`Оренда приміщень`) sub-view as persistent assist rows (`docs/ui/pages/me/feed/spec.md` → «Оренда приміщень» sub-view, `FeedPage.razor`), and the header stops naming them a second time — see `docs/ui/pages/practitioner/rent-charges/spec.md` and `docs/ui/pages/practitioner/host-leases/spec.md` for the destinations themselves, which are unchanged.
- **#4715** — an always-visible header link, to `/onboarding/host` («Відкрити студію», `role-host` icon) — now the only one of the original three. This is the third fork the acceptance criteria ask this surface to name explicitly: accept an existing collaboration (the list below), accept a host-lease offer (now reached via the feed, above), or host your own (this link) — a practitioner with zero studio affiliation is not left inferring which of the three applies to them. Stays here rather than joining the other two in the feed: opening your own studio is a **Host**-facet action, out of scope for a cell #6296 scoped to TEACHER only. Deliberately **not** placed inside the empty state itself (component-canon.md §"Empty state" caps that at one action) and deliberately **not** added to the feed's empty-state assist barrel, which `docs/ui/components/FlowFeedAssist/spec.md` explicitly closes to role-expansion cards.

## Discrepancies / backlog

- ~~**Empty state has no next-action**~~ **RESOLVED (#4715)** — the header now always carries a path to hosting your own studio, next to the empty block; see the `empty` state row and the #4715 bullet above. `/practitioner/find-space` (join an existing studio) remains a second hop via `/practitioner/settings` → disciplines, not linked directly from here — out of this issue's scope.
- ~~**Raw exception message shown to the user** on any failed transition.~~ **STALE (canon-rot sweep #2449)** — `CollaborationsPage.razor:252-254` runs the caught message through `DomainErrorLocalizer.Localize(ex.Message)`, and all six `StudioCollaboration` error codes have uk/en copy, so the banner shows localized text, not a raw domain message. The cross-reference this bullet carried is also half-false now: `/practitioner/find-space` no longer leaks `ex.Message` either (it shows a fixed generic string); **`/practitioner/trust` is the one page where the raw-message pattern is still live.**
- **#5505 — this page is no longer the only surface that can end a collaboration.** The studio's own
  side now has one, on `/practitioner/instructors` (a linked roster row), which the state machine has
  always allowed («either party», practitioner-first-blueprint §4) and nothing implemented. Two things
  changed here as a result: `End` now carries the acting party (resolved from this viewer's own claims
  by `CollaborationPartyResolver`, exactly as the HTTP endpoint resolves it), and the aggregate refuses
  a caller who is neither party — before this, the collaboration id was the whole authorization on the
  `POST /{id}/end` surface. Ruling and the "what happens to booked classes" answer: DEC-128.
- **#5544 — every transition on this page now carries the acting party, not just `End`.** The other
  five routes on `/api/practitioner/collaborations` (and `grant-poruka`) took the collaboration id
  alone behind a bare `RequireAuthorization()`, so any signed-in identity that could name a
  collaboration could accept, decline, withdraw, pause, resume or endorse it. The page resolves the
  viewer's own party once (`ResolvePartyAsync`) and passes it on every call, so no button here can
  take a transition the aggregate would refuse over the wire. Ruling: DEC-129.
- **The "End" reason-code field is a bare text input**, not the canon `FlowLineField`, and the confirmation is inline rather than the canon bottom-sheet pattern for a consequential/destructive action (component-canon §4a). Not in #2325's scope. **#5505 deliberately did NOT copy this onto the studio's side**: that surface picks a reason from a fixed localized list, because propagating a known-bad field to a new surface is not consistency. This side is unchanged and the discrepancy stands.
- **Vouching badge is an emoji + text, not a canon status dot+text** — same category of drift as the item above; not in #2325's scope.
