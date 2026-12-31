# Викладачі (`/me/teachers`) — spec

| field | value |
|---|---|
| **Route** | `/me/teachers` (the old `/settings?active=student-people` leads here) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/MyTeachersPage.razor` → `src/Web/FlowOS.Web.UI/Components/Pages/Student/MyTeachersView.razor`; in the app `src/App/FlowOS.App/Components/Pages/TeachersPage.razor` over `/api/me/teachers` (#13923) |
| **Auth** | auth (a student) |
| **Board** | `MyTeachers`, `MyTeachersNearby`, `MyTeachersNearbyFilter`, `MyTeacherCard`, `MyTeachersEmpty`, `DeskMyTeachers` — via [`board-index.md`](../../../redesign/board-index.md) |
| **Decisions** | D52-X93 (the page), D52-X96 (what the keys do) |
| **Flag** | `Release.Relationships.TeachersPage`, default off |
| **Issue** | #12907 |

## Behaviour

Tabs «Мої · Обрані · Поруч» (`?tab=`), a search, and on «Поруч» the filters «Напрям · Де · Хто · Онлайн» (a dock «Фільтр» below 1024 px). With nobody in «Мої», «Поруч» starts with one line saying why (board `MyTeachersEmpty`). A row opens the card as a sheet (390) or the right panel (from 1024); its place is the URL (`?teacher=`, `&sees=1`).

**Taught through a space (D52-X108(5), DEC-283, flag `Release.Feed.NextClass`).** «Мої» also lists a teacher whose class the student attended (marked present) through a space, when they have no teacher edge of any kind — a removed teacher stays removed. The row says the space, has no swipe key, and opens the public card (`MyTeacherCardPublic`): no «Написати», no «Що бачить», no contact. Name, directions and «Сторінка» come from the teacher's public page only when there is one a stranger may open (published, not a phone-shaped address, not locked); without it the row carries the name on the space's roster, the card has no «Сторінка» and no «В обране», and «Записатися» opens the nearest class (#13728). The same rule gives the edge card its public-page keys. «Обрані» follows it too: a followed teacher with no public page is a name alone (so the heart can be taken off), a locked account is not listed (#13732). The screen «Що бачать викладачі й простори» does not list them.

**Card.** The rows «Розклад» (the public page `/p/{slug}`, only when there is one; the classes left this week and the disciplines), «Наступне» (opens the booked class at `/me/event/{id}`), «Відвідування» (no page behind it, plain text), «Абонемент» (opens `/me/memberships` when one is running), «Що бачить»; the heart beside the name adds or takes away «В обране». Four keys — «Написати», «Запит» (the request form to this teacher), «Ще», main «Записатися» (the next class at `/me/event/{id}`, else `/p/{slug}`). «Ще»: «Сторінка викладача», «Абонементи», «Поділитися», «Закрити контакти» (the page and the share only with a public page). From 1024 px the keys stand in the panel foot (`FlowPanelActions`).

**Page keys.** «Запросити» — the share sheet, or a copied link, with the text and the link of «Почати безкоштовно» in the landing block «Викладачам» (`/account/sign-in?intent=teach`); «Знайти» — the catalogue (`/practitioners`, D52-X108). In the head from 1024 px, in the dock's «Дії» below.

## «Що бачить» on a space of «Мої» (#13604, D52-X100, D52-V1)

The card of a space in «Мої» carries «Що бачить»: what the spaces' switches in «Безпека» open (phone, email), the same
rule a space's client card reads. The row leads to `/settings?active=security`; under it «Простори бачать лише те, що ви
відкрили.» Without the release flag of the spaces' switch neither is drawn. The board's «ви відкрили <date>» line is not
drawn: the switch keeps no date the page reads.

## The row of a space of «Мої» (#13605, board DeskMyTeachers)

The mark of a space is a square with its logo, on the row, on its card and in «Поруч»; its initials when it has none or the
file does not load (D52-P7, #13789).

«Де» is the space's district (in the reader's language), else its city; «Наступне» the nearest class of its schedule,
read in one batch for all the spaces of «Мої» and left empty when the read fails or there is no class. On the phone the
place stands after «простір» in the second line and the class on the right.

## In the app (#13923)

The app draws the same view at the same address. The person is the token's, and the page is read by `/api/me/teachers` in one request; while the release flag is off the answer says so
(`settingsOnly`) and the app shows the older list, as the web does. Closing a card or a sheet goes back to the place it was opened from, so «Назад» on the list leaves the page; a card opened by a
link gives its place in the history to the list. On the return from the browser the page is read again. A key whose page the app does not have opens the web.
