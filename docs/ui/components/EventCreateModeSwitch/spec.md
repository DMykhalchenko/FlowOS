# EventCreateModeSwitch — spec

> **Retired (#10828 layer 7f-3a, 2026-12-11):** the component is deleted. Every create entry opens the event wizard, which asks «Організатор» itself (`EventWizardOrganiserRow`, DEC-249).

> **Superseded in part by DEC-204 (D13-W1, W5, owner 2026-10-12):** the form is a five-step wizard; «Організатор» is an underlined segment (the `OptionPicker` of DEC-195 is withdrawn). The control stays on step 1.

> **Superseded by DEC-249 (D21-O1, owner 2026-10-13):** the organiser is the row «Організатор» with the sheet «Хто організовує»; this control and the two entry pages are replaced by one wizard.

| field | value |
|---|---|
| **Type** | `EventCreateModeSwitch` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/EventCreateModeSwitch.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a-event — Event form |
| **Vocabulary** | Editor-Form *(primitive built on `FlowSegmented`)* |
| **Board** | `canvas/EventForm.html`, `canvas/EventWhere.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#7208, DEC-172) — this component had no spec of its own before; it lived only as paragraphs in the two page specs |

## What it is

The **«Організатор»** control on the two create-event forms (`/admin/schedule/new`, `/practitioner/events/new`). It answers **who organises
the event** — the studio, or the person acting for themselves. That is the choice that decides what the rest of the form offers (a studio's
own teachers and spaces, or the person's own address) and **whose plan the Pro gate asks** (DEC-163 item 5, DEC-094): the organiser's, never
the caller's. Until #7208 it was worded as a *place* («У приміщенні | За власною адресою»); the place is a consequence of the choice, not the
choice, and next to the online lock the place wording read as «Pro depends on the address».

## Shape

- A two-segment `FlowSegmented` (`Filled`) with a **visible label «Організатор»** (the `Label` parameter, as «Формат» has) and
  `AriaLabel` «Хто організовує подію?».
- **The segments are names, not nouns.** Segment 0 is the studio's display name («Синтез»); segment 1 is the creating person's own display
  name. Two parallel proper names, no pronouns, no verbs. The word «студія» is not used in the control's wording (owner ruling 2026-10-08;
  the neutral vocabulary of #6941 — Простір / Кімната / Ведучий).
- **Long names truncate, and stay legible.** Each segment is at most half the row, one line, `text-overflow: ellipsis`; the full name is
  the segment's `title` and its accessible name. The label «Організатор» never truncates. At 390px a 30-character name shows its first ~12
  characters and an ellipsis; the person still recognises their own name and their studio's.
- **Fallbacks:** the studio name unavailable → «Простір»; the person's own display name unavailable → «Я». A failed lookup never hides the
  control (it would remove a choice the person has).
- The selected segment is the form the person is on: the studio form selects segment 0, the practitioner form segment 1.
- Selecting the other segment **navigates** (`replace`, so Back does not ping-pong) to the sibling form, carrying `?date=` and nothing else.
  It never navigates on focus.

## When it renders

Exactly as before #7208 — **only where the person has a real choice**: a CREATE form (never edit — the `{SlotId}/edit` routes are separate
pages), the caller has a tenant claim AND holds the Teacher **role** (the Practitioner policy is role-based, and `ActiveFacetRoles` restores
asynchronously — #3337 — so the active facet is the wrong key). It renders nothing for:

| Person | Control | Why |
|---|---|---|
| Studio owner/admin who is also a Teacher | shown | the one case with a choice |
| Studio owner/admin, no Teacher role | hidden | the organiser can only be the studio; «Викладач» still picks who teaches |
| Teacher with no studio | hidden | the organiser can only be themselves |
| Teacher inside someone else's studio (collaboration, no tenant claim) | hidden | out of scope here — see the organiser-model epic (#7209) |

A hidden control is not replaced by a caption: where there is no choice the form shows nothing, and the Pro-lock hint (below) names whose
plan is needed.

## Series and masterclass

There is no venue-less series or masterclass. The control **does not lock** the personal organiser while one is selected (the
`SoloLocked` parameter and its hint «Недоступно для серій і майстер-класів» are removed). Choosing the personal organiser navigates to the
practitioner form, which offers only **Заняття** and **Індивідуальне** — the series and masterclass choices are simply not there, and the
type is «Заняття». This is the control **hiding** what the organiser cannot do, not announcing it. Series and masterclass for a personal
organiser are planned later.

## Placement

First row of the form body, inside `FlowCreatePanel`, **directly above «Викладач»** on the studio form: organiser and teacher are two
different answers there (the studio organises, a chosen teacher teaches) and sit together so the difference is visible. The practitioner
form has no «Викладач» (the creator is the teacher, `SlotOwner.Practitioner`), so the control stands alone above «Тип події».

## Pro lock hints (this control's neighbours)

The online «Формат» lock names whose plan is needed: «Потрібен Pro «<назва>»» when the organiser is the studio, «Потрібен ваш особистий Pro»
when it is the person. The hint is a line under «Формат» that links to the plan page (§4a-event).

## Known limit

None left. The two-segment control this section was written for is replaced by the row «Організатор» and the sheet «Хто організовує» (DEC-249,
D21-O1/O2), which lists «особисто», «мій простір» and one «за запитом» row for every studio the person teaches in (`EventWizardOrganiserRow`,
rows read from active `StudioCollaboration`). A person with several **own** tenants is not a case: a person has one tenant claim, and the owner
closed #7209 on 2026-11-06 without building a selector for it. Reopen with a DEC if that changes.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| default | label + two name segments, current form selected |
| loading names | segments render with the fallbacks («Простір», «Я») and re-render when the names arrive; no layout shift (the segments are half-row each) |
| error reading a name | the fallback stays; the control remains usable |
| empty | not applicable — a hidden control draws nothing |
| long name | ellipsis + `title`, see Shape |
| focus / keyboard | `FlowSegmented`'s own radiogroup behaviour; no extra tab stops |
