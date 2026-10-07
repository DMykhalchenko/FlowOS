# BookingSettingsBody — spec

| field | value |
|---|---|
| **Type** | `BookingSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/BookingSettingsBody.razor` |
| **Canon** | page-canon §5a (settings row-law) |
| **Category** | id `teacher-bookings` (legacy `bookings`), label `Settings.Section.Bookings` («Заняття» / "Classes", renamed from «Бронювання» by #6957) in the «Викладач» section of `/settings` |
| **Status** | live (#6311); §5b pass #7062 — the hint under the field is gone |

Instant-apply line-row, same law as `StudioSettingsBody`/`PersonalInfoSettingsBody` — no dock, no Save
button, the row commits on the change that leaves it.

## What it is

The **teacher's own cancellation window**: how many hours before a class starts a participant's booking can
still be cancelled, for the classes the teacher runs **without a venue** (DEC-119). It is the
practitioner-side counterpart of the studio's window (`SpaceBookingSettingsBody`, #5621 — moved out of `StudioSettingsBody` by #6957) — a venue-less class has
no studio to hold the setting, so the teacher who owns the class does.

**Owner ruling on #6311 (2026-09-26):** the window is a setting of the teacher — not zero, not a platform
default — and a teacher who never set it gets **4 hours** (the same default a studio carries,
`PractitionerProfile.DefaultCancellationWindowHours`).

## Rows

| Row | Control | Commits via | Refusal |
|---|---|---|---|
| Строк скасування, годин | `FlowLineField` `Name="cancellation-window-hours"`, `inputmode="numeric"` — **no hint**: the value shown is the default until the teacher changes it (page-canon §5b rule 2) | `IPractitionerBookingPolicyClient.SetCancellationWindowHoursAsync` → `SetPractitionerCancellationWindowHandler` → `PractitionerProfile.SetCancellationWindowHours` | a non-number: inline error, the box reverts; a negative: `practitioner.invalid_cancellation_window` (localized) — **zero is valid** (cancel any time before the start) |

## Layout (§5b, #7062)

One line-row, nothing under it: the label names the role of the number («Строк скасування, годин»), the control is the explanation, the stored default (4) is the value the box already shows. The «Збережено.» / error line is feedback, not help, and stays. Mockup: [`../SpaceBookingSettingsBody/mockup.html`](../SpaceBookingSettingsBody/mockup.html) (shared with `SpaceBookingSettingsBody` — one file, both bodies, so the parity is visible).

Parity with the studio's twin, row by row: [`SpaceBookingSettingsBody` → *Parity*](../SpaceBookingSettingsBody/spec.md#parity-teacher--space).

## States

| State | Handling |
|---|---|
| loading | the field is disabled until the stored value is read |
| no actor claim / no profile | the field shows the default; a save is a no-op without an actor, and a profile-less actor's write is refused by the handler (`practitioner.profile_not_found`) and shown as the generic save error |
| saved | `flow-inline-message-success` «Збережено.» |
| refused / failed | `flow-inline-message-error`; the field is re-keyed so the box visibly reverts to the stored value (#5793 shape) |

## Visibility

Shown to **every** practitioner — not independence-gated. A venue-less class needs no studio and no
independence, so the setting has nothing to be gated on.

## What is NOT here

The **default online format and room link** (DEC-165): the domain and the Pro-gated handler exist for a teacher, but the row does not — `CreateVenuelessEventPage` cannot create an online class yet, so the default would configure nothing. It lands with that create path (#6978); see `SpaceBookingSettingsBody` → *Parity*.

The window is **read** by the venue-less cancel path (`BookingDetail` «Скасувати» on a venue-less row, the
follow-up half of #6311); this body only sets it. Nothing here changes a studio's own window. Which of the two windows applies to a class is stated once, in `docs/ui/pages/settings/spec.md` → *Which cancellation window applies*.
