# Manage a venue-less event (`/practitioner/events/{SlotId}/edit`) — page spec

Trace ID: TRC-004, TRC-005

| field | value |
|---|---|
| **Route** | `/practitioner/events/{SlotId:guid}/edit` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/EditVenuelessEventPage.razor` |
| **Layout** | PractitionerGateLayout (folder default, `Components/Pages/Practitioner/_Imports.razor`) |
| **Auth** | `AuthorizationPolicies.Practitioner` |
| **Archetype** | Form (component-canon §4a — flat line-fields + bottom action dock) |
| **Board** | `canvas/EditOverview.html`, `canvas/EditWhen.html`, `canvas/EventPayLocked.html`, `canvas/EventDesk.html`, `canvas/Subst.html`, `canvas/SubstReq.html`, `canvas/EventStudentActions.html`, `canvas/EventMoveStudent.html`, `canvas/ScnBook.html`, `canvas/ScnCancel.html`, `canvas/ScnNotify.html`, `canvas/ScnWarn.html` — via [`board-index.md`](../../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | component-canon §4a |
| **Status** | new (#6523) |

## Purpose

Part 2 of #6523. `EventDetail`'s «Редагувати» key, offered to a venue-less slot's own owning
practitioner (`EventDetail.razor`'s `_ownsVenuelessSlot`, sourced from `SlotOwner.Practitioner` —
`InstructorActorId` is always null for a venue-less slot, so it cannot serve as the ownership signal
there), had nowhere to navigate: `/admin/schedule/{id}/edit` (`CreateSlotPage.razor`) sets
`State = Forbidden` whenever `_tenantId is null`, unconditionally, with no branch for "no tenant, but
I am this slot's own owner" — the practitioner met the identical wall a stranger would. This page is
that destination: view, edit, and cancel a venue-less event, by its own owning practitioner only.

## Why a NEW page, not a widened `/admin/schedule/{id}/edit`

Same reasoning `docs/ui/pages/practitioner/events/new/spec.md` already gives for the CREATE side, applied
to edit: `CreateSlotPage.razor`'s edit route is tenant-scoped top to bottom (`_tenantId` resolved from
a tenant-membership claim, `GetSlotForEditAsync`/`UpdateSlotAsync` both take a non-nullable `TenantId`,
the «Учасники» accordion is `FlowClientPicker`-over-CRM, the availability/instructor-reassignment
guards are tenant-scoped by shape) — none of which a venue-less slot has. Branching that ~1700-line
form's `State`/`CanSave`/submit path on "is there a tenant" would double most of its conditionals for
a caller needing a strict subset of its fields; a sibling page reusing the same §4a shell is the
smaller, more legible change, exactly as ratified for `/practitioner/events/new` (#6479).

## Component inventory

`FlowCreatePanel` (title = the slot's own `Title`, **editable in the header — `TitleEditable`, #6650**; subtitle «Редагування»; parent link → `/practitioner/events/new`'s
own return destination, `/calendar`) · `EditForm` + `DataAnnotationsValidator` ·
`OptionPicker<string>` (Дисципліна) · [`EventTimingFields`](../../../../../components/EventTimingFields/spec.md) (Дата · Початок | Тривалість, #6650) ·
`FlowLineField` (Адреса — read-only —, Місткість, Ціна) · `FlowFieldRow` (Місткість/Ціна two-up) · `FlowTextarea`
(Опис, optional) · the same `.flow-confirm` cancel-with-reason step `CreateSlotPage.razor`'s own
«Скасувати подію» dock key already opens (component-canon's detail-sheet family reuses one grammar for
a destructive confirm — this page reuses the identical markup/localizer keys rather than a second
copy: `EditSlot.CancelEvent`/`EditSlot.CancelConfirm`/`EditSlot.CancelEventConfirmAction`, already in
`AdminResource`).

## Field set — the persisted subset of the create form's own fields

| Field | Editable | Source |
|---|---|---|
| Дисципліна | yes | `SlotEditDto.Discipline`, same `OptionPicker` + own-profile-first fallback the create page uses |
| Назва | yes | `SlotEditDto.Title`, edited **in the panel header** (no separate «Назва» line-field, #6650); does not follow Дисципліна — a saved name is a decision already made |
| Дата · Початок · Тривалість | yes | `SlotEditDto.StartUtc`/`EndUtc` (Тривалість is read off their distance; a length that is not a standard chip stays as its own selected chip); refused by the domain once the class has begun (`schedule.slot_already_started`, unchanged range excepted — `ScheduleSlot.UpdateTimeRange`'s own no-op rule) |
| Місткість | yes | `SlotEditDto.Capacity` |
| Ціна | yes | `SlotEditDto.PriceKopecks` |
| Опис | yes | `SlotEditDto.Description` |

**Адреса is on this page READ-ONLY (#6538).** `ScheduleSlot.Location` now persists the address typed on
`/practitioner/events/new` (nullable, ≤200 — the create form's own cap; migration `AddScheduleSlotLocation`),
and `SlotEditDto.Location` carries it to a disabled `FlowLineField` after the timing block (the create form's Адреса position, #6650) with the hint «Адресу не
можна змінити після збереження події…». It is locked because booked participants travel to it; a wrong
address is fixed by cancelling and re-creating the event. The row renders **only when a Location is
stored** — a slot that predates the column has none, and an empty disabled field would read as a bug.
`GeoLocation` is not surfaced (no map on this page) and is equally immutable: `UpdateVenuelessSlotAsync`
has never accepted either.

**Booked-participant notification (#6538): no hint.** The create-page-family «N учнів записані — зміна
сповістить» hint is not carried: the tenant-scoped edit page can notify because a tenant booking has a
delivery channel; a venue-less booking has none wired (same reasoning as the cancel confirm's missing
notify control, above), so the hint would promise something that does not happen.

**Also out of scope, matching the create page's own exclusions**: Обкладинка (cover image — same
missing upload path the create page's own spec names), GeoCoordinates (no map on this page), Учасники (no CRM/booking machinery wired for venue-less yet, `EventDetail.razor`'s own
`#6523` dock comment states the same boundary for the view surface).

