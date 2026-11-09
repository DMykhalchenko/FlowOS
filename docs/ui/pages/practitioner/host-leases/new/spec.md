# Propose a host lease (`/practitioner/host-leases/new`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/host-leases/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/ProposeHostLeasePage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | `[Authorize]` + a resolvable **studio tenant** — the acting side here is the venue, not the teacher |
| **Archetype** | Form (create), page-canon §4a — flat line-fields under a header, actions on the bottom action-dock |
| **Board** | `canvas/RentOffer.html` (phone, #9831) · `canvas/DeskRentRequest.html` (from 1024 px) — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | component-canon §4a (editing surface) · page-canon §8 (required states) |
| **Status** | built (#4646); window picker, past/horizon guards and «приміщення» wording amended in #6843 |

## Purpose

The **studio's** side of DEC-098: offer a named practitioner a space — «приміщення»: one hall, or the whole venue — for a window, at a rate. It is the only writer of `ProposeHostLeaseCommand`.

## Why a form on this route, and not a key on `PractitionerDetail`

The near-twin, `InviteCollaborationCommand`, is issued **inline from the «Викладачі» feed cell's detail dock** (#2543), and this route deliberately does not copy that. An invite takes **no arguments** — the dock key is the whole act. A lease proposal takes four (whom, which space, which window, what rate), and component-canon §6b lets a detail body own an *input* only as the argument of the dock key it gates; four fields, two of them dates, is a create surface wearing a sheet. §4a already owns that shape, and the route pair `/practitioner/collaborations` + `/practitioner/collaborations/new` is the precedent for a studio-side create sitting one segment under the list its subject lives on.

## Entry point

The «Оренда» feed cell's group-level `AssistRow` («Запропонувати оренду приміщення»), exactly as «Види абонементів»/«Товари» route their create to a form rather than folding it (page-canon §6 — *a create surface is not folded*). The cell's descriptor keeps `AllowsCreate: false` for the same reason those two do: `FeedPage`'s CreateMenu is hardwired to event types, and a create affordance must open the thing its cell is about (#3223).

## Component inventory

`FlowCreatePanel` (title + back-link to the «Оренда» cell; «Запропонувати» on its bottom action-dock) · `EditForm` + `DataAnnotationsValidator` · the **practitioner row** «Практик · name · Змінити» (#9635, board DeskRentRequest — «Змінити» opens the candidates as chips under the row; with nobody chosen yet they are open) · the **room chips** (#9635 — «Усі зали» first, one chip per hall, one chosen) · `FlowCalendar` in range-pick mode (#6843 — one control for the whole window, replacing the З / До native date inputs), with a quiet «З … до …» summary line above it · `FlowLineField` (Ціна, грн). The summary card (≥1024 px) reads the period as «з … до … · N днів». No inline submit button; no delete/danger key — nothing on this form is destructive, and a proposal is undone by withdrawing it later, not from here.

> **#4795 (superseded by #9635 — the two controls are no longer selects) — Практик/Приміщення (then «Зал») grouped in a `.select-row`.** Following component-canon.md §2 "Select width
> & row grouping", the two `FlowSelect`s sit in a shared `.select-row` (flex, `--select-w` per select,
> wraps below `sm`) instead of two full-width lines at every viewport. Same fields, same order —
> only the row grouping and desktop width changed.

## Behaviour

- **Практик** (#9635: a row, not a select) — options are the studio's own collaborations (`IStudioCollaborationRepository.GetByTenantAsync`), display names resolved through `GetPractitionerDisplayNameHandler` (#4642's query, reused rather than a second name lookup). The domain accepts any `PlatformActorId`, but a picker over "everyone on the platform" is not a picker; the people a venue hosts are the people it already works with. **Stated as a UI narrowing, not a domain rule** — `HostLease.Propose` requires no collaboration, and #4626 was explicit that the two correlate without a foreign key.
- **Приміщення** (was «Зал», #6843 — one term for the leased space across the lease flow, owner ruling 2026-10-02) — options are the tenant's halls (`IHostCalendarClient.GetHallsAsync`) and nothing else; «Уся студія» is the field's **`Placeholder`** (capitalised, #6843 — it stands alone as a field value, so it opens with a capital; the mid-sentence `State.HostLease.WholeVenue` on the lease cards stays lower-case), which `FlowSelect` renders itself as the empty-valued row, and an unset value submits `HallId: null`. Null is the domain's own "every hall the studio holds" (`AuthorisesAt`), so the empty choice is the model, not a UI convenience — but it must not ALSO be passed in `Options`. This paragraph used to prescribe exactly that ("plus a first «вся студія» option"), and the implementation followed it, which is how #4679 happened: `FlowSelect` already emits a placeholder row for the native `<select>`, so the injected copy appeared there twice, and the desktop listbox — which iterates `Options` only — showed the injected row as a selectable answer, checkmarked while nothing was chosen. The rendered design is unchanged; only the mechanism that produces it is. A venue with no halls still sees «вся студія» and can still lease, because the placeholder is rendered whether or not `Options` is empty.
- **Window** — ONE range picker, `FlowCalendar` in its range-pick mode (#6843; the З / До native `date` inputs are gone). Two taps: the first day, then the last day, the span between them highlighted; a third tap starts a new range. **Why not the native input:** it renders in the *browser's* locale («mm/dd/yyyy»), which the app cannot set, so a misread date silently sets a window wrong — the same class of defect as the native time input (#3301/#3421). This reverses this spec's earlier «native pickers on touch» line for THIS field; `FlowDateTimeField`'s own mobile-native reasoning (a date+time wheel is thumb-sized and OS-localised) is unchanged for the other `Type="date"` usages, which this change does not touch (listed in the PR).
  - **A one-day lease is allowed** (from = to; the last day is inclusive — a lease that reads «until 31 August» authorises all of the 31st). Owner ruling 2026-10-02.
  - **No past.** The picker disables every day before today **on the studio's calendar** (`StudioTime.Today`), and `HostLease.Propose` refuses a window that starts before the studio's current day (`host_lease.window_in_past`). **Today itself is allowed**: «from today» begins at the studio's start of day, which is already behind «now» as an instant, so the guard compares studio calendar DAYS, never instants. A window that ENDS in the past (end ≤ now) is refused with the same error. A stale form or a direct call therefore cannot create one (compare `schedule.slot_start_in_past`, #3351).
  - **Horizon: 6 months.** The last day may be no later than today + 6 calendar months (studio calendar) — how far ahead a lease can reach, not the maximum length of one lease. The picker disables days beyond it; the domain refuses with `host_lease.window_too_far`. Owner ruling 2026-10-02 (reading «ends no later than today + 6 months» recorded here; the alternative reading — max LENGTH — is a different rule and was not chosen).
  - Submitted as the studio's own day boundaries through `StudioTime`, not raw `DateTime.Parse` in UTC: a lease that reads «until 31 August» must not stop authorising at 03:00 local on the 31st.
  - Until both days are chosen the dock key refuses with «Вкажіть обидві дати.» and the summary line reads the placeholder «Оберіть період».
- **Ціна** — entered in UAH, converted with `Money.FromUah` on submit, mirroring the product/plan forms. Named «Ціна», not «Ставка»: a stake/wage-rate reading fit poorly for what is simply the price a studio charges for the space, and «Ціна» matches the product/plan forms this field already mirrors. **Zero is valid and means the venue hosts for free** (DEC-098) — so the field is `[Required]` with a `>= 0` bound, never `> 0`, and its help text says so rather than leaving a studio to discover that an empty field and a free hall are different things. Negative is refused client-side (`host_lease.rate_negative` is the floor, not the message a person should meet).
- **On success** — full navigation back to the «Оренда» cell, where the new row appears as `Proposed`. No toast, matching the create-form family.

> **#8388 — phone by RentOffer.** An eyebrow «{studio} · оренда» sits above the title (`FlowCreatePanel.Eyebrow`; the studio name is the `studio_name` claim, else the settings read). The chosen span is one compact line UNDER the calendar — «12–26 листопада · 15 днів» (one month shares its name) — and the card's «Що зможе» note repeats as a paragraph below it; from 1024 px the summary card carries both and the form drops them. **Open: the boards draw no «Ціна» field** (the note says the rate is agreed after acceptance), while `ProposeHostLeaseCommand` takes a rate and zero means free (DEC-098) — the field stays until the owner decides.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading (halls + practitioners) | The two selects render disabled with a loading placeholder; the dock's submit key stays disabled until both resolve. |
| forbidden (no studio tenant) | Dedicated `flow-state-panel` — this page is the venue's, and an actor with no tenant has nothing to lease out. |
| no practitioners yet | The Практик select renders its empty-state placeholder and the submit key stays disabled, with a hint pointing at the «Викладачі» cell — an empty picker with a live submit key is a key that cannot work. |
| no halls yet | Not an error: «вся студія» is always offered, so a venue that has never defined a hall can still lease. |
| validation failure | Per-field inline `ValidationMessage`s via `DataAnnotationsValidator`. |
| mutation failure | Inline `flow-inline-message-error`, domain message localized via `DomainErrorLocalizer`; the dock re-enables. |

## What this form deliberately does not offer

- **No recurrence / multi-hall selection.** One lease is one hall (or all of them) for one window — DEC-098 gives no repeat rule, and a UI that batch-creates leases would be inventing one.
- **No rate edit after the fact, anywhere.** `HostLease` has no rate mutator by design: re-pricing means ending the lease and proposing another, so no charge already raised can be retroactively repriced.
