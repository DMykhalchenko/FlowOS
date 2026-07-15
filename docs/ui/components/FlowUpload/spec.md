# FlowUpload — spec

| field | value |
|---|---|
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowUpload.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (controls) · §4a (editing surface) · §1 (touch + danger) |
| **Status** | spec-done (#2662) — **new component**; it did not exist, which is the whole point |
| **Replaces** | `Gallery`'s `.gallery-add-label` · `Profile`'s `.pf-av-input` · `VenuesPage`'s `.ven-photo-input` · `CreateSlotPage`'s `.cs-cover-*` |

## Why this exists

The owner said the photo-upload controls "are not styled everywhere". They are not — and they
**cannot be**, because until now **there was nothing for them to look like.**

Four surfaces each hand-rolled an uploader with its own class names and its own chrome: the gallery,
the avatar, the hall photo, the class cover. Four copies of one idea, drifting independently — and
each copy re-derived the same two traps from scratch:

- **`InputFile` has no working `disabled`** (#2487): `disabled="@(...)"` on it renders unconditionally,
  so the **`<label>` is the real interactive surface** and disabling must happen there.
- **A string parameter passed without `@` is a literal** (#2658): `Removing="_removing"` handed the
  Gallery the nine characters `_removing` instead of the field. `IsAddDisabled` is
  `Uploading || Removing is not null`, so «Додати фото» rendered **disabled from the day it shipped**.
  A practitioner could never add a photo. It compiled; every test passed; the button was simply dead.

A fifth copy would have re-derived them again. **One control, so the traps are solved once.**

## The law

1. **The trigger is a `<label for>`, never a bare `<InputFile>`.** The native input is the mechanism;
   the label is the control. Disabling, focus, and chrome all live on the label (#2487). The input is
   hidden via **`.fu ::deep .fu-input`** — `::deep` is REQUIRED and must not be removed (#2821): `<InputFile>`
   is a child component, so Blazor CSS isolation never stamps FlowUpload's `b-*` scope on the `<input>` it
   renders, and a plain scoped `.fu-input {}` matches nothing — the raw "Choose File" chrome then shows on
   every platform. #2662 removed the `::deep` believing FlowUpload "owning" the input was enough; it is not.
2. **A trigger is a canon primary: no fill.** component-canon — *"no fills on primary controls"*. It is
   glowing TAKE-coloured text (`.flow-button-primary`'s clothes), never a solid plate. The gallery's
   was a filled green plate until #2662; that was the one loud, filled button in a product whose
   primaries never fill.
3. **The accept list is the server's allowlist, not `image/*`.** A picker that offers HEIC to a server
   that refuses it produces a raw error the user cannot act on (#2651).
4. **A size guard before the upload, not after.** The rejection must be a localized message, in place.
5. **State set:** idle · picking · uploading (with the preview reserving the final dimensions — zero
   layout shift) · error-with-retry · max-reached. **Never a spinner where the image will be.**
6. **Touch:** trigger ≥ 44 × 44 px hit area.

## Parameters

| parameter | type | note |
|---|---|---|
| `OnUpload` | `EventCallback<InputFileChangeEventArgs>` | the file arrived |
| `Accept` | `string` | mirrors the server allowlist (§3 above) |
| `MaxBytes` | `long` | guarded client-side; rejection is localized |
| `Label` | `string` | the trigger's text |
| `Disabled` | `bool` | **one** flag. Callers pass their own busy state; the control does not infer it from a nullable string, which is how #2658 happened |
| `Preview` | `string?` | data-URI or media URL shown at final dimensions |
| `Error` | `string?` | rendered in place, with a retry affordance |

`Disabled` is a `bool` on purpose. The Gallery's `Removing`-as-`string?` is exactly what let a literal
silently mean "disabled forever" — a bool cannot be handed a field name and stay true.

## Members (the four surfaces)

| surface | what it uploads | max | accept |
|---|---|---|---|
| `Gallery` | practitioner gallery photo (≤ 12) | 5 MB | jpeg · png · webp |
| `Profile` | avatar | 5 MB | jpeg · png · webp |
| `VenuesPage` | hall photo | 5 MB | jpeg · png · webp |
| `CreateSlotPage` | class cover (#2095) | 5 MB | jpeg · png · webp |

Any surface that needs different limits states them here rather than styling its own control.

## Discrepancies

- **The four hand-rolled uploaders are still in the tree** until each is migrated (#2662). A guard fails
  the build on a raw `<InputFile>` outside this component, so the fifth copy cannot be written.
