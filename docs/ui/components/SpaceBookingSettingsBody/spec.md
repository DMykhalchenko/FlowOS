# SpaceBookingSettingsBody — spec

| field | value |
|---|---|
| **Type** | `SpaceBookingSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SpaceBookingSettingsBody.razor` |
| **Canon** | page-canon §5a (settings row-law) |
| **Category** | id `space-bookings`, label `Settings.Section.Bookings` («Заняття» / "Classes") in the «Простір» section of `/settings` — Host only |
| **Status** | live (#6957); §5b pass #7062 — help captions and group headings gone |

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
| Скасування не пізніше ніж за (год) | `FlowLineField` `Name="cancellation-window-hours"`, `inputmode="numeric"` — no hint (§5b rule 2) | `IStudioSettingsClient.SetCancellationWindowHoursAsync` → `SetTenantCancellationWindowHandler` → `Tenant.SetCancellationWindowHours` | a non-number: inline error, the box reverts; a negative: `tenant.invalid_cancellation_window` (localized) — **zero is valid** (cancel any time before the start) |
| Час оплати бронювання | `OptionPicker` `payment-timing` (Off · Optional · Required), 3 options → inline chips | `IPaymentProviderConnectionsClient.SetPaymentTimingPolicyAsync` on change (no Save) | a failed write shows nothing — carried over unchanged from the body it moved out of (#2949) |
| Пробне заняття | `OptionPicker` `trial-class` (Off · Free · Discounted); Discounted reveals the `trial-price` `FlowLineField` (UAH) and **Save** stays disabled until it holds a positive number | `SetTrialClassPolicyAsync` on Save; a Free or disabled policy carries no price, a Discounted one carries it in kopecks | inline `flow-inline-message-error`: the Pro refusal reads the Pro-required message, anything else the generic error |

Both groups write **studio-keyed rows through UPSERTing handlers**, so they render only when a `Tenant` is set — with
none, one touch would mint a policy row owned by `TenantId(Guid.Empty)` (#4545).

## Layout (§5b, #7062)

Three rows, no prose between them, each its own label — nothing repeats:

- **Cancellation window** — label «Скасування не пізніше ніж за (год)», no hint.
- **Payment timing** — the `OptionPicker` label «Час оплати» *is* the row title. The group heading «Оплата бронювання» and the paragraph under it are removed: the heading restated the label (rule 1) and the paragraph narrated a three-option picker whose options already read as sentences (rule 2).
- **Trial class** — the picker label «Пробне заняття для новачків» *is* the row title; the heading that repeated it word for word and its intro paragraph are removed. `trial-price` appears under the picker only for Discounted.

Rows are separated by the tonal hairline (`--line-1`), not by headings. Mockup: [`mockup.html`](mockup.html).

**Open (not decided here):** the trial group is *atomic* (mode + price, one **Save**) — §5b rule 4 allows one commit per atomic group, so the Save stays; whether it should become an autosave on the group is the owner's call, not a polish item.

## Parity: teacher ↔ space

The two «Заняття» bodies answer the same question for two kinds of class (the rule for which applies: `docs/ui/pages/settings/spec.md` → *Which cancellation window applies*).

| Setting | Teacher (`teacher-bookings`) | Space (`space-bookings`) | Deviation |
|---|---|---|---|
| Cancellation window | ✓ `PractitionerProfile.CancellationWindowHours`, default 4 | ✓ `Tenant.CancellationWindowHours`, default 4 | none — same label shape, same control, same refusal (non-number reverts; negative refused; **zero valid**) |
| Payment timing | — | ✓ `TenantPaymentPolicy` | the policy aggregate is tenant-keyed; a venue-less class has no tenant, so there is nothing for the teacher body to write. Not a gap in the UI — a gap in the domain |
| Trial class | — | ✓ `TenantTrialPolicy` | same reason |
| Online format / link (Pro) | — (waits for #6978) | — (waits for #6978) | both wait for the same design |
| Visibility | **every** practitioner (a venue-less class needs no studio and no independence) | Host with a space only | the teacher body is not independence-gated, so an *independent* teacher gets the same window row a studio does — the parity the task asked to confirm |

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