## Behaviour

- On param-set: resolves the actor (`FlowClaimTypes.PlatformActorId`); no actor → the claim-missing
  case, a distinct silent `NavigationManager.NavigateTo("/")` (matches every other Practitioner-gated
  page's convention for "not signed in as a practitioner at all").
- Loads via `IScheduleAdminClient.GetVenuelessSlotForEditAsync(actorId, SlotId)`. **Null is NOT the
  claim-missing case** — it is "this slot doesn't exist, or isn't yours" (the two collapse to one
  answer server-side, `GetSlotForEditQuery`'s own null-tenant branch, matching
  `EditPlatformContentPage.razor`'s established pattern) — and renders a distinct NotFound panel
  (`flow-state-panel`), never a silent redirect: unlike the claim-missing case there IS something to
  tell the person (the link they followed does not lead anywhere for them), matching page-canon §8's
  distinct-states rule.
- Client-side guard rejects an end time at or before start, a non-positive capacity, and a blank
  Назва/Дисципліна, before calling the API — same "every miss reported by attempting save" rule the
  create page states (#3650).
- Save calls `IScheduleAdminClient.UpdateVenuelessSlotAsync(actorId, SlotId, ...)`. Ownership is
  re-checked server-side on every save (`UpdateScheduleSlotCommand`'s own null-tenant branch), not
  only at load — the same discipline `EditPlatformContentPage`'s mutations already hold to.
- «Скасувати подію» dock key (Danger) opens the two-step confirm-with-reason
  (`CreateSlotPage.razor`'s own shape, scaled to this page's simpler state) → calls
  `IScheduleAdminClient.CancelVenuelessSlotAsync(actorId, SlotId, reasonCode)`. **No "notify" control** —
  matches `EventDetail/spec.md`'s #3683 ruling (a notify control needs a real delivery channel to mean
  anything; none exists for a venue-less booking's participants today, since Part 3's booking door has
  no notification wiring either). Withheld once the class has begun (`ScheduleSlot.Cancel`'s own
  `schedule.slot_already_started` guard) — the dock key is hidden past `StartUtc`, matching
  `CreateSlotPage.razor`'s own `#3230` gate on the tenant-scoped page.
- On success (save or cancel), navigates to `/calendar` (#6577).
- On domain refusal, the message renders inline via `DomainErrorLocalizer`, same pattern as every
  other Scheduling mutation surface.

## Entry point

`EventDetail.razor`'s «Редагувати» dock key, offered to `_ownsVenuelessSlot` before the class begins
(`EventDetail.razor`'s `RefreshDock`, null-tenant branch, #6523 Part 1). Not reachable from anywhere
else — there is no list/index of a practitioner's own venue-less events with a per-row edit
affordance (`/practitioner/schedule` is read-only and informational, per its own component comment);
reaching this page always means arriving via a specific event's own detail first.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | the OptionPicker's own loading affordance, same as the create page — the required cluster does not render until the slot AND the discipline options both resolve |
| not-found / not-yours | a `flow-state-panel` — «Подію не знайдено» — no edit affordance, no dock action beyond a link back to `/calendar` |
| validation failure | `DataAnnotationsValidator` + per-field `ValidationMessage` (Початок/Кінець) plus the create page's own custom checks (Дисципліна, end-before-start, non-positive capacity) |
| mutation pending | dock's confirm key swaps label to "Збереження…" and disables, matching the create page's "Створення…" convention |
| mutation failure | `DomainErrorLocalizer`-localized domain errors; unexpected errors fall back to the generic message |
| cancel confirmation | the shared `.flow-confirm` two-step (reason required before the danger confirm enables — same gate `EventDetail/spec.md`'s own cancel step states for the tenant-scoped case) |
| unauthenticated / non-practitioner actor | silent `NavigateTo("/")` — distinct from not-found (see Behaviour) |

## Discrepancies / open questions

- No cover-image editing (matches the create page's own scope-out).
- No participant list/roster on this page — `EventDetail`'s own dock offers nothing for it yet either
  (Part 1 of #6523); adding one is a later Feature once the booking/attendance machinery for venue-less
  events exists.

## Traceability

- Aggregate: `ScheduleSlot` (`domain:scheduling`). `UpdateDetails`/`UpdateTimeRange` unchanged in
  shape; `UpdateDetails`'s own tenant-required guard narrowed from "refuses any venue-less edit" to
  "refuses only a hall assignment with no tenant" (mirroring `CreateCore`'s existing guard, #6523) —
  this is what makes an edit call on a venue-less slot possible at all. `Cancel` needed no domain
  change; it never carried a tenant guard.
- Application: `GetSlotForEditQuery`/`UpdateScheduleSlotCommand`/`CancelSlotCommand`, each widened to
  a nullable `TenantId` with a `RequestingActorId`-checked null-tenant branch (#6523) — the same
  aggregate operations the tenant-scoped `/admin/schedule/{id}/edit` page uses, not a second command
  family, mirroring how `CreateVenuelessSlotAsync` already reuses `CreateScheduleSlotCommand`.
- Web client: `IScheduleAdminClient.GetVenuelessSlotForEditAsync`/`UpdateVenuelessSlotAsync`/
  `CancelVenuelessSlotAsync` — siblings to the tenant-scoped methods, matching
  `CreateVenuelessSlotAsync`'s own precedent (a sibling method, not a widened overload — see "Why a
  NEW page" above for the matching reasoning on the page side).


## #7170 — group order

The persisted fields follow the shared order (canon `component-canon.md` §4a-event): Дисципліна → timing → read-only Адреса → Місткість, Ціна → Опис, with **no group captions** (#7208 removed them on the create and edit forms alike). Формат is create-only (INV-SCH-011), so it is not drawn here and no Pro marker applies.

## «Дублювати заняття» (#8251)

Board `EditOverviewClone`: the way to a copy lives inside «Змінити» — a row at the foot of the form, «Дублювати заняття / нове з тими ж налаштуваннями» (`EventDuplicateRow`), going to `/practitioner/events/new?from=<SlotId>` without saving this edit. It replaces the dock key on `EventDetail` (kept there only for a class that has begun).

## A class in a rented hall (#11698)

The page also opens for the owner of a class held in a rented hall, and for her draft that plans one (`GetSlotForEditQuery` answers the slot's practitioner owner). The overview's «Де» row names «hall · space» and has no «Змінити»: the update leaves the hall as it is, and a new time must be inside what she rents (D52-X46, `schedule.no_lease_for_hall`). The flat form offers no booking link for such a class (that door is a class with no studio's). The new-time mode of a class moved after an alarm does not answer it (#11718).

## «Обрати новий час» — the date-and-time mode of the edit form (#7347, DEC-385)

A class moved after an alarm waits for its host to choose the new time (`ScheduleSlotStatus.MovedPending`). By the owner's ruling of 2026-10-28 there is **no second surface for it: this form, in a date-and-time mode** — `?newTime=1` on this route, opened by the key «Обрати новий час» of the class sheet, of `EventDetail` and of the «Потребує дії» item. Boards: `EditWhenMoved` (the hall is free), `EditWhenMovedBusy` (it is not).

- It is the step «Коли» and nothing else (`MovedClassNewTimeForm` over `EventWizardWhenStep` in its `NewTimeOnly` mode): the date strip, the start, and the length as a read-only row — a moved class keeps its length (`schedule.moved_class_length_changed`) — and **no repeat**.
- The date opens filled **a week on, the same time** (`SuggestNewTimeQuery`: the time the class had plus 7 days, stepped on a week at a time until it is ahead) with the line «Через тиждень, той самий час: зал вільний.» when its hall and instructor are free then; when they are not, **no date is chosen** and the line says «Зал зайнятий через тиждень. Оберіть іншу дату.»
- The dock is «Назад · Обрати». «Обрати» is disabled until there is a date, in the disabled look of D41 (dashed, no `opacity`) with its reason in words one line above the dock: «Оберіть дату».
- Saving calls `ChooseNewTime`, which holds the new time to the same hall and instructor check as any edit of a class's time; the class returns to booking at that time, the calendar is told (`ScheduleUpdated`), the booked are told (`booking.class_new_time`) and the host's item closes.
- A class with no studio opens the same form on the practitioner's route (`/practitioner/events/{SlotId}/edit?newTime=1`), addressed by the owning actor, with no tenant.

## «Видалити чернетку» (#9204)

Boards `EditOverviewDraft` and `ConfirmDeleteDraft`: a class whose status is Draft shows, under «Дублювати заняття», the rare destructive row «Видалити чернетку / зникне назавжди, учні її не бачили» (`EventDeleteDraftRow`). It opens the confirmation as a `FlowConfirmStep` in place of the form — «Видалити чернетку?», the title, «Чернетку бачите лише ви. Після видалення її не повернути.», dock «Назад · Видалити чернетку» — with no reason asked, because nobody was told about a draft. A yes sends `DeleteDraftSlotCommand` through `IScheduleAdminClient.DeleteDraftAsync` under the owning practitioner (no tenant) and returns to «Календар»; the wizard overview on `/admin/schedule/{SlotId}/edit` does the same under the tenant. A class that is not a draft offers no such row and the command refuses it (`schedule.slot_not_a_draft`); it keeps leaving through «Скасувати» with its reason.

## The overview of five rows (#10112, boards EditOverview, EditWhen)

The page is the wizard's edit mode, as `/admin/schedule/{SlotId}/edit` has it since #9716: the class's cover card, then five rows — «Що», «Коли», «Де», «Хто», «Місця й ціна» — each with «Змінити» that opens its step (EditWhen and the others), the note about notifying the booked, and the one-key dock «Зберегти». The one-page form above is gone with the event-wizard flags (#10828 7a).

- **«Де» has no «Змінити».** The address a class was created with is locked once saved (#6538 — booked people travel to it), and the update has no place to carry one, so the row shows the address and nothing else. An online class has no address to lock.
- **«Хто» is the teacher's own name** (the class is hers; there is no instructor to choose).
- **No feed switch** — a class without a studio has no space to be shown in.
- **«Скасувати»** on the dock leaves for «Календар» without changes; cancelling the class itself stays in the event card (`EventDetail`).
- **Not on the overview:** a series (a class without a studio belongs to none), the meeting link (kept as stored).

## Meeting link of an online class (#7980)

The «Де» step is the one the studio edit draws — see `docs/ui/pages/admin/schedule/new/spec.md` («Repairing the link»). A class with no studio sends the command with no tenant, under the teacher's actor id; the handler checks she owns it.
