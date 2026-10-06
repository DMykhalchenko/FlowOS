# SpaceBookingSettingsBody — spec

| field | value |
|---|---|
| **Type** | `SpaceBookingSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SpaceBookingSettingsBody.razor` |
| **Canon** | page-canon §5a (settings row-law) |
| **Category** | id `space-bookings`, label `Settings.Section.Bookings` («Заняття» / "Classes") in the «Простір» section of `/settings` — Host only |
| **Status** | live (#6957) |

Instant-apply line-row, same law as `BookingSettingsBody` and `StudioSettingsBody` — no dock, no Save
button, the row commits on the change that leaves it.

## What it is

The **studio's own cancellation window**: how many hours before a class starts a client's booking can
still be cancelled, for the classes held **in the studio**. It used to be a row inside «Профіль простору»
(`StudioSettingsBody`, #5621); the settings tree (`docs/ui/pages/settings/spec.md`) puts it under
«Заняття», next to the teacher's own window (`BookingSettingsBody`, `teacher-bookings`).

Which of the two windows applies to a class is one rule, stated in
`docs/ui/pages/settings/spec.md` → *Which cancellation window applies*: a class **with a studio** answers
to the studio's window (this body); a class **with no studio** answers to its teacher's.

## Rows

| Row | Control | Commits via | Refusal |
|---|---|---|---|
| Скасування не пізніше ніж за (год) | `FlowLineField` `Name="cancellation-window-hours"`, `inputmode="numeric"`, hint stating what the number means | `IStudioSettingsClient.SetCancellationWindowHoursAsync` → `SetTenantCancellationWindowHandler` → `Tenant.SetCancellationWindowHours` | a non-number: inline error, the box reverts; a negative: `tenant.invalid_cancellation_window` (localized) — **zero is valid** (cancel any time before the start) |

## States

| State | Handling |
|---|---|
| loading | the field is disabled until the stored value is read |
| no tenant | the field shows the default; nothing is queried and a change is a no-op |
| saved | `flow-inline-message-success` «Збережено» |
| refused / failed | `flow-inline-message-error`; the field is re-keyed so the box visibly reverts to the stored value (#5793 shape) |

## Visibility

Host only, with a space (`SettingsTree.IsVisible`, section «Простір»). The tenant is the one
`SettingsPage` resolves for the whole section and passes down — the same `Tenant` parameter
`MembershipPlansSettingsBody` takes.

## What is NOT here (yet)

The tree also assigns **час оплати бронювання** and **пробне заняття** to this category
(`docs/ui/pages/settings/spec.md`, row H11). They are written by `PaymentsSettingsBody`, which renders
inside «Біллінг» (#6953) and keeps them there until the split lands; this body does not duplicate them.
The **online format and link** (Pro) wait for #6978, which designs a class whose venue is a link.
