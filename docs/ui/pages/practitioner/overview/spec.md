# Teaching overview (`/practitioner/overview`) — page spec

> **D25 (DEC-269, owner 2026-10-13):** the overview of a teacher — the same period and numbers over every class the teacher leads or owns, whoever organises it; «Де ви ведете»; «надійшло» is only what is paid to the teacher; the teacher's own «Запити на заняття» instead of the aggregate «Попит».

| field | value |
|---|---|
| **Route** | `/practitioner/overview` |
| **Page file** | `Practitioner/TeacherOverviewPage.razor`; the frame and the body are the space's (`Shared/OverviewFrame.razor`, `Shared/OverviewBody.razor`); the read model is `ITeacherOverviewClient` (#7463) |
| **Layout** | `PractitionerGateLayout` |
| **Auth** | the `Practitioner` policy (a teacher); an instructor with no account has no overview (DEC-254) |
| **Archetype** | Dashboard — the page-canon §6 exception of `admin/analytics` |
| **Board** | `canvas/OverviewTeacher.html` (phone). **No board** for the desktop and for the empty state: the page keeps the phone column and the `OverviewEmpty` text until they are drawn |
| **Status** | built — layer 2 of #7468. **No entry from the menu:** the boards `MenuPlacesTeach` / `MenuPlacesTeachAll` carry no «Огляд» row |

The numbers, their rules and the weeks are those of [`admin/analytics`](../../admin/analytics/spec.md) (*The overview of a teacher*, #7463). What differs on the page:

- The plate reads «Викладання · <name of the teacher>». There is no sections row (a teacher has none on the boards).
- «надійшло» carries «лише оплати вам» and no split; «Заповненість» and «Нові учні» are over the teacher's own classes only (D25-K2).
- **Де ви ведете** — one row per place: a space the teacher hosts, «Особисто», or a studio; the note says whom the class pays («оплата простору / вам / студії»), the value is the attendance, the bar is its share of the fullest place. A foreign studio is named and counted, nothing else of it is shown.
- **Запити на заняття** — the number of open requests addressed to the teacher («N нових») and a way to their list (`/me/feed?group=bookings&view=interest`); the row has no number when there is none.

## Teacher section row (#13595)

Board `DeskOverviewTeacher`, ratified by the owner on 2026-12-27: from 768 px the row «Огляд · Учні · Виплати · Сторінка» (`TeacherSectionNav`) stands in the head, the current section large, in place of the page title, which stays for a screen reader. Below 768 px there is no row. «Виплати» opens `/me/feed?group=payments`, «Сторінка» the teacher's public page `/p/{slug}` (without one, «Профіль і вхід»).
