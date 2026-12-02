# BookingSettingsBody — spec

| field | value |
|---|---|
| **Type** | `BookingSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/BookingSettingsBody.razor` |
| **Canon** | page-canon §5a (settings row-law) |
| **Category** | id `teacher-bookings` (legacy `bookings`), label `Settings.Section.Bookings` («Заняття» / "Classes", renamed from «Бронювання» by #6957) in the «Викладач» section of `/settings` |
| **Status** | live (#6311); §5b pass #7062 — the hint under the field is gone; layout reworked #7157 |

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

One line-row, nothing under it: the label names the role of the number («Строк скасування, годин»), the control is the explanation, the stored default (4) is the value the box already shows. The «Збережено.» / error line is feedback, not help, and stays. Mockup: the old `mockup.html` (removed, #8174 — see `board-index.md`) (shared with `SpaceBookingSettingsBody` — one file, both bodies, so the parity is visible).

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

## Layout — offline part open, online an accordion (#7157, supersedes the two-accordion layout of #7124)

The online/offline split is the page's one structure, and it is drawn at the level it is felt:

| Part | Contents | Default |
|---|---|---|
| **General / offline** — *not* an accordion, **no caption** | the cancellation-window row, then a **«Встановити за замовчуванням»** switch row for offline classes | always open — it is the common, obvious part, so it needs no heading to be found |
| **Онлайн** — `FlowAccordion`, the Pro info right-aligned in its header | the room-link field, then a **«Встановити за замовчуванням»** switch row for online classes | collapsed |

The accordion title is just «Онлайн». The Pro requirement is told on the **right of the header** (`FlowAccordion`'s `HeaderAside` slot), so it is visible while the panel is collapsed: for a non-Pro teacher a «Pro» pill, «Доступно в Pro.» and the link «Перейти» (`/practitioner/settings/billing/plans`, #11976); for a teacher who has Pro, nothing — they have it. The cancellation window is a general setting, not tied to a format, which is why it lives in the open part.

**Without Pro the online controls stay visible but inert**: the link field and the online switch are `Disabled`, and the header aside above carries the «Pro» pill, «Доступно в Pro.» and «Перейти», so the capability is discoverable rather than hidden or silently active. Nothing is written without Pro (the body checks `ISubscriptionBillingClient…GrantsPro`, and the handler still refuses at the write). With Pro they work as below.

**Not here yet (open, split out of #7124):** teacher-side *payment timing* and *trial class* parity with the studio. They exist only per tenant (`TenantTrialPolicy`, `PaymentTimingPolicy`) — `PractitionerProfile` has no such fields — so they need a domain slice (field + handlers + tests, who applies the policy when booking a venue-less class, what «trial» means without a venue) before any control. Tracked as #7135 (sequenced after #6612, which gives a venue-less booking a payment subject).

## Default format and room link (DEC-165, #6978; switches #7157)

One stored value — the format `/practitioner/events/new` opens with (`ClassFormat.Online`, or null on the wire = offline) — is expressed by **two switch rows**, one per part, each a line row — the label «Встановити за замовчуванням», then a `role="switch"` control (component-canon §2 Switch, the shape of `StudioSettingsBody`'s provider switch; 44px hit area). Not an `AssistRow`: its avatar and ellipsis-truncated title clipped the label at 390px: offline in the open part (`name="default-offline"`), online in the accordion (`name="default-online"`). They replaced the `OptionPicker` `default-class-format`; the picker's label key is gone from this body (the studio's twin keeps its picker).

**They behave as a radio group rendered as switches.** Exactly one is on, always, so a default always exists: the switch of the current default is on and **disabled while on** — it changes only by switching the other one on, which turns it off. Turning the other one on is the commit (`IClassDefaultsClient.SetForTeacherAsync` → `SetPractitionerClassDefaultsHandler`, keeping the stored link). Nothing stored reads as offline on.

The room link is a `FlowLineField` `name="default-meeting-link"`, `type="url"`, inside the online accordion; it commits on change through the same client.

**Pro is asked at the write, not pre-checked**: a change INTO online or a link without Pro is refused with `platform.pro_required`, the switches revert to the stored value (re-read) and the status line carries a «Перейти на Pro» link to `/practitioner/settings/billing/plans` (#11976). For a non-Pro teacher the online switch is additionally disabled, so the refusal is the server's backstop, not the usual path. A bad link shows the slot's own `schedule.meeting_link_*` message and reverts the box. Switching back to offline with no link is always allowed.

**Wording.** The offline format reads «Офлайн» everywhere user-visible (`CreateSlot.FormatInPerson`, uk; "Offline", en) — it replaced «Очно» (#7157); «Онлайн» is unchanged. Spelled with one ф.

## What is NOT here

A default per discipline (DEC-165 item 8).

The window is **read** by the venue-less cancel path (`BookingDetail` «Скасувати» on a venue-less row, the
follow-up half of #6311); this body only sets it. Nothing here changes a studio's own window. Which of the two windows applies to a class is stated once, in `docs/ui/pages/settings/spec.md` → *Which cancellation window applies*.
