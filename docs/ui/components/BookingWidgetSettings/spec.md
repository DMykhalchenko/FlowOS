# BookingWidgetSettings — spec

> **D43 (DEC-340, DEC-342, owner 2026-10-13):** the component moves from «Інтеграції» to the section «Поділитися й вбудувати» of «Сторінка»; new parameters hall / teacher / discipline and the variant of the button; the button is Pro, the link and the QR are not.

| field | value |
|---|---|
| **Type** | `BookingWidgetSettings` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/Settings/BookingWidgetSettings.razor` · client `Booking/BookingWidgetSettingsClient.cs` · aggregate `FlowOS.Modules.Booking.Domain.Entities.BookingWidgetSettings` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §5a, §5b (settings layout law) · [`../../component-canon.md`](../../component-canon.md) §0a (choice chips), §2 (fields) |
| **Vocabulary** | Settings |
| **Board** | `canvas/WidgetSettings.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | implemented (#7249) |

> **Where it lives (#7634):** Налаштування → «Профіль і сторінка» → «Поділитися й вбудувати» → «Кнопка «Записатися»» (`/settings?place=space&active=space-profile&open=share-button`), no longer in «Інтеграції».

The «Віджет запису» group inside Settings → **Інтеграції** (`?active=integrations`,
`IntegrationsSettingsBody`, Host). It is where a studio declares the sites its booking widget may appear
on, picks the button's colour and the order of the first steps, and copies the code to paste. The widget itself is
[`pages/embed/s/[Slug]`](../../pages/embed/s/[Slug]/spec.md); the decisions behind both are
[ADR-0024](../../../adr/0024-embeddable-booking-widget-is-a-framed-flowos-page.md).

It is a group in the existing body, **not a new settings category**: the owner placed it in Integrations
(2026-10-10), and it sits below the provider connections under its own `.ss-section`-style heading.

## Design rationale

1. **Who & where.** A Host, usually at a laptop — they are about to paste code into their site's editor
   in the next tab. Must still work at 390px.
2. **Primary action.** None at page level (§5b: a settings surface has no primary). The row that
   finishes the job is «Код для сайту» → «Скопіювати».
3. **Placement.** Order is the order of dependency: **sites → colour → first step → code**. Without a declared site
   the widget renders nowhere, so the sites row comes first and the code row tells the truth about
   that instead of handing over a snippet that will show nothing.
4. **Interaction.** Every row commits itself (§5b rule 4). Adding a site opens one inline line-field
   with its own confirm; a colour commits on pick; copy confirms in place («Скопійовано»).
5. **Not adding.** No preview of the whole sheet (the trigger preview is the control's own
   explanation). No language or theme setting (the loader reads them from the host page). No
   statistics. No per-site colour.

## Without Pro (D52-X66d (2), behind `Release.Platform.ProLimits`)

With the limits on the group is open to every studio — no Pro lock — and only the number of sites is limited: «1 з 1 · без Pro» stands in the «Сайти» head; at the limit «+ Додати сайт» gives way to an amber row «Без Pro — кнопка на одному сайті. Щоб додати другий, увімкніть Pro.» with «Спробувати Pro безкоштовно» and «Тариф ›» (both lead to «Тариф»; only «Спробувати Pro» there starts the trial). A studio that declared more sites before keeps them and the widget keeps rendering on each; it may remove one. A second site is refused with `platform.quota_exceeded.widget_sites`. Board: [`WidgetSettingsLimit`](../../redesign/canvas/WidgetSettingsLimit.html) — only its «Сайти» block and amber row are built here; the rest of that board (filters, language, theme, variant) is the board's own later work.

## Rows

| Row | Label · value · trailing control |
|---|---|
| **Сайти** | one row per declared site: the origin as the value, trailing «Прибрати». Last row: add-row «Додати сайт» → an inline line-field (placeholder `https://`) with «Додати» / «Скасувати» |
| **Колір кнопки** | six preset chips (swatch + name) + «Свій» (`OptionPicker`, §0a); «Свій» reveals a hex line-field. To the right of the chips — on narrow, beneath them — the **trigger exactly as it will render**, in the chosen colour |
| **Перший крок** | a two-option `FlowSegmented` at the row's trailing edge: «Напрям» · «Викладач» |
| **Код для сайту** | the snippet in a read-only monospace block, trailing «Скопіювати» |

**Сайти.**
- A site is an **origin**: `https://` + host, optional port. Pasting a full URL is accepted and reduced
  to its origin (`https://studio.example/schedule?x=1` → `https://studio.example`), so the Host can
  paste what is in their address bar. `www.` is not added or removed: `https://studio.example` and
  `https://www.studio.example` are two sites, and a studio reachable at both adds both.
- Refused, with the field kept open and the text preserved: not `https`, a wildcard, an IP literal, a
  value that is not a host at all → «Вкажіть адресу сайту у форматі https://ваш-сайт» / "Enter your
  site's address as https://your-site". A duplicate → «Цей сайт уже додано» / "This site is already
  added". More than five → the add-row is replaced by the state line «Можна додати до п'яти сайтів».
- «Прибрати» removes at once, with the §5a quiet confirmation and an undo for 6 seconds — removing a
  site switches the widget off there, so it is undoable but not behind a dialog.

**Колір кнопки.** The colour is the fill of the trigger button on the studio's site **and of the
confirm key inside the sheet** (owner ruling 2026-10-10); the label ink is chosen for it automatically.

| Preset | Fill | Label ink | Contrast |
|---|---|---|---|
| **Бамбук** / Bamboo — default | `#495e30` | `#ebe2cf` | 5.57:1 |
| **Індиго** / Indigo | `#3a5466` | `#ebe2cf` | 6.18:1 |
| **Слива** / Plum | `#7a4a66` | `#ebe2cf` | 5.44:1 |
| **Цегла** / Brick | `#a04a44` | `#ebe2cf` | 4.58:1 |
| **Сакура** / Sakura | `#c08a7a` | `#181712` | 6.12:1 |
| **Графіт** / Graphite | `#5d5548` | `#ebe2cf` | 5.71:1 |

- The default is «Бамбук» — `--take-ink`, not `--take`: `--take` (`#5e7a3f`) reaches only 3.77:1 with
  either ink, which is the reason §3a's fill is not `--take` either.
- **The rule for any colour, preset or custom:** contrast of the fill against `#ebe2cf` and against
  `#181712` is computed (WCAG relative luminance); the ink with the higher ratio is used; **if neither
  reaches 4.5:1 the colour is refused** — «З цим кольором напис на кнопці погано читається. Оберіть
  темніший або світліший.» / "The button label is hard to read on this colour. Pick a darker or a
  lighter one." The previous colour stays in force. The refusal is the domain's (`#7249`), not only
  the form's.
- «Свій» takes `#rrggbb`. Anything else: «Вкажіть колір у форматі #rrggbb».
- The chips are §0a choice chips; the swatch is a 14px disc inside the chip, so a chip's selected
  state is the chip's own tonal plane, never the swatch colour — colour alone never says «selected».

**Перший крок.** Which choice the visitor meets first (owner ruling 2026-10-10): «Напрям» — discipline,
then teacher (default) — or «Викладач» — teacher, then discipline. Commits on toggle, with the §5a
quiet confirmation. No caption: the two words are the explanation (§5b rule 2). It takes effect the next
time the widget is opened; the snippet does not change.

**Код для сайту.**

```html
<script async src="https://{flowos-origin}/embed/v1/booking-door.js"></script>
<booking-door studio="{slug}"></booking-door>
```

- `{flowos-origin}` is the app's own public origin, `{slug}` the studio's — rendered, not typed.
- The studio may put its own label between the tags (`<booking-door studio="…">Записатися на йогу</booking-door>`)
  and set `lang="uk|en"` or `theme="light|dark"` on the element; without them the loader follows the page's
  `<html lang>` and the visitor's colour-scheme preference. The settings screen shows the plain snippet only.
- **«Що показати» and «Вигляд» (#7636, DEC-342 items 1–3, board `WidgetSettings`).** «Що показати» is one choice — «Усі заняття» / «Зал» / «Викладач» / «Напрям» — and, for the last three, one option from the space's own halls, teachers and taught disciplines. «Вигляд» is «Заливка» / «Контур». Neither is stored: they are put into the snippet as the attributes `hall`, `teacher` (the id of the hall / instructor), `discipline` (the discipline as the classes carry it) and `variant="outline"` (nothing for the fill), HTML-escaped, and the preview above is drawn from the same two values, so the code and the preview cannot disagree. A choice with nothing to pick from says so and adds no attribute. The loader passes the values to `/embed/s/{slug}`, which narrows the read; a value that names nothing lists nothing.
- Neither the colour nor the step order is in the snippet: both are read from the studio's settings
  when the widget loads, so changing them later needs no re-paste.
- «Скопіювати» writes both lines to the clipboard and relabels to «Скопійовано» for 2 seconds
  (`aria-live="polite"`).
- **No site declared yet** → the block is not shown; in its place the state line «Додайте сайт, щоб
  отримати код» / "Add a site to get the code". It reports a state (settings spec, #7172), so it is
  not the help caption §5b rule 2 deletes.

## States

| State | What renders |
|---|---|
| **Loading** | three row-height skeletons |
| **Pro-locked** (tenant not on Pro) | the group heading, a lock-icon row «Віджет запису доступний у тарифі Pro» / "The booking widget is available on the Pro plan", and a CTA to `/admin/settings/billing/plans`. No colour, no first step, no snippet — the `ShopSettingsBody` pattern. A studio that *was* Pro keeps its saved sites and colour; they return with the plan, and meanwhile the widget on its site shows nothing. **Its declared sites stay listed under the lock, each with «Прибрати»** — taking a site away is the one change a lapsed studio may still make — but with no undo and no add-row, since putting a site back needs the plan |
| **Empty** (Pro, no site) | «Сайти» with only the add-row; «Колір кнопки»; «Перший крок»; the state line in place of the code |
| **Ready** | all four rows |
| **Save failed** | the row keeps the entered value and shows «Не вдалося зберегти. Спробуйте ще раз.» under it |
| **Forbidden** | the body's existing `IntegrationsSettings.ForbiddenBody` — this group adds nothing to it |

## Accessibility

- The group is a `<section>` labelled by its heading. Site rows are a list; «Прибрати» is named with
  its site («Прибрати https://studio.example»).
- The colour picker is a radio group (`OptionPicker`); each option's accessible name is the preset's
  name, not its hex.
- The snippet block is `tabindex="0"`, selectable, with `aria-label` «Код для сайту»; copying does not
  depend on a hover affordance.
- All targets ≥ 44px. Chips wrap at 390px; the preview drops beneath them.

## Composition

- **Composes:** `FlowSegmented`, `FlowLineField`, `AssistRow` (the locked row), `FlowErrorState`, `FlowIcon`. The colour
  chips are the component's own radio buttons in §0a's chip language, **not** `OptionPicker`: a preset needs an arbitrary
  hex swatch, and `PickerOption.Color` names only the element palette (`flow-el-*`).
- **Composed by:** `IntegrationsSettingsBody`.

## Strings (new — `AdminResource`, prefix `WidgetSettings.`)

| Key | uk | en |
|---|---|---|
| `WidgetSettings.Heading` | Віджет запису | Booking widget |
| `WidgetSettings.Sites` · `.AddSite` · `.Add` · `.Remove` | Сайти · Додати сайт · Додати · Прибрати | Sites · Add a site · Add · Remove |
| `WidgetSettings.Colour` · `.Custom` | Колір кнопки · Свій | Button colour · Custom |
| `WidgetSettings.FirstStep` · `.FirstStep.Discipline` · `.FirstStep.Teacher` | Перший крок · Напрям · Викладач | First step · Discipline · Teacher |
| `WidgetSettings.Scope` · `.Scope.All` · `.Scope.Hall` · `.Scope.Teacher` · `.Scope.Discipline` · `.Scope.None` | Що показати · Усі заняття · Зал · Викладач · Напрям · Ще немає з чого обрати — спершу додайте. | What to show · All classes · Hall · Teacher · Discipline · Nothing to pick from yet — add one first. |
| `WidgetSettings.Variant` · `.Variant.Fill` · `.Variant.Outline` | Вигляд · Заливка · Контур | Look · Filled · Outline |
| `WidgetSettings.Code` · `.Copy` · `.Copied` | Код для сайту · Скопіювати · Скопійовано | Code for your site · Copy · Copied |
| `WidgetSettings.NeedSite` | Додайте сайт, щоб отримати код | Add a site to get the code |
| `WidgetSettings.ProLocked` | Віджет запису доступний у тарифі Pro | The booking widget is available on the Pro plan |

## Discrepancies / backlog

- **The studio's colour is drawn without an inline style.** `InlineStyleCspGuardTests` refuses a `style=""` attribute in
  any component, and a colour chosen by a studio cannot be a stylesheet rule. The swatches and the trigger preview are
  therefore SVG shapes with a `fill` **attribute**, and the label ink — one of exactly two values — is a class
  (`bws-trigger--light-ink` / `--dark-ink`). The embed page (#7250) needs the same technique for its confirm key.
- **«Скопіювати» needs a secure context.** `navigator.clipboard` exists only on https (and localhost); elsewhere the key
  does nothing and the label does not change — the block stays selectable by hand. Production is https; the live probe's
  browser reaches the dev server over plain http, so the clipboard write itself was verified by a component test, not live.
- **The undo line** offers «Повернути» for 6 seconds and is replaced by the next removal; it is not a queue.
- `IntegrationsSettingsBody` has no component spec of its own; its provider rows are specified only by the row in
  `pages/settings/spec.md`. This file covers the widget group and does not backfill that.
