# Instructors roster (`/practitioner/instructors`) — page spec

Trace ID: TRC-UI-PRACTITIONER-INSTRUCTORS-001

## Purpose

**The teachers a studio owns** — a «студійний інструктор» is a teacher *without* a platform account, just a
display name the studio is responsible for (#1414, `StudioInstructor`). This page is the **roster**: the durable
place a practitioner sees the instructors they have created and adds more.

It exists because creation was previously **invisible**. The §4a create surface (`/practitioner/instructors/new`)
persisted the instructor correctly but then navigated to `/practitioner/venues`, which lists **spaces only** — so a
successfully-created instructor appeared nowhere and «нічого не сталося» was the rational read (#3335, verified by a
live repro: the row was written every time). This roster is the missing "it appears in the instructor list" the
create flow always assumed.

## Archetype — a practitioner management route, sibling to Venues

This is a **management list**, which canon normally folds into a feed cell (`page-canon.md` §6). It is a **dedicated
route** for the same reason `/practitioner/venues` is: it is the practitioner facet's own management surface for a
set of studio-owned entities, with a `/new` create sub-route, and it is the create flow's landing. Instructors ↔
spaces are the exact sibling pair — «Простори» and «Інструктори» are the two things a studio authors on the
practitioner facet. It is not a `/admin/*` operational table and carries no toolbar / bespoke row-action language.
Owner decision 2026-07-28 (#3335): dedicated `/practitioner/instructors` page (not a feed cell, not on Venues).

## Component inventory

- **Hero** — serif title «Інструктори» + one-line subtitle, with a single primary «Додати» pill (top-right on
  desktop, thumb-reachable on mobile) → `/practitioner/instructors/new`.
- **List** — one hairline-free plate row per instructor: the display name, and a leading avatar image when
  `AvatarUrl` is set (#3336) or the same person glyph as before when it is not. There is still **no rename**
  — the aggregate exposes no update command for `DisplayName`/`AvatarUrl`, so no edit affordance exists
  (see the behaviour half of the diagram-remind gate — a class diagram shows a type *has* a method, never
  that a screen may *offer* an action the aggregate refuses).
- **Row delete (#4750)** — a scoped exception to DEC #3335's no-delete stance: an **unlinked** row (no
  `LinkedActorId`) shows a trailing delete affordance; a **linked** row shows none, because that row is a
  real, consented person (DEC-032) and the aggregate's own `MarkDeleted` refuses it — the row action must
  match the domain guard, not merely hide a button that would throw. Deleting opens the canon
  confirm-before-destructive `<dialog>` (component-canon §4/§10, `TelegramSettingsBody`'s convention — a
  permanent removal earns the dialog, not an inline two-press warning). A row still referenced by a
  `ScheduleSlot`/`RecurringSchedule` also refuses (`scheduling.instructor_delete_referenced`) — surfaced as
  an inline error on the roster, not a crash; the client cannot pre-check this cheaply, so the action is
  offered and may still fail server-side.
- **Empty state** — message + an «Додати інструктора» CTA.
- **Loading** — two skeleton rows matching final row height (zero layout shift).

## Create form (`/practitioner/instructors/new`)

Single line-field (Name, required) plus, since #3336, an optional **avatar** upload: `FlowUpload`
(`CropShape.Square`), same control and crop step Venues' hall photo uses. **Set-once-at-creation only** —
the aggregate exposes no update command (see above), so there is deliberately no edit affordance for it
either; a person is created with or without a face and that is final until a rename/update command exists
to change it. No avatar picked = the instructor is created with `AvatarUrl: null`, rendering the roster's
person-glyph placeholder — unchanged from before #3336.

## Behaviour

- Loads the tenant roster via `IStudioInstructorClient.GetInstructorsAsync` (tenant resolved from the auth claim,
  same as VenuesPage). No tenant → the practitioner facet is not active; the page shows its empty state rather than
  a raw error (the create surface itself gates on tenant with a forbidden panel).
- «Додати» → `/practitioner/instructors/new`. On successful create, the create page navigates **back here** (not to
  `/practitioner/venues`), so the new instructor is the first thing seen — closing the #3335 loop.

## Required states (page-canon §8)

| State | Rendering |
|-------|-----------|
| Loading | two `.ins-skel` pulse rows |
| Empty | centred message + «Додати інструктора» CTA |
| Populated | `.ins-list` of `.ins-card` name rows |
| No tenant | empty state (no crash, no raw GUID) |

## Traceability

- Aggregate: `StudioInstructor` (`domain:scheduling`), created via `CreateStudioInstructorCommand` (#1414),
  deleted (unlinked + unreferenced only) via `DeleteStudioInstructorCommand` (#4750).
- Closes the visibility gap in #3335. Entry points: create-success landing + the Venues «Інструктори» link.
