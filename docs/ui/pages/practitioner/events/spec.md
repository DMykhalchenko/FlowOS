# Create a venue-less event (`/practitioner/events/new`) — page spec

Trace ID: TRC-004

| field | value |
|---|---|
| **Route** | `/practitioner/events/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/CreateVenuelessEventPage.razor` |
| **Layout** | PractitionerGateLayout (folder default, `Components/Pages/Practitioner/_Imports.razor`) |
| **Auth** | `AuthorizationPolicies.Practitioner` |
| **Archetype** | Form (component-canon §4a — flat line-fields + bottom action dock) |
| **Mockup** | `./mockup.html` |
| **Эталон** | component-canon §4a |
| **Status** | new (#6479) |

## Purpose

A practitioner with no active studio collaboration — or one who simply wants to run a class outside
any studio (an outdoor/park session, DEC-107) — has no self-serve way to create an event today.
`CreateScheduleSlotCommand`/`ScheduleSlot` already accept a null `TenantId` (#4952/DEC-109), but the
only Web-layer create surface, `/admin/schedule/new`, hard-requires a resolved tenant and a Hall
before it will submit — and a Teacher with no tenant who reaches it anyway meets its own #4796
forbidden panel, whose one CTA points at `/practitioner/collaborations` (join a studio), not at this.
This page is the missing null-tenant create path: **minimal fields, no Hall, no tenant, no studio
instructor roster** — the practitioner names their own address and is the slot's owner
(`SlotOwner.Practitioner`, INV-SCH-005) by construction, not by a picker.

## Why a NEW page, not a widened `/admin/schedule/new`

`/admin/schedule/new` (`docs/ui/pages/admin/schedule/new/spec.md`) carries a dozen tenant/hall-scoped
concerns this create has no use for — Зал (`OptionPicker` over the tenant's halls), Викладач
(the tenant's `StudioInstructor` roster — a venue-less slot has no tenant-scoped roster to pick from
at all; the creator *is* the instructor, structurally, via `SlotOwner.Practitioner`), series
recurrence, host-lease ownership resolution, the free-class/trial payment notes (all keyed to a
tenant's payment connections), and the Учасники/Оформлення accordions. Widening that one page's
`CanSave`/validation/submit path to branch on "is there a tenant" would double most of its
already-1700-line implementation's conditionals for a caller that needs a strict subset of its
fields. A sibling page reusing the same §4a shell (`FlowCreatePanel`, flat line-fields, bottom action
dock) is the smaller, more legible change — same shell law, disjoint field set, no shared submit path
to fork.

## Component inventory

`FlowCreatePanel` (title «Нова подія», parent link → `/practitioner/schedule`) · `EditForm` +
`DataAnnotationsValidator` · `OptionPicker<string>` (Дисципліна) · `FlowLineField` (Назва, Адреса,
Місткість, Ціна — all flat line-fields, no boxed inputs) · `FlowFieldRow` (Початок/Кінець two-up;
Місткість/Ціна two-up) · `FlowDateTimeField` (Початок, Кінець — full datetime each; see Discrepancies
for why this page does NOT adopt #5844's Дата+Тривалість split) · `FlowTextarea` (Опис, optional).

## Field set — deliberately smaller than the Event/class field set (component-canon §4a)

| Field | Required | Source of default |
|---|---|---|
| Дисципліна | yes | the practitioner's own profile disciplines (`IPractitionerClient.GetOwnProfileAsync`), pre-selected when they have **exactly one**; falls back to the full taxonomy picker otherwise — same fallback shape #5871 already established for the admin form's own Дисципліна-follows-Викладач rule, applied here to "follows the creator" since there is no Викладач field to follow |
| Назва | yes | none — a plain required line-field. This page does NOT adopt #5606's panel-header composed-title mechanism (`TitleEditable`, «‹дисципліна› з ‹викладач›»): that composition's second half is the tenant roster's Викладач selection, which has no equivalent here, and composing from discipline alone («Хатха») for a one-off street class understates what the practitioner is naming. Open question, not a ruling: a future pass MAY compose from Дисципліна + the practitioner's own display name if that reads better in practice — deferred rather than guessed at now |
| Початок / Кінець | yes | next full hour / +1h, via the same `StudioTime` service `/admin/schedule/new` uses — despite its name it is a single global-config wall clock (`Scheduling:TimeZoneId`, default Europe/Kyiv), not a per-tenant read (`StudioTime(IConfiguration, …)` takes no `TenantId`), so it applies unchanged to a venue-less create |
| Адреса | yes | none — free text (`GeoCoordinates? GeoLocation` stays `null`; see Discrepancies) |
| Місткість | no | `10` (a plain in-form default — there is no Hall to derive it from, the way `/admin/schedule/new` does since #5606, and no profile-level capacity default exists to read instead) |
| Ціна | no | empty (free class) — same convention as `/admin/schedule/new`'s own Ціна |
| Опис | no | empty |

**Out of scope for this page** (explicitly, not silently): Обкладинка (cover image — no profile field
exists to default it from, and a venue-less upload needs its own `MediaScope.ForPlatform` upload
path that no client method exposes yet; a bare `CoverImageUrl: null` is a fully valid, already-
supported domain state, not a broken one), Учасники (the point of this surface is the minimal path;
adding participants at creation is always still possible from the created event's own detail view,
same as any slot), «Зберегти чернеткою» (draft) — `OpenForBooking` defaults `true` per
`CreateScheduleSlotCommand`'s own #3659 default, and this page offers no override; a practitioner who
wants a draft one-off is a narrower case this minimal form does not need to carry on day one.

## GeoCoordinates — deferred, not omitted

The acceptance criterion is "address/location (free text; GeoCoordinates optional)" — `GeoCoordinates`
genuinely is optional at the domain (`ScheduleSlot.Create(..., geoLocation: null)` is a valid, already-
supported call shape, DEC-109/#4952). No map-picker or geocoding component exists anywhere in this
product today (grepped: no `.razor` file references `GeoCoordinates`) — inventing one silently would
be exactly what Step 2 of the frontend-ux skill forbids ("if the needed pattern doesn't exist in
references, STOP and flag it as an open design question"). This page therefore submits `GeoLocation:
null` unconditionally; the free-text Адреса alone satisfies the acceptance criterion's required half.

## Behaviour

- On param-set: resolves the actor (`FlowClaimTypes.PlatformActorId`); no actor → silently
  `NavigationManager.NavigateTo("/")`, matching `/practitioner/schedule`'s own convention for the same
  case (page-canon §8 — unauthenticated actor).
- Loads the discipline picker's options (see field table above) — the one async read this page needs
  before it can render its required cluster, run in `OnParametersSetAsync` alongside actor resolution
  (not after first render): a required select that arrives late would let the form render in a state
  its own rule forbids, the same reasoning `/admin/schedule/new`'s own Викладач roster load already
  documents.
- Client-side guard rejects an end time at or before start, a non-positive capacity, and a blank
  Адреса/Назва/Дисципліна, before calling the API — the dock's confirm key is never disabled for a
  missing required field (matching `/admin/schedule/new`'s own #3650 rule: every miss is reported by
  attempting save, never by a silently inert key).
- Save calls `IScheduleAdminClient.CreateVenuelessSlotAsync` with the signed-in actor as
  `createdByActorId`, `TenantId` implicitly null (the method takes no tenant parameter at all — see
  its own doc comment in `ScheduleAdminClient.cs`). On success, navigates to `/practitioner/schedule`.
- On domain refusal (e.g. `schedule.slot_start_in_past`), the message renders inline via
  `DomainErrorLocalizer`, same pattern as every other create surface in this module.

## Entry point — the Teacher creator feed's empty-state assist (ratified here)

Reached from `/me/feed`'s Teacher-facet empty **Актуальне**/**Розклад** assist set
(`RoleBasedFeedAssistProvider`), as a third card alongside the existing «Приєднатися до студії» and
«Створити заняття» cards — not from `/practitioner/schedule`'s own empty state.

**Why not `/practitioner/schedule`'s `NoCollaborations` empty panel**, the entry point the issue's own
example text suggested first: that panel is a `FlowEmptyState`-shaped state panel, and
component-canon §4 caps a state panel at **one** action ("at most one action... No second action —
§4 'the ONE relevant action'"); it already carries its one CTA (→ `/practitioner/collaborations`).
Adding a second would violate that cap, not extend it.

**Why the feed's assist set instead**: `FeedAssistSet` is a *different*, already-multi-card surface —
both `(Teacher, ActualId)` and `(Teacher, ScheduleId)` already carried **two** cards before this
change (join-studio + create-class), so a third is consistent with an existing, canon-legitimate
shape rather than a new one. It is also the surface that already dead-ends today: a Teacher with zero
active collaborations who taps the existing «Створити заняття» card lands on `/admin/schedule/new`'s
own #4796 forbidden panel. This page's card does not replace that one (a practitioner who already has
a studio may still want a one-off outdoor session), it sits beside it.

**Not offered to a Host** (`(FeedRole.Host, ...)` sets are unchanged): a Host account already
represents a studio, so the "no active collaboration" case this card exists for does not apply to it.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial (discipline load) | the OptionPicker's own loading affordance; the required cluster does not render until it resolves (see Behaviour) |
| validation failure | `DataAnnotationsValidator` + per-field `ValidationMessage` (Назва, Адреса, Початок/Кінець) plus the same-shape custom checks `/admin/schedule/new` uses for its own non-DataAnnotations fields (Дисципліна, end-before-start, non-positive capacity), surfaced via the shared inline-message slot |
| mutation pending | dock's confirm key swaps label to "Створення…" and disables |
| mutation failure | `DomainErrorLocalizer`-localized domain errors; unexpected errors fall back to the generic message |
| unauthenticated actor | silent `NavigateTo("/")`, no forbidden/error message shown (matches `/practitioner/schedule`) |

## Discrepancies / open questions

- No Дата+Тривалість split (#5844's own shape for `/admin/schedule/new`): this page uses the simpler,
  canon-baseline Початок/Кінець two-up (component-canon §4a's own worked example — "Paired numerics
  use a two-up row... e.g. Початок/Кінець"). #5844's duration-select shape is a refinement layered on
  top of that baseline for one specific page; adopting it here before it is generalised into a shared
  primitive would be inventing a second copy of an unpromoted, page-local pattern.
- Обкладинка (cover image) is out of scope — see the field table above.
- GeoCoordinates capture (a map picker / geocoder) is deferred — see its own section above.

## Traceability

- Aggregate: `ScheduleSlot` (`domain:scheduling`), created via `CreateScheduleSlotCommand` with
  `TenantId: null` (#4952/DEC-109 — already shipped) and a new `Location`/`GeoLocation` pair this
  Feature adds to the command (#6479) so a venue-less slot's display location is the practitioner's
  own typed address rather than the "Online" fallback every other venue-less caller would silently
  get. Owner: `SlotOwner.Practitioner(createdByActorId)` (DEC-094 rule 1), governed by INV-SCH-005
  (a venue-less slot must be practitioner-owned) and INV-SCH-HALL-001 (a no-op with no Hall to bound
  capacity by).
- Web client: `IScheduleAdminClient.CreateVenuelessSlotAsync` (`src/Web/FlowOS.Web/Scheduling/
  ScheduleAdminClient.cs`) — a sibling to `CreateSlotAsync`, not a widened overload (see "Why a NEW
  page" above for the matching reasoning on the page side).
