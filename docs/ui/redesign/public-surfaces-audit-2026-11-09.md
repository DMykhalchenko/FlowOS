# Public surfaces — neumorphism scope and audit (prod, 2026-11-09)

Looked at **production** `flowos.in.ua` on 2026-11-09 at 1568 px, light theme, in the owner's browser,
reading only (no booking submitted, no form sent). Pages: `/`, `/pricing`, `/practitioners`,
`/p/marharyta-mykhalchenko`, `/s/syntez` (all five tabs), `/s/syntez/book/{slot}` (the booking
panel), `/account/sign-in`, `/bring-flowos`. **Not checked:** 390 px, dark theme, the online-payment
step, `/p` tabs «Про мене» / «Галерея». Decision: D52-K14 (`decisions-D52-owner-chat.md`). Presentation boards: `canvas/DeskSpaceBookNeu.html` (1440) and `canvas/PublicProfileNeu.html` (390).

## 1. What turns neumorphic — controls only (owner 09.11 11:52)

Cards, panels, text and lists stay flat. Only controls change, by the app's rules (K6/K6c/K6d face =
background under it, one light top-left; K11 outline when pressed; K12 spring + click):

| # | Where | Today | Becomes |
|---|---|---|---|
| N1 | `/p`, `/s` — «Поділитися» | bare glyph | round raised key 40 (on the panel: face = panel) |
| N2 | `/p` — «В обране» | outlined pill next to the CTA | round raised key 56 with ♡, label under it (pressed + K11 outline when saved) |
| N3 | booking panel — «‹» back, «✕» close | bare glyph / small circle | round raised keys 40 |
| N4 | `/practitioners` — «Усі · Викладачі · Простори» | flat tinted segment | K7/K10 switch with the gliding pill (K10e) |
| N5 | `/s` — day strip «пн 9 … нд 15» | text + underline | the K10e switch in its underlined form (seg-tabs): days glide, no layout jump |
| N6 | `/p`, `/s` — price on a class row («500 ₴») | outlined on `/p`, tinted on `/s` — two looks | one look: raised pill 32 (it is the row's booking key); on press K11 |
| N7 | booking panel — «Обліковий запис FlowOS» toggle | old switch | K7 switch (recessed track, raised thumb) |
| N8 | `/account/sign-in` — theme toggle | small glyph | round raised key 40 |
| N9 | every «Записатися» CTA | green fill | **accent** fill (D52-P4), solid, no neumorphic shadow; same height everywhere |
| N10 | secondary pills («Знайти заняття», «Увійти», «Почати», «Сторінка →») | outlined | **stay flat** (rule «ovals are flat», D52-K5) — one outline style everywhere |

Light/dark: the public pages are half photo — a key lying on the photo uses `--key-raise-on-media`
(D52-K6d direction), a key on the panel uses the panel's face (D52-K6e).

## 2. Defects seen on prod

| # | Page | Defect | Evidence |
|---|---|---|---|
| B1 | `/s/…/book/…` (1568) | With the booking panel open, the page's own big «Записатися · найближче» bar stays live behind it — two «Записатися» on screen, different targets | screenshot of the book route, the bar at the bottom of the middle column |
| B2 | booking panel | «Ім'я» and «Номер телефону» share one row; only «Ім'я» has a label above, the phone shows a placeholder only — and the field is half-width | booking panel, form block |
| B3 | booking panel | Scrolled to the end, the panel overlays the page footer (the footer's «Зворотній з…» is cut under it) | same, scrolled |
| B4 | booking panel | «Абонемент» payment option has no price or hint, unlike «Перше заняття · 300 ₴» and «Разово · 500 ₴» | same |
| B5 | `/s` «Викладачі» | one teacher («Мирослава») shows a bare letter with no disc; others have a photo disc — the avatar fallback differs | `/s/syntez`, tab Викладачі |
| B6 | `/s` «Про простір» | contact cells «Мапа · Зателефонувати» then «Instagram» alone on a second row — the grid breaks 2 + 1 | tab Про простір |
| B7 | footer, every page | «Зворотній зв'язок» — the standard form is «Зворотний зв'язок» | footer «Контакти» column |

## 3. Improvements (not defects)

| # | Page | Proposal |
|---|---|---|
| I1 | `/s` «Абонементи» | «Придбати» is a small text link under the price; make it the row's key (raised pill 32, as N6) and show «4 заняття · 30 днів» as the row's second line |
| I2 | `/p` «Розклад» | the list repeats «Середа / Четвер» on every row; group by day with a day header (as `/s`) and show a day strip (N5) |
| I3 | `/practitioners` | two switches stacked («Усі · Викладачі · Простори» and «Усі · Київ»); move the city into a facet pill «Місто · Київ» next to «Онлайн», «Є місця сьогодні» |
| I4 | `/s` day strip | days with no class dimmed; today marked as in the calendar (C9) |
| I5 | `/` hero | the three role cards say «Для викладача →» etc. in small green text; make the whole card the link (bigger target) |
| I6 | booking panel | after «Записатися · 500 ₴» show the next step in words («далі — код у SMS») above the button, so the toggle's consequence is visible |
