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
- **Who is listed (#9279, owner ruling 2026-11-01):** a person with no name of their own and no contact opened to this teacher is not listed at all, in the list, the counts and the card — nothing to show on the row, nothing to do with it (`TeacherStudentSegments.IsKnown`). A person with a name, or with an opened contact, is listed. A listed person with no name is drawn «Без імені» (owner ruling 2026-11-01: a contact is NOT put in place of a name; the contact lives on the card).
- **«Підписники»:** the people who follow the teacher — names only (the same lens, `Followers`).
- **Empty:** «Учнів ще немає» with the three ways a person becomes one, and «Запросити учня» (→ `/practitioner/students/invite`).
- **Dock (phone):** «Назад · Запросити».
- **Card (#9279, board `MyStudentCard`, route `/practitioner/students/{PersonId}`):** a row is a link to the card of that student. Built from the teacher lens row: the disc and name, the line «особисто · з березня · контакт розкрито», «Написати» when the channel is open, and «Відвідування · N · останнє …». Dock «Назад». **«Подзвонити» (#9279, DEC-153 / DEC-271):** shown on the card only when the student disclosed the phone to this teacher, the channel is open and the account has a phone; the card's read (`IPeopleClient.GetTeacherStudentPhoneAsync`) writes the platform disclosure record when it returns a phone, a refusal writes nothing; no e-mail door. **«Навчання» (#9279):** one line, «<план> · N з M» — the person's active enrolment in THIS teacher's own learning plan (required steps done of all, the plan's name read from the path); no line without a plan; the line is not a link yet. **«Наступне» (#9279, DEC-392):** «ср, 19:00 · Вечірня віньяса» — the soonest class that has not begun, is not cancelled or a draft, whose slot this teacher OWNS and the student is booked on with their account (a studio's class does not count even when the teacher leads it); read once when the card opens (`IOwnedUpcomingClassReader`); no line without one; not a link yet. **Note (#9279, DEC-393):** «Нотатка · бачите лише ви» — a two-row field under the lines, the teacher's own private note about the person (never the studio's note, never shown to the person); saves where it is left (no «Зберегти» on this card); an inline error if saving failed. **Not built yet:** «Записати на план» (no board for choosing the plan), «Змінити» and the dock key «Записати».
- **Swipe (phone, D15-W4, `Swipe`):** a student who has opened the channel to the teacher swipes to «Написати» → `/me/notifications/c/new?with=<person>`; the conversation keeps its own rules about who may write.

**Source line (#7488, #7489; D27-T2/T3, DEC-278):** under the name a row says where the person came to the teacher the last time — «особисто», «онлайн», «оренда · <зал>» (a hall the teacher rents), «<Студія> · студія» (a class of the studio's own) — read at display: `ClientRelationshipSummary.LastOccurrenceRef` → Attendance `GetOccurrenceSlotsQuery` → Scheduling `ISlotOriginReader` (whose class it is, its venue, its format) → the tenant name. Studio-owned → studio; practitioner-owned with a venue → rental; without a venue, online → online, else in person (hybrid counts as in person). `TeacherClientAct` carries no tenant and does not change (INV-REL-003/005). A row whose class could not be read shows no line.

**Contact and payment (#7489; PEOPLE-005, PEOPLE-006 of the people read model):** a row knows whether the contact is shared (`ContactShared`) and whether the person owes the teacher for the teacher's own class (`AwaitingPayment`). The desktop table shows the first as the column «Контакт» and both as the two filters «Контакт розкрито · N» and «Чекає оплату · N» above it; pressing the open one returns to all. The phone rows do not draw them.

**Not built yet:** the package of a teacher — the owner decided it may belong to a teacher, not only to a space (a new domain piece with its own DEC and Feature), so the row is hidden until then (D52-S5).

**Desktop table (#7489, board `DeskMyStudents`):** from 1024 px the same rows are a table — Учень (name, and the plan «план N з M») · Де ходить · Контакт · Останнє · Відв. (the number of the teacher's classes the person came to). Not drawn yet: the search, the title of the plan, and the card of the student on the right (on desktop a row opens the same page).

**Door:** «Мої учні» is the FIRST tile of «Викладання» in the Menu (D27-T1, DEC-278, #7489; boards `MenuTeacher`, `MenuOwner`, `DeskMenuTeacher`, `DeskMenuOwner`, `DeskMenuOwnerPhoto`, light and dark): «Мої учні · Виплати · Заняття · Напрями» are shown and «Сторінки» goes under «Показати все». The tile leads to `/practitioner/students`. The launcher key follows only after the board PR is merged (AGENTS.md → *Before any UI change*).
