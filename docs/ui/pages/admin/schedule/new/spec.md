# Create schedule slot (`/admin/schedule/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/schedule/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Scheduling/CreateSlotPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Create a new class slot: title, an optional description, an optional cover image, a start/end time range, and capacity. Returns to `/admin/schedule` on success.

## Component inventory

`FlowCreatePanel` (title + breadcrumb back to `Nav.Schedule` / `/admin/schedule`) · `EditForm` + `DataAnnotationsValidator` · `FlowForm` · `FlowField` + `FlowInput` (title; start/end as paired `datetime-local` inputs in a `flow-field-range-group`; capacity as a number input) · `FlowIcon` (chevron between the start/end pair) · `FlowButton` (submit).

> **Drift note**: this spec predates #2154/#2171/#2173, which added Дисципліна (`FlowSelect`), Зал (`FlowSelect`), Ціна, series recurrence, and Учасники to the live form — not reconciled here (out of scope for this pass). #2247 adds one more field to the same live form: an optional **Опис** (`FlowTextarea`, `name="slot-description"`) — since **#2825** placed **below** the required cluster, not under the title (required-before-optional) — surfaced later in `EventDetail` (see `../../../components/EventDetail/spec.md`). #2095 adds **Обкладинка заняття** (cover image) directly under Опис: an `InputFile` (`accept="image/*"`, id `cs-cover-input`) behind a `flow-btn-link` "Add image"/"Replace image" label, with a data-URI preview (`cs-cover-preview`) or an icon placeholder (`cs-cover-placeholder`) when none is picked yet — the exact upload-then-preview shape as the Hall/Venues photo control (`../../practitioner/venues/spec.md`), reusing the same `FlowOS.Media.MediaUploadService` pipeline via `IScheduleAdminClient.UploadSlotCoverImageAsync`. The file uploads on save (not on pick), and the resulting media URL is carried into `CreateSlotAsync`/`UpdateSlotAsync`/`CreateSlotSeriesAsync` as `coverImageUrl`; a 5 MB client-side size guard mirrors the Venues control's `Venues.FileTooLarge`. Rendered back in the event-detail hero image band per page-canon §8a (see `../../me/event/[SlotId]/spec.md`).
>
> **#3261 — Викладач (required).** A `FlowSelect` (`name="slot-instructor"`) over the tenant's studio-instructor roster, placed in the required cluster **directly after Простір**: the cluster now reads Дисципліна · Назва · Початок/Кінець · Простір · **Викладач** · Місткість/Ціна — what, when, where, **who**, how many. It sits after the space rather than beside Дисципліна because the pair «where · who» is the concrete assignment of one class, while Дисципліна is what the class *is*; splitting the practice from its own title would break the §4a reading order the form already has.
>
> Required in the **Web layer only**, exactly as Дисципліна (#2154) and Простір (#2534): the dock's confirm key stays inert (`CanSave`) and `CreateAsync` returns a validation message until an instructor is chosen. `ScheduleSlot.InstructorId` stays **nullable** at the domain — no invariant change, no migration — so slots created before this field simply load unselected on edit, and the requirement is a policy the studio surface enforces rather than a rule the aggregate asserts.
>
> **Empty roster is not a dead end.** A tenant with zero instructors gets an inline `flow-btn-link` to `/practitioner/instructors/new?returnUrl=…` under the select, in the `.cs-mismatch` note idiom — the same reasoning as the space-less Teacher (#2763), but inline rather than a whole-panel swap: a missing space blocks every field (there is nowhere to put the class at all), whereas a missing instructor blocks only this one, so the rest of the form the host already filled in must survive the trip. It carries its own trailing space (`.cs-add-instructor`) rather than inheriting `.cs-mismatch`'s zero bottom margin: this note holds a link, not plain text, and at full width the next field's label rode up into it — the affordance must sit inside the form's field rhythm, not crowd the field below it. The roster loads in `OnParametersSetAsync` alongside halls and disciplines, **not** after first render like the payment context (#2981): those are needed to *draw* the form, and this one is too — a required select that arrives late would let the form render in a state its own rule forbids.
>
> `./mockup.html` is **deliberately not updated** for this field. It predates #2154/#2171/#2173 and shows neither Дисципліна nor Простір (see the drift note above), so drawing Викладач into it would produce an artifact that is accurate about one field and wrong about the two it sits between — worse than a mockup openly known to be stale, because it would look reconciled. Reconciling the whole mockup to the live form is its own pass; flagged here rather than half-done.

> **#2825 (Smith QA, 2026-07-15)** — four create-form corrections: (1) **required before optional** — the optional Опис + Обкладинка move from under the title to **below** the required cluster (Дисципліна · Назва · Початок/Кінець · Зал · Місткість, plus series config), matching the §4a order; (2) the **Дисципліна** `FlowSelect` is scoped to the **host's own** profile disciplines (`IPractitionerClient.GetOwnProfileAsync`), falling back to the full taxonomy only when the host has none — offering every platform discipline buried the host's real ones; (3) changing **Початок** snaps **Кінець** to a +1h window (`@bind-Value:after`), on real input only; (4) the studio's **default space** (first hall) is preselected in create mode so the required Зал starts satisfied (never in edit mode).

## Behaviour

- Start defaults to the next full hour (UTC), End defaults to Start + 1h — prefilled, not blank.
- **#2732** — arriving via a calendar day-click (`?date=`) already fixed the date; both `FlowDateTimeField`s render `TimeOnlyMode="_prefilled"` in that case, dropping the date picker (mobile: native `<input type="time">`; desktop: the popup shows only the time control) so the person isn't asked to re-confirm a day they already picked. Arriving without `?date=` (from the feed's `CreateMenu`, which carries no day context) keeps the full date+time picker on both fields.
- `datetime-local` values are wall-clock with no zone; the page treats them as UTC on parse (`AssumeUniversal|AdjustToUniversal`) — the form copy calls this out ("studio time") but the actual parse assumption is UTC, not the studio's configured time zone. Worth double-checking against `ScheduleListPage`'s use of `_studioTimeZone` for display — creation and display may reason about time zone differently.
- Client-side guard rejects an end time at or before start, and a non-positive capacity, before calling the API.
- **#2981 — the free-class prepay note.** When the studio has an online provider connected AND a payment-timing policy other than Off, a class left without a price says so under the Ціна field: *this class is free, so online prepay will not be offered*. It is a **note in the `.cs-mismatch` idiom already on this page**, not an error — it never disables save, never pre-fills a price, and never appears on a student surface (from a student's side a free class is simply free). Shown **only** for `BookingPaymentFlowResult.OwnerShouldBeTold`, i.e. only when everything the owner configured is correct and the price is the one thing stopping the charge; a studio with no provider, or one that deliberately chose policy Off, is told nothing, because nothing is wrong. Same reasoning as the space-mismatch hint above it (page-canon §6c C): the system surfaces the mismatch and the human decides.
  - The payment context (policy + connected providers) loads **after** first render and never gates the form — the form stays synchronous-ready per the state table below. Until it arrives, and whenever it fails, the note is simply absent: a create form must not break because a payments query did.
- On success, navigates back to `/admin/schedule` (no inline confirmation — the list is the confirmation).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Swaps the whole panel body for a `flow-state-panel[role=alert]` if tenant resolution fails. |
| validation failure | `DataAnnotationsValidator` + per-field `ValidationMessage` (required/max-length on title; required on start/end/capacity) plus three custom checks in code (invalid start, invalid/earlier end, invalid capacity) surfaced via the shared inline-message slot, not field-level. |
| mutation pending | Submit button swaps label to "Creating…" and disables; no other field lock (a double-submit of *different* values while pending isn't prevented, just the button itself). |
| mutation failure | Domain errors localized via `DomainErrorLocalizer`; unexpected errors fall back to a generic message. |

## Discrepancies / backlog

- **Time-zone reasoning may diverge from the list page**: creation parses `datetime-local` values as UTC directly; the list page (`ScheduleListPage`) explicitly resolves and displays `_studioTimeZone`. If a studio isn't on UTC, the "studio time" label on the create form and the actual stored/interpreted time could disagree with what the list later shows. Not confirmed as a bug from this spec pass alone — flag for the owning team to verify against `StudioSettingsClient`/`ScheduleTimeFormatter`.
- No skeleton/loading state needed here (the form is synchronous-ready on load) — consistent with page-canon, not a gap.
