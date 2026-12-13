# «Кнопка запису» on a studio's own site

Trace ID: TRC-FEATURE-BOOKING-001
Boards: WidgetSettings.html, WidgetSettingsLimit.html, EmbedButton.html, Widget.html, WidgetBook.html, WidgetBookDone.html
Decisions: DEC-340, DEC-341, DEC-342, ADR-0024
account: stand.host@demo.flowos.ua
screens:
- settings = /settings?active=integrations
- panel = /embed/s/demo-stand

Taken on the demo seed with `Release__Booking__EmbedWidget=true`; the panel's dark shot is `/embed/s/demo-stand?theme=dark` (see the README). `settings` shows the top of «Інтеграції»; the group «Віджет запису» is lower in the same panel.

## For whom

A studio host on the plan with the button (Pro), who has a site of their own and wants a visitor to book a class without leaving it. The visitor — someone with no FlowOS account yet — is the second reader: they see the panel.

## What it does

The host declares the sites that may show the button, picks its colour and look, says what the button shows (all classes, one hall, one teacher or one discipline) and copies two lines of code to paste on the site. On the site the visitor taps the button, a panel opens over the page with the studio's classes, and they book there. The mark of the way they came (`button`) travels with the booking, so the host sees where bookings come from.

## Steps

1. The host opens «Налаштування → Інтеграції → Віджет запису» and adds the address of the site. Shot: `settings`.
2. They pick the colour, the first step, **«Що показати»** (and one hall, teacher or discipline from their own lists) and **«Вигляд»** (filled or outline). The preview and the code change together, because both are drawn from the same choices.
3. They copy the code and paste it on the site: the loader `<script>` and the `<booking-door>` element, with `studio` and, if chosen, `hall` / `teacher` / `discipline` and `variant="outline"`.
4. The visitor taps the button and the panel opens with only what the button was set to show. Shot: `panel`.

## Rules

| Rule | Where it comes from |
|---|---|
| The button on a site is Pro; the link, the QR and the poster are on every plan | DEC-340 (K-6) |
| The entry mark is `button` in `utm_source` with `utm_medium=flowos`; it is first-touch | DEC-341 |
| The widget takes `hall`, `teacher`, `discipline` on the read and the variant of the button; a value that names nothing lists nothing, never the whole schedule | DEC-342 |
| The choice of what to show and the look are not stored; the code the host copies is what carries them | `docs/ui/components/BookingWidgetSettings/spec.md` |
| No internal id of a person stands in the markup the widget serves to the page | ADR-0024 |
| A site that is not declared cannot frame the panel | ADR-0024 |

## What is not there, and why

- **The settings are not yet under «Поділитися й вбудувати».** DEC-340 moves them there from «Інтеграції»; the page is `#7634`, waiting on a board the owner ratifies.
- **A hall or a teacher is named by its id in the code,** not by a readable slug: neither has one. The board's sample shows slugs; confirming which is wanted is open on `#7636`.
- **No second look of the panel** (only the button has the filled and the outline variant).
