# Викладачі (`/me/teachers`) — spec

| field | value |
|---|---|
| **Route** | `/me/teachers` (the old `/settings?active=student-people` leads here) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Student/MyTeachersPage.razor` → `MyTeachersView.razor` |
| **Auth** | auth (a student) |
| **Board** | `MyTeachers`, `MyTeachersNearby`, `MyTeachersNearbyFilter`, `MyTeacherCard`, `MyTeachersEmpty`, `DeskMyTeachers` — via [`board-index.md`](../../../redesign/board-index.md) |
| **Decisions** | D52-X93 (the page), D52-X96 (what the keys do) |
| **Flag** | `Release.Relationships.TeachersPage`, default off |
| **Issue** | #12907 |

## Behaviour

Tabs «Мої · Обрані · Поруч» (`?tab=`), a search, and on «Поруч» the filters «Напрям · Де · Хто · Онлайн» (a dock «Фільтр» below 1024 px). A row opens the card as a sheet (390) or the right panel (from 1024); its place is the URL (`?teacher=`, `&sees=1`).

**Card.** The rows «Наступне», «Відвідування», «Абонемент», «Що бачить»; the heart beside the name adds or takes away «В обране». Four keys — «Написати», «Запит» (the «Шукаю» form to this teacher), «Ще», main «Записатися» (the next class at `/me/event/{id}`, else `/p/{slug}`). «Ще»: «Сторінка викладача» (only with a public page), «Абонементи», «Поділитися», «Закрити контакти». From 1024 px the keys stand in the panel foot (`FlowPanelActions`).

**Page keys.** «Запросити» — the share sheet, or a copied link, with the text and the link of «Почати безкоштовно» in the landing block «Викладачам» (`/account/sign-in?intent=teach`); «Знайти» — the «Шукаю» form. In the head from 1024 px, in the dock's «Дії» below.
