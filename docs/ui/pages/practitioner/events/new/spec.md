# Create a venue-less event (`/practitioner/events/new`) — page spec

> **Retired (#10828 layer 7f-3b).** The page and its route are gone: every create entry opens the event wizard at `/admin/schedule/new` (layer 7f-3a), and «Створити заняття» on a session request opens it too, with the requester in step 4 «Для кого» (board `EventWhoRequest`). The text below is the record of the old flat form, kept for its rulings; it describes no code.

> **D26 (DEC-274, owner 2026-10-13):** step 1 has the collapsed block «Додатково» with the optional field «Що взяти з собою».

> **D21 (DEC-249, DEC-250, DEC-254, owner 2026-10-13):** one wizard for every organiser — the row «Організатор», payment terms and «Перше заняття», the leader row «Веде».

Trace ID: TRC-004

| field | value |
|---|---|
| **Route** | none — `/practitioner/events/new` was deleted in #10828 layer 7f-3b |
| **Page file** | none — `CreateVenuelessEventPage.razor` was deleted in #10828 layer 7f-3b |
| **Layout** | PractitionerGateLayout (folder default, `Components/Pages/Practitioner/_Imports.razor`) |
| **Auth** | `AuthorizationPolicies.Practitioner` |
| **Archetype** | Form (component-canon §4a — flat line-fields + bottom action dock) |
| **Board** | `canvas/EventForm.html`, `canvas/EventWhen.html`, `canvas/EventWhere.html`, `canvas/EventWho.html`, `canvas/EventReview.html`, `canvas/EventOrg.html`, `canvas/EventTeach.html`, `canvas/EventPayTerms.html`, `canvas/EventWhereOut.html`, `canvas/EventWhereOnline.html`, `canvas/EventWhereQuota.html`, `canvas/DeskWizard.html`, `canvas/DeskWizPay.html`, `canvas/DeskWizReq.html`, `canvas/EventOrgReq.html`, `canvas/ImportSched.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | component-canon §4a |
| **Status** | live (#6479); address suggestions + map picker added (#6506); header-as-name, Дата · Початок · Тривалість and the map trigger on the address line aligned with the studio form (#6650) |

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

`FlowCreatePanel` (**title = the event's own name, `TitleEditable`; subtitle «Нова подія»**, parent link → `/calendar`) ·
`EditForm` + `DataAnnotationsValidator` · `OptionPicker<string>` (Дисципліна) ·
[`EventTimingFields`](../../../../components/EventTimingFields/spec.md) (Дата · Початок | Тривалість — the studio form's block, shared, #6650) ·
`FlowLineField` (Адреса, Місткість, Ціна — all flat line-fields, no boxed inputs) with
[`AddressMapPicker`](../../../../components/AddressMapPicker/spec.md) as the address line's **trailing icon** (#6650) · the address-suggestion
mechanism (`geo-suggest.js`/`places-autocomplete.js` + `Geo:SuggestionProvider`, same mechanism as `StudioSettingsBody`'s own
street-address row, #3519/#3529/#3537 — see #6506) on the same field · `FlowFieldRow` (Місткість/Ціна two-up) · `FlowTextarea` (Опис, optional).

**Field order (#6650, reordered by #7208), one shape with `/admin/schedule/new`, with no group captions:** «Організатор» · Тип події · Дисципліна · Дата · Початок | Тривалість ·
[Кінець, behind «змінити вручну»] · Адреса (the studio form's Простір slot) · Місткість | Ціна · Опис.

## Field set — deliberately smaller than the Event/class field set (component-canon §4a)

| Field | Required | Source of default |
|---|---|---|
| Дисципліна | yes | the practitioner's own profile disciplines (`IPractitionerClient.GetOwnProfileAsync`), pre-selected when they have **exactly one**; falls back to the full taxonomy picker otherwise — same fallback shape #5871 already established for the admin form's own Дисципліна-follows-Викладач rule, applied here to "follows the creator" since there is no Викладач field to follow |
| Назва | yes | **The panel header itself (`TitleEditable`, #6650) — there is no separate «Назва» line-field**, exactly the studio form's rule (#5606). Until the practitioner types their own, the header follows Дисципліна («Хатха»): a non-empty edit is theirs and stops the following; emptying it hands it back. A clone's name is theirs from the start. The pencil only exists once there is a name, so a practitioner with several disciplines names the event after choosing one. An empty name is refused on save with the inline message, never silently (`OnInvalidSubmit` routes to the same checks) |
| Дата · Початок · Тривалість | yes | next full hour, one hour long, via the same `StudioTime` service `/admin/schedule/new` uses — despite its name it is a single global-config wall clock (`Scheduling:TimeZoneId`, default Europe/Kyiv), not a per-tenant read (`StudioTime(IConfiguration, …)` takes no `TenantId`), so it applies unchanged to a venue-less create. Дата is date-only, Початок time-only (5-minute steps), Тривалість a chip row that drives Кінець; the raw Кінець picker appears only behind «змінити вручну» — see [`EventTimingFields`](../../../../components/EventTimingFields/spec.md) (#6650, replacing the earlier Початок/Кінець two-up) |
| Адреса | yes | none — free text, with suggestions (accelerator, never a gate — same rule as `StudioSettingsBody`'s street row) and an optional map-picker refinement; see *Address suggestions + map picker* below |
| Місткість | no | `10` (a plain in-form default — there is no Hall to derive it from, the way `/admin/schedule/new` does since #5606, and no profile-level capacity default exists to read instead) |
| Ціна | no | empty (free class) — same convention as `/admin/schedule/new`'s own Ціна |
| Опис | no | empty |

**Out of scope for this page** (explicitly, not silently): Обкладинка (cover image — no profile field
exists to default it from, and a venue-less upload needs its own `MediaScope.ForPlatform` upload
path that no client method exposes yet; a bare `CoverImageUrl: null` is a fully valid, already-
supported domain state, not a broken one), Учасники — **except** the single prefilled student of an «Індивідуальне» session, below (the point of this surface is the minimal path;
adding participants at creation is always still possible from the created event's own detail view,
same as any slot), «Зберегти чернеткою» (draft) — `OpenForBooking` defaults `true` per
`CreateScheduleSlotCommand`'s own #3659 default, and this page offers no override; a practitioner who
wants a draft one-off is a narrower case this minimal form does not need to carry on day one.

## Address suggestions + map picker (#6506)

Owner request (team chat, 2026-09-28, verbatim): «заведи так же задачу на изменение формы создания
занятия без студии. При введении адреса, нужно подтянуть адрес для выбора и кнопку просмотра/выбора на
карте. После сохранения події, це поле не повинно бути редагованим».

- **Suggestions.** The Адреса field reuses `StudioSettingsBody`'s own hardened street-address mechanism
  (`geo-suggest.js`/`places-autocomplete.js`, `Geo:SuggestionProvider`, the `/geo/suggest` proxy,
  #3519/#3529/#3537) rather than `PlaceSuggestField` — `PlaceSuggestField` is **locality-only** (no
  street, no coordinates), and this field needs the full street-address + coordinate capture
  `StudioSettingsBody`'s own row already hardened; see that component's spec for why it was extracted as
  a shared primitive for locality-only fields specifically and NOT rebuilt onto the shared abstraction
  for its own street row. Same rule as that precedent: typing the address by hand clears any coordinate
  the last suggestion/map pick had captured (`OnAddressField`'s own reasoning — a coordinate the text no
  longer describes is worse than none, silently).
- **Map picker.** A bare `location-pin` icon, seated at the **trailing edge of the Адреса line itself** (`FlowLineField`'s `Trailing` slot, `AddressMapPicker IconOnly`, #6650 — it was a separate text row beneath the field), opens
  [`AddressMapPicker`](../../../../components/AddressMapPicker/spec.md) (#6506, new component — no map-picker
  existed anywhere in this codebase before it; see its own spec for the Leaflet/OSM-tile-proxy reasoning
  behind ADR-0011's CSP `img-src` constraint and DEC-074's prior refusal to buy a billed Google Maps
  key). Confirming a picked point sets `GeoLocation` and, since #6566, proposes an address line for it
  (reverse geocode through the same server-side Photon proxy as the suggestions). It fills Адреса only when
  the field is empty or still holds an earlier suggestion/map pick; text the person typed is never
  overwritten, and a failed lookup leaves the field unchanged.
- **Domain.** `GeoCoordinates` was already optional at the domain (`ScheduleSlot.Create(...,
  geoLocation: null)` is valid, DEC-109/#4952) and `CreateVenuelessSlotAsync` already accepted a
  `GeoCoordinates?` parameter before this task (#6479) — this page simply started populating it instead
  of submitting `null` unconditionally.

## Locked after save (#6506 → #6538)

The address becomes non-editable once the event is saved. `/practitioner/events/{SlotId}/edit`
(#6523) is the edit surface, and its Адреса row is **read-only** — see that spec's *Field set*. It reads
`ScheduleSlot.Location`, which the create form's address now persists (#6538; before it, the typed text
only reached the `ScheduleCreated` event's display string and was never stored).

## Online format — «Формат: Офлайн | Онлайн» (#6978, DEC-163)

The venue-less sibling of `/admin/schedule/new` → *Online format*: a class whose venue is a link. The handler and the aggregate already
accept it without a tenant (`CreateScheduleSlotCommand` with `TenantId: null` and `Format: Online` — the weekly online limit is read for the **practitioner's own**
plan, never a studio's); this page was the only missing caller.

- **Control.** A two-segment `FlowSegmented` (`Filled`), label «Формат», segments «Офлайн | Онлайн», «Офлайн» selected, directly under
  «Заняття | Індивідуальне» and above Дисципліна's address-bearing block it re-answers. Only for a **create**, for a class **and** for an
  Individual session (DEC-171: a one-seat session may be online; the seat stays locked at one), and never on `/practitioner/events/{SlotId}/edit` (INV-SCH-011 fixes the format at creation).
- **Online swaps the address for a link.** Адреса (suggestions, map pin) is replaced by one required `FlowLineField` «Посилання на кімнату»
  (`name="event-meeting-link"`, `type="url"`). The aggregate refuses an address, a coordinate or a hall on an online class
  (`schedule.online_class_has_no_venue`, INV-SCH-010), so the page sends **no location and no coordinate** while online; the typed address is kept in the
  form, so flipping back to «Офлайн» shows it again. The link is validated by `MeetingLink` (https, public DNS host — INV-SCH-008/009); the form only checks it
  is present, and a refusal comes back as the localised `schedule.meeting_link_*` message in the status line.
- **Capacity** stays the typed Місткість line — a venue-less class never had a hall ceiling.
- **Weekly limit (#12409, DEC-222, D17-Q1…Q4).** Online is open to every practitioner; the segment is never locked. Without Pro the person's own limit is one online class
  a week, counted by the server. While «Онлайн» is chosen the indicator «Ліміт» (`EventWizardQuotaIndicator`, board `EventWhereQuota`) stands right of the caption «Формат»;
  when the week of the chosen date is taken the dock key reads «Активувати Pro» and leads to `/practitioner/settings/billing/plans` (#11976) instead of saving. A Pro owner sees
  neither. A refusal from the handler shows its localised sentence plus the same «Перейти на Pro» link in the status line.
- **Clone.** A clone starts «Офлайн» and does not carry the source's format or link: the owner's edit DTO deliberately does not carry the room link (a secret of the
  slot's owner, DEC-163 rule 6), so a copied online class is re-answered by choosing «Онлайн» again. A known limit, not a decision.
- **Pre-fill (DEC-165).** On a create (not a clone) the page reads the teacher's default format and room link once (`IClassDefaultsClient.GetForTeacherAsync`,
  set in Налаштування → Заняття): a default of Online opens the segment on «Онлайн» with the saved link; a saved link under an in-person default is only
  waiting in the field when «Онлайн» is chosen, never applied silently. Ordinary form state, nothing written back; a failed read leaves the form as it was.
- **Not here.** Repairing a dead link on an existing class; a series (this page has none).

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
  its own doc comment in `ScheduleAdminClient.cs`). On success, navigates to `/calendar` (#6577 — the teacher's own taught classes, venue-less ones included; `/practitioner/schedule` is the studio-collaboration calendar and shows «Поки немає співпраць» for an account with none, so it hid the event just created).
- On domain refusal (e.g. `schedule.slot_start_in_past`), the message renders inline via
  `DomainErrorLocalizer`, same pattern as every other create surface in this module.

## Clone — `/practitioner/events/new?from=<SlotId>` (#6608)

The venue-less counterpart of the studio page's clone (`../../../admin/schedule/new/spec.md`, *Clone*): the entry point is «Дублювати»
on `EventDetail`'s dock for the owning practitioner ([spec](../../../../components/EventDetail/spec.md), *Clone*), and nothing is created
until Save.

- **Carries over:** Дисципліна, Назва, Опис, Місткість, Ціна, and the duration. **Адреса and its coordinates carry
  over too, and stay editable on the clone until it is first saved** — #6538's lock applies to a *saved* event, and a clone is not one
  yet. A one-off class is usually repeated at the same place, so the clone would be worse than useless without it.
- **Never carries over:** participants and bookings, the cover image (out of scope for this page in any case).
- **Page chrome:** the source is named in the panel's `ContextBadge` («копія · <назва>»), as on the studio page.
- **Date: blank and required**, as on the studio page (owner ruling, 2026-09-30). The original's length is kept: once a start is entered, End is derived from it (the form's ordinary one-hour default applies only when there is no source).
- **Ownership guard:** only a slot the signed-in practitioner owns (`SlotOwner.Practitioner`) can be the source. Any other id — another
  practitioner's, or a tenant-scoped slot — opens the ordinary empty create form, never someone else's data.

- **A source held in a rented hall (#11698)** carries no address and no pin: its stored place is the hall's name, held by the rental, which this form cannot carry. Copying into the hall is #11720.

## Studio / no-studio choice (#6615)

**Organiser choice (#6615 → #7208, DEC-172).** This page carries the mirror of the control on `/admin/schedule/new`: the first row is **«Організатор»**, the same two-segment `FlowSegmented` (the studio's name | the person's own name), the person's own name selected, and choosing the studio navigates (`replace`) to `/admin/schedule/new`, carrying `?date=`. Full spec: [`EventCreateModeSwitch`](../../../../components/EventCreateModeSwitch/spec.md). Visibility is the same rule — a tenant claim and the Teacher role; a tenant-less teacher sees no control and lands here exactly as before, and a Host-only person cannot open this page at all (policy Practitioner). There is no «Викладач» field here: the creator is the teacher (`SlotOwner.Practitioner`). One create entry per person — a tenant holder gets the studio card, a tenant-less teacher gets this page's card.

## Entry point — the Teacher creator feed's empty-state assist (ratified here)

**Amended by #6551 — a studio-less teacher's single «Додати подію» row (feed «Розклад»/«Актуальне» and the calendar day panel) points HERE, empty cell or not.** The empty-state card below was the only entry, and it disappears the moment the cell holds an event (#6520 made venue-less events visible), leaving only the studio row, which is a 403 for an account with no tenant. `EventCreateRoute.Href(hasTenant, date)` picks the destination; this page honours `?date=YYYY-MM-DD` (keeps the default time of day, moves the date), as `/admin/schedule/new` does.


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

## Individual session — «Індивідуальне» (#6766)

Second slice of #6763. The form gains one choice, **Тип події** — «Заняття» (default) | «Індивідуальне» — the same `OptionPicker` the studio form's Тип uses, offering the two types a venue-less event can be (no series, no masterclass here). **No new component.**

- **One seat.** «Індивідуальне» sets **Місткість** to 1 and locks the line (`Disabled`); the typed number is parked and restored if the practitioner switches back to «Заняття».
- **A named student — prefill only (owner ruling 2026-10-01).** This form has **no student picker**: there is no existing component that lists a practitioner's students by name (`ITeacherStudentEdgeClient.GetStudentsAsync` returns bare actor ids), and a new one is out of bounds. The student arrives only as **`?student=<PlatformActorId>`**; the page resolves the display name through `IStudentClient.GetOwnProfileAsync` and shows it as a read-only **Учень** line under the address, plus the panel badge «із запиту · <ім'я>». An actor with no student profile is not named: no line, no booking, the session stays open.
- **Named ⇒ by invitation + booked.** Save with a named student creates the slot with `EventType: Individual` and `ByInvitation: true`, then books that actor through `CreateVenuelessBookingCommand` (`IVenuelessBookingClient.BookAsync`). A booking that fails never rolls the slot back (the studio form's rule): the form stays and says «Подію створено, але записати учня не вдалося: <причина>». Save **without** a named student creates an open one-seat slot.
- **`?type=individual`** preselects the type; a `?student=` with no `?type=` implies it — a named person is the point of a one-seat session.
- **`?time=HH:mm`** (new, beside `?date=`) moves Початок's time of day, keeping the default length.
- **`?discipline=<catalogue name>` (#12375)** — what the answered request asks for. Chosen once, only when the picker holds it (letter case ignored); the title follows it. A discipline the teacher does not declare changes nothing.
- **`?interest=<SessionInterestRequestId>` — the session answers a request (#6769).** Set by [`SessionInterestDetail`](../../../../components/SessionInterestDetail/spec.md)'s «Створити сесію», together with `date`, `time`, `type` and (individual only) `student`. It changes nothing the person sees. After a **successful save** — and, for an individual session, after the named student is booked — the page calls `LinkSessionInterestToSessionCommand` with the saved slot's id, so the student's «Інтерес» row can lead to the session. A link that fails (the request was already linked, or is not this practitioner's) never rolls the slot back: the form stays and says «Подію створено, але зв'язати її із запитом не вдалося: <причина>». A malformed or absent value links nothing and is not an error. `?type=class` is honoured explicitly, so a group request opens «Заняття» and not an individual session.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial (discipline load) | the OptionPicker's own loading affordance; the required cluster does not render until it resolves (see Behaviour) |
| validation failure | `DataAnnotationsValidator` + per-field `ValidationMessage` (Адреса, Початок/Кінець) plus the same-shape custom checks `/admin/schedule/new` uses for its own non-DataAnnotations fields (Дисципліна, end-before-start, non-positive capacity), surfaced via the shared inline-message slot |
| mutation pending | dock's confirm key swaps label to "Створення…" and disables |
| mutation failure | `DomainErrorLocalizer`-localized domain errors; unexpected errors fall back to the generic message |
| unauthenticated actor | silent `NavigateTo("/")`, no forbidden/error message shown (matches `/practitioner/schedule`) |

## Discrepancies / open questions

- **Switching forms carries `?date=` only (#6615, first slice).** Дисципліна, times and Опис are not carried across, so switching after typing costs a re-entry. A consume-once circuit-scoped holder (not the query string — Опис would land in the URL) is the way to carry them if the owner finds the cost real.

- **Дата + Тривалість split — adopted (#6650, owner ruling 2026-09-30).** This page used to keep the canon-baseline Початок/Кінець two-up
  and argued against adopting #5844's split "before it is generalised into a shared primitive". It now is one:
  [`EventTimingFields`](../../../../components/EventTimingFields/spec.md). `/admin/schedule/new` still carries its own inline copy of the same
  block (not refactored in #6650 — folding it onto the shared component is a follow-up, not a reason to keep two shapes).
- **Header-as-name — adopted (#6650).** The earlier reason for keeping «Назва» a body field (the composition's second half is a tenant roster's
  Викладач, which has no equivalent here) is answered by composing from Дисципліна alone, as the studio form already does when no instructor
  is known. The «Без студії — ви єдиний власник цієї події» subtitle is retired with it: the «Організатор» control on the first row already
  states who organises, where there is a choice.
- Обкладинка (cover image) is out of scope — see the field table above.
- «Locked after save» is enforced on the edit page (#6538) — see that section above.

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


## #7170 — group order and Pro lock

Same order as `/admin/schedule/new` (canon `component-canon.md` §4a-event): Організатор → Тип, Дисципліна → timing → Формат, then Посилання / Адреса → Місткість, Ціна → Опис, **with no group captions since #7208**. The «Pro» lock on the online segment was removed by #12409 (see *Online format* → *Weekly limit*). The time set survives a date change (see `EventTimingFields`).
