# Practitioner collaborations (`/practitioner/collaborations`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/collaborations` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/CollaborationsPage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | live — resolved (#2325); linked from Settings, invite-created notification trigger shipped |

## Purpose

The practitioner's own list of studio collaborations across their full lifecycle (Invited → Active/Paused → Ended), with the state-transition actions available at each stage — accept/decline/withdraw an invite, pause/resume/end an active one, grant Poruka. The one route the empty states of `/practitioner/schedule` and `/practitioner/spaces` both point to.

## Entry point — resolved (#2325, ratified by #2315)

This route was **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit), and mixes a time-relevant actionable concern (a pending invite) with ongoing relationship management (pause/resume/end, grant Poruka). Ratified resolution shipped (product steer: reuse the existing Notifications module rather than a bespoke feed item): creating a collaboration invite raises a `NotificationRequest` (`CollaborationClient.InviteAsync`, `src/Web/FlowOS.Web/Practitioner/CollaborationClient.cs`) to alert the invited practitioner, reusing existing delivery infrastructure — the **first cross-module notification trigger in this codebase** (direct Web-composition pattern, mirrors `PractitionerScheduleClient`/#1904). Channel is `Email` with a new `"actor:<guid>"` `RecipientRef` scheme, not `Telegram` — a practitioner isn't a CRM client, so `Telegram`'s client-id-keyed identity binding can't resolve them, and `Email`'s own dispatcher doesn't exist yet either (#1967), so the request rests `Pending`: this records the intent now, full delivery is a forward dependency on #1967. The in-app accept/decline/manage surface **stays this route** — it is now a documented, linked destination (a row/link from the practitioner Settings ring's «Роль і студії» category, `RolesSettingsBody`, gated on holding the Teacher facet — see `../settings/spec.md`), not folded into the Стрічка ring itself. Once #2143 (the Сповіщення settings tab / in-app notification surface) ships, revisit surfacing the pending invite there directly as a next-move item — a forward dependency on #2143, not built now. See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

**Canon-fix claims in this spec's prior pass (filled status pill, ungrouped button stack, raw-GUID studio identity, `role="status"` on the error banner) were already corrected before #2325 — verified directly against the live code, not by this task.** The Behaviour/Discrepancies sections below reflect that verification.

## Component inventory

Entirely hand-rolled: `.cl-card` per collaboration, `.cl-status-pill` status badge (colour+text only, no background), `.cl-btn` primary/secondary/ghost/danger variants grouped on `FlowPlate`, an inline `.cl-end-form` reason-code text input for the destructive "end" flow. No canon components composed for the list/card itself; `FlowPlate` is used for action grouping.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["Collaborations.Loading"]`, `aria-busy="true"` — no skeleton. |
| empty | Title + hint text — **no CTA/link out** (unlike the empty states on `/practitioner/schedule` and `/practitioner/spaces`, which both link back *to this page*; this page's own empty state is a dead end since a practitioner can't self-initiate a collaboration — it can only be studio-invited). |
| mutation pending | Per-row `_busyId` disables that row's buttons and swaps the clicked action's label to "Saving…". |
| mutation success | Inline status banner (`role="status"`, green/success styling) + the row's data updates in place from the transition response. |
| mutation failure | Inline banner (**`role="alert"`**, correctly conditional on `_isSuccess`) showing the domain error localized through `DomainErrorLocalizer.Localize(ex.Message)`. |
| destructive confirmation (End) | An inline reason-code form appears under the card (not a bottom-sheet); Confirm is disabled until non-blank, Cancel resets it. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- Loads all of the actor's collaborations regardless of status (no filter/tab by status — Invited, Active, Paused, and Ended collaborations all render in one flat list).
- Action set is status-gated: `Invited` → Accept/Decline/Withdraw; `Active` → Pause, conditionally Grant Poruka (only if not already granted), End; `Paused` → Resume, End. `Ended` collaborations show a status pill only, no actions. Every status branch groups its buttons on `FlowPlate`.
- Every transition (`Accept/Decline/Withdraw/Pause/Resume/End/GrantPoruka`) round-trips through `RunTransitionAsync`, which sets a page-level `_busyId`/success-or-error message and replaces just that row's DTO in place on success.
- Studio name is rendered as the **real studio name** (`c.TenantName`, batch-resolved once per distinct tenant in `CollaborationClient.GetOwnCollaborationsAsync`, #1911) — falls back to a localized "unknown studio" label only if resolution somehow returns empty.
- Poruka is shown as a **⭐ emoji badge** with a `title` tooltip, not a canon status dot+text — unchanged by #2325, not in that task's scope.

## Discrepancies / backlog

- **Empty state has no next-action** — the practitioner has nothing to do here but wait for an invite; worth confirming with the domain owner whether that's truly the intended UX or whether a "find a studio" pointer to `/practitioner/find-space` belongs here too. Not in #2325's scope.
- ~~**Raw exception message shown to the user** on any failed transition.~~ **STALE (canon-rot sweep #2449)** — `CollaborationsPage.razor:252-254` runs the caught message through `DomainErrorLocalizer.Localize(ex.Message)`, and all six `StudioCollaboration` error codes have uk/en copy, so the banner shows localized text, not a raw domain message. The cross-reference this bullet carried is also half-false now: `/practitioner/find-space` no longer leaks `ex.Message` either (it shows a fixed generic string); **`/practitioner/trust` is the one page where the raw-message pattern is still live.**
- **The "End" reason-code field is a bare text input**, not the canon `FlowLineField`, and the confirmation is inline rather than the canon bottom-sheet pattern for a consequential/destructive action (component-canon §4a). Not in #2325's scope.
- **Poruka badge is an emoji, not a canon status dot+text** — same category of drift as the item above; not in #2325's scope.
