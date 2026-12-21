# EventWizardQuotaIndicator — spec

| field | value |
|---|---|
| **Type** | `EventWizardQuotaIndicator` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Pages/Scheduling/EventWizardQuotaIndicator.razor` (+ `.razor.css`) |
| **Canon** | `component-canon.md` §4e (the «Ліміт» indicator, D17-Q2…Q4, DEC-231); `docs/ui/pages/admin/schedule/new/spec.md` step 3 «Де» |
| **Board** | `canvas/EventWhereOnline.html`, `canvas/EventWhereQuota.html`, `canvas/NewSpaceQuota.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | new (#7373); drawn by `EventWizardWhereStep`, read and acted on by `EventWizardHost` (#7373, second slice) |

## What it is

The indicator **«Ліміт»** on the step «Де» of the event wizard, right of the caption «Формат». It says whether the week of the chosen date still
has room for an online class without Pro, and opens a glass panel that explains the limit. It **explains and has no button of its own**: the one
«Активувати Pro» is the dock key of the step (D17-Q4, spec CR-2).

## API

| parameter | type | notes |
|---|---|---|
| `Quota` | `OnlineWeekQuota?` | the answer of `IOnlineWeekQuotaClient` (the Scheduling count that `MoveOnline` also uses, D18-C8). `null`, or `Limit` null (Pro) → **nothing is drawn** |
| `Today` | `DateOnly` | the owner's today — decides which weeks of the strip are past and which is current |

The host draws the component **only when the format includes online** (Онлайн, Онлайн + офлайн); for Офлайн it does not render it at all.

## The host (`EventWizardHost`)

- **When it asks:** on step 3, for a **new** class whose format has an online part and which this person creates — not for an edit (the format is fixed there) and not for a
  request offered to a studio (the studio's count is its own when it takes the class). It asks again on entering the step and on a change of the format, so a date
  changed on step 2 is read when the person comes back to step 3.
- **Whose week:** a personal class counts against its teacher; any other against the studio (`OwnerTenant`).
- **A series** is sent as its anchor and its shape (frequency, count or until-date); `GetOnlineWeekQuotaHandler` expands it with `CreateSlotSeriesHandler.StartsOf`, the
  rule the save walks, so the first taken week it shows is the one the save would refuse.
- **The dock:** a taken week turns «Далі» into «Активувати Pro» (`Wizard.Quota.Activate`); «Чернетка» stays. The key goes to the tariff (`/practitioner/settings`) and what
  was typed is kept in `EventWizardSession` for the way back (taken once, only by the same studio), the way the premises wizard keeps its hall.
- **A read that fails** shows no indicator and blocks nothing; the save refuses by the same count.

## The flat forms

`CreateSlotPage` (#12412) and `CreateVenuelessEventPage` (#12409) draw the same indicator on the line of the caption «Формат» and turn their save key into «Активувати Pro»
on a taken week. What was typed is kept in the circuit for the way back (#12419, `FlatFormSession`), as the wizard keeps it: it returns once, when the same address opens again for
the same studio or person. A full page load (a payment on the provider's page, a refresh) starts clean.

## Behaviour

- **Closed:** the text «Ліміт» and a dot. Free — green dot (`--take`), taken — terracotta dot (`--ouchre`), and the text becomes «Ліміт · зайнято», so the
  state is never colour alone. The hit area is ≥ 44 × 44 px, the dot stays small.
- **Open (tap):** a glass panel under the caption, right-aligned (blur 18 px, 1 px border, soft shadow — the layer rule of D13):
  1. «Без Pro · 1 онлайн на тиждень» (the number is the limit)
  2. the status «вільно» (green) / «зайнято» (terracotta)
  3. the strip of the weeks of the month of the checked week, one cell per Monday–Sunday week with its day range («13–19»): **past — grey, the current
     week — highlighted, future — outline** (D17-Q3)
  4. the row «Pro — без ліміту. Офлайн — завжди без ліміту.»
- **Closing:** a second tap on the indicator, `Esc`, or a tap outside the panel. Focus returns to the indicator.
- **A series** shows the first taken week (the host passes the answer for every start of the series; the read returns the first taken week).
- **Not added:** a «Pro» badge (owner, Q4), a button inside the panel, a count of used classes, any animation beyond the panel's entrance.

## States

| state | closed | open |
|---|---|---|
| free | «Ліміт» · green dot | status «вільно» |
| taken | «Ліміт · зайнято» · terracotta dot | status «зайнято» |
| Pro / offline | not drawn | — |

## Accessibility

The indicator is a `button` with `aria-expanded` and `aria-controls`; its accessible name carries the state («Ліміт: вільно»). The panel is
`role="dialog"` (non-modal) with `aria-label` = its first line. The strip is a list; the current week is `aria-current="date"`.
Contrast: terracotta text uses `--ouchre-ink`, never `--ouchre` (washi-tokens).

## Tests

`tests/Component/FlowOS.Tests.Component/EventWizardQuotaIndicatorTests.cs`.
