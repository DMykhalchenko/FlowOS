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

The **studio's own rules for the classes held in it**: how many hours before a class starts a client's booking can
still be cancelled, when a booking is paid for, and whether newcomers get a trial class. The cancellation window used to be a row
inside «Профіль простору» (`StudioSettingsBody`, #5621), and the other two groups rendered inside «Біллінг»
(`PaymentsSettingsBody`); the settings tree (`docs/ui/pages/settings/spec.md`) puts it under
«Заняття», next to the teacher's own window (`BookingSettingsBody`, `teacher-bookings`).

Which of the two windows applies to a class is one rule, stated in
`docs/ui/pages/settings/spec.md` → *Which cancellation window applies*: a class **with a studio** answers
to the studio's window (this body); a class **with no studio** answers to its teacher's.

## Rows

| Row | Control | Commits via | Refusal |
|---|---|---|---|
| Скасування не пізніше ніж за (год) | `FlowLineField` `Name="cancellation-window-hours"`, `inputmode="numeric"`, hint stating what the number means | `IStudioSettingsClient.SetCancellationWindowHoursAsync` → `SetTenantCancellationWindowHandler` → `Tenant.SetCancellationWindowHours` | a non-number: inline error, the box reverts; a negative: `tenant.invalid_cancellation_window` (localized) — **zero is valid** (cancel any time before the start) |
| Час оплати бронювання | `OptionPicker` `payment-timing` (Off · Optional · Required), 3 options → inline chips | `IPaymentProviderConnectionsClient.SetPaymentTimingPolicyAsync` on change (no Save) | a failed write shows nothing — carried over unchanged from the body it moved out of (#2949) |
| Пробне заняття | `OptionPicker` `trial-class` (Off · Free · Discounted); Discounted reveals the `trial-price` `FlowLineField` (UAH) and **Save** stays disabled until it holds a positive number | `SetTrialClassPolicyAsync` on Save; a Free or disabled policy carries no price, a Discounted one carries it in kopecks | inline `flow-inline-message-error`: the Pro refusal reads the Pro-required message, anything else the generic error |

Both groups write **studio-keyed rows through UPSERTing handlers**, so they render only when a `Tenant` is set — with
none, one touch would mint a policy row owned by `TenantId(Guid.Empty)` (#4545).

## States

| State | Handling |
|---|---|
| loading | the field is disabled and the policy groups are absent until the stored values are read; they are re-read only when the tenant changes |
| no tenant | the cancellation field is disabled and shows the default; the two policy groups do not render; nothing is queried |
| saved | `flow-inline-message-success` «Збережено» |
| refused / failed | `flow-inline-message-error`; the field is re-keyed so the box visibly reverts to the stored value (#5793 shape) |

## Visibility

Host only, with a space (`SettingsTree.IsVisible`, section «Простір»). The tenant is the one
`SettingsPage` resolves for the whole section and passes down — the same `Tenant` parameter
`MembershipPlansSettingsBody` takes.

## What is NOT here (yet)

The **online format and link** (Pro) wait for #6978, which designs a class whose venue is a link.
