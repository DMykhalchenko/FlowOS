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
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The practitioner's own list of studio collaborations across their full lifecycle (Invited → Active/Paused → Ended), with the state-transition actions available at each stage — accept/decline/withdraw an invite, pause/resume/end an active one, grant Poruka. The one route the empty states of `/practitioner/schedule` and `/practitioner/spaces` both point to.

## Entry point (target — #2315 canon decision, not yet built)

This route is **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit), and mixes a time-relevant actionable concern (a pending invite) with ongoing relationship management (pause/resume/end, grant Poruka). Ratified resolution (product steer: reuse the existing Notifications module rather than a bespoke feed item): creating a collaboration invite raises a `NotificationRequest` to alert the invited practitioner, reusing existing delivery infrastructure. The in-app accept/decline/manage surface **stays this route** — it becomes a documented, linked destination (a row/link from the practitioner Settings ring's «Роль і студії» category — confirmed live-wired, `RolesSettingsBody`, per `../settings/spec.md`), not folded into the Стрічка ring itself. Once #2143 (the Сповіщення settings tab / in-app notification surface) ships, revisit surfacing the pending invite there directly as a next-move item — a forward dependency on #2143, not built now. Tracked as **#2325**, which also folds in this spec's canon fixes below (status colour+text not a filled pill, grouped `FlowPlate` actions not a button stack, real/anonymised studio identity not a raw GUID fragment, `role="alert"` on the error banner). See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

Entirely hand-rolled: `.cl-card` per collaboration, `.cl-status-pill` status badge, `.cl-btn` primary/secondary/ghost/danger variants, an inline `.cl-end-form` reason-code text input for the destructive "end" flow. No canon components composed.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text `@Localizer["Collaborations.Loading"]`, `aria-busy="true"` — no skeleton. |
| empty | Title + hint text — **no CTA/link out** (unlike the empty states on `/practitioner/schedule` and `/practitioner/spaces`, which both link back *to this page*; this page's own empty state is a dead end since a practitioner can't self-initiate a collaboration — it can only be studio-invited). |
| mutation pending | Per-row `_busyId` disables that row's buttons and swaps the clicked action's label to "Saving…". |
| mutation success | Inline status banner (`role="status"`, green/success styling) + the row's data updates in place from the transition response. |
| mutation failure | Inline banner (`role="status"` — **not `role="alert"`**, an accessibility mismatch for an error message) showing `InvalidOperationException.Message` verbatim. |
| destructive confirmation (End) | An inline reason-code form appears under the card (not a bottom-sheet); Confirm is disabled until non-blank, Cancel resets it. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |
| unauthenticated actor | Silent `NavigationManager.NavigateTo("/")` if the actor id can't be resolved. |

## Behaviour

- Loads all of the actor's collaborations regardless of status (no filter/tab by status — Invited, Active, Paused, and Ended collaborations all render in one flat list).
- Action set is status-gated: `Invited` → Accept/Decline/Withdraw; `Active` → Pause, conditionally Grant Poruka (only if not already granted), End; `Paused` → Resume, End. `Ended` collaborations show a status pill only, no actions.
- Every transition (`Accept/Decline/Withdraw/Pause/Resume/End/GrantPoruka`) round-trips through `RunTransitionAsync`, which sets a page-level `_busyId`/success-or-error message and replaces just that row's DTO in place on success.
- Studio name is rendered as **the first 8 characters of the raw tenant GUID** (`c.TenantId.ToString()[..8]`) — not even the anonymised letter scheme used by `/practitioner/schedule` and `/practitioner/spaces`, and not the real studio name either.
- Poruka is shown as a **⭐ emoji badge** with a `title` tooltip, not a canon status dot+text.

## Discrepancies / backlog

- **Status rendered as a filled pill** (`.cl-status-pill--<status>`) — component-canon §4 is explicit: *"No pill background (no подложка). Status = colour and dot/text, never colour alone."* This is a direct violation, distinct from (and in addition to) the numeric-trust violation found on `/practitioner/trust`.
- **Cards + stacked per-row action buttons** — `.cl-card` violates component-canon §0 law 3 (no boxes for lists); the up-to-three buttons per row (Pause / Grant Poruka / End) are an ungrouped button stack, which component-canon §4 "Grouped actions" explicitly forbids — this belongs on a `FlowPlate` or resolved to one primary + an overflow sheet.
- **Studio identity is a raw GUID fragment** (`[..8]`) — worse than the sibling pages' letter labels; on a page whose entire job is managing per-studio relationships, this is the least legible of the three variants seen in this facet (letter / GUID-fragment / — see `/practitioner/schedule`, `/practitioner/spaces`).
- **Empty state has no next-action** — the practitioner has nothing to do here but wait for an invite; worth confirming with the domain owner whether that's truly the intended UX or whether a "find a studio" pointer to `/practitioner/find-space` belongs here too.
- **Error banner uses `role="status"`, not `role="alert"`** — a real accessibility bug; error text needs assertive announcement.
- **Raw exception message shown to the user** on any failed transition — the same pattern already flagged on `/practitioner/find-space` and `/practitioner/trust`.
- **The "End" reason-code field is a bare text input**, not the canon `FlowLineField`, and the confirmation is inline rather than the canon bottom-sheet pattern for a consequential/destructive action (component-canon §4a).
