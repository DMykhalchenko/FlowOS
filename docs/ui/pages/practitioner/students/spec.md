# My students (`/practitioner/students`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/students` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherStudentsPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Board** | `canvas/MyStudents.html`, `canvas/MyStudentsEmpty.html`, `canvas/DeskMyStudents.html` — via [`board-index.md`](../../../redesign/board-index.md) |
| **Decision** | D27-T1 (DEC-276/277): «Мої учні» is an item of Меню → Викладання, tabs «Учні · Підписники» |

The teacher's own list of students — the people who come to THEM, whichever studio or hall the class is in — read from the teacher lens of `IPeopleClient` (`GetTeacherPeopleAsync`, actor-scoped, no tenant: PEOPLE-001).

- **Segments (D27-K5, D27-S3):** three numerals under the title — «Ходять · Нові · Зникли» — counted from the first visit with the one constant `ClientSegments.Threshold` (30 days); a person who never attended is in none and is found under «Усі». Pressing a numeral narrows the list; pressing the open one returns to «Усі».
- **Rows:** a disc with the initials, the name, a quiet second line («запрошення · ще не був» for someone who has not attended), and the last visit on the right. Order: the last visit, newest first.
- **«Підписники»:** the people who follow the teacher — names only (the same lens, `Followers`).
- **Empty:** «Учнів ще немає» with the three ways a person becomes one, and «Запросити учня» (→ `/practitioner/students/invite`).
- **Dock (phone):** «Назад · Запросити».
- **Swipe (phone, D15-W4, `Swipe`):** a student who has opened the channel to the teacher swipes to «Написати» → `/me/notifications/c/new?with=<person>`; the conversation keeps its own rules about who may write.

**Studio tag (#7488, DEC-278):** a row whose latest class with the teacher was in a studio shows «<Студія> · студія» under the name, read at display — `ClientRelationshipSummary.LastOccurrenceRef` → Attendance `GetOccurrenceTenantsQuery` → the tenant name. `TeacherClientAct` carries no tenant and does not change (INV-REL-003/005); a class with no studio shows no tag.

**Not built yet (the board draws them):** the rest of the source tag «Де ходить» (особисто · оренда · онлайн), the plan and package on the row, «Чекає оплату», «Контакт розкрито» and the desktop table (`DeskMyStudents`).

**Door:** «Мої учні» is the FIRST tile of «Викладання» in the Menu (D27-T1, DEC-278, #7489; boards `MenuTeacher`, `MenuOwner`, `DeskMenuTeacher`, `DeskMenuOwner`, `DeskMenuOwnerPhoto`, light and dark): «Мої учні · Виплати · Заняття · Напрями» are shown and «Сторінки» goes under «Показати все». The tile leads to `/practitioner/students`. The launcher key follows only after the board PR is merged (AGENTS.md → *Before any UI change*).
