# TeacherContactConsent — spec

> **DEC-391 (owner, 2026-11-01):** the contact a teacher sees is accepted at sign-up, on by default, and read from the account itself; two switches beside the phone and the e-mail in «Безпека» turn it off, and «Мої викладачі» (DEC-283) narrows it per teacher. The old control — two fields, «Взяти з профілю», one stored copy — is retired (#7501).

| field | value |
|---|---|
| **Type** | a family of surfaces, no longer one component: «Мої викладачі» (`MyTeachersSettingsBody`), the switches in «Безпека» (`SecuritySettingsBody`), the sentence on the name step (`NewAccountGateBody`) |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/Settings/MyTeachersSettingsBody.razor`, `SecuritySettingsBody.razor`, `NewAccountGateBody.razor` |
| **Issue** | #6560 (DEC-153 piece 1, the retired control) · #7118 · #7152 · «Мої викладачі» and the switches: #7501 on top of #7500 |
| **Status** | shipped by #7501 (layers 1–6). The file keeps its name because boards, decisions and the board index cite it |

## What a teacher sees, and who decides

DEC-153 gates a teacher's read of a student's contact on the edge's `IsChannelOpen` and on the student's own choice of WHAT is shown. DEC-391 settles the second half:

| Layer | Who decides | Where | Stored as |
|---|---|---|---|
| The account's own phone / e-mail | the student | «Безпека» → the phone and e-mail rows | the account (`FlowOSUser`) — the only copy |
| Whether teachers see a channel at all | the student, once per channel | «Безпека» → «Показувати викладачам» under each row | `StudentProfile.ShareContactPhone` / `ShareContactEmail`; **on for a new profile**, an existing one keeps what it had disclosed |
| Whether ONE teacher sees a channel | the student, per teacher | «Мої викладачі» → the sheet «Що бачить <ім'я>» | `TeacherStudentEdge.PhoneDisclosureOverride` / `EmailDisclosureOverride` (null = inherit); can only narrow |
| Whether the link exists | the student | «Мої викладачі» → «Прибрати з моїх викладачів» | `TeacherStudentEdge.IsChannelOpen` (one-way, INV-REL-007) |

The read (`GetStudentContactForTeacherHandler`) answers with **permissions**, in this order: open channel, then the student's flag, then the per-teacher override. The value is the account's, read by the caller and only for a permitted channel; an audit record (`PlatformContactDisclosure`) is written by that caller when a contact is returned (#6562).

## «Безпека» — «Показувати викладачам» (DEC-391 item 4)

Boards `SecurityFull` (both on) and `SecurityFullShareOff` (phone off). A sub-row under the **Телефон** row and under the **E-mail** row, indented to the row's text: the label and a switch. Instant apply (page-canon §5a) through `IContactSharingClient` → `SetStudentContactSharingCommand`; a refused write leaves the switch where it was and shows `flow-inline-message-error`.

- **No switch** for a channel the account does not have, and none for a person who has never been a student (no `StudentProfile`): there is nobody to show it to.
- **Off** means no teacher sees that channel, whatever a per-teacher override says; the value stays on the account.

## Sign-up — one sentence (DEC-391 item 1)

Board `SignUpName`. On the name step (`NewAccountGateBody`): «Викладачі, з якими ви запишетесь, бачитимуть ваш телефон і email; це можна змінити в налаштуваннях.» No checkbox — signing up is the acceptance. **Known limit:** only the phone sign-up passes this step; a sign-up through Google, Facebook or Telegram and the guest registration on a booking page do not show it yet (no board draws it there). A profile created on any path is on by default.

## «Мої викладачі» — the per-teacher surface (DEC-283, #7501)

The student's global choice (above) is what a teacher the student has not yet decided about inherits. DEC-283 adds the place where the student decides **per teacher**, and DEC-283 moved the student's list of teachers out of «Люди» (its student lens is gone; «Люди» stays for a teacher and a space).

**Boards** (the only visual source; index: `board-index.md` → `TeacherContactConsent`): list `MyTeachers` / `DeskMyTeachers`; empty `MyTeachersEmpty` (opens on «Поруч», D52-X93); the sheet `TeacherShare` / `DeskTeacherShare`; the confirmation `TeacherShareRemove` / `DeskTeacherShareRemove`. On 1440 the list is on the left and the sheet's content is a panel on the right; on 390 it is a sheet. A sheet is a URL place (R5) and has no «Назад» key (D52-E2).

**Reached at** Меню → Моє → «Мої викладачі».

### The list

- **Teachers** — one row per `TeacherStudentEdge` with `IsChannelOpen` (`GetTeachersWithOpenChannelForStudentQuery`). Under the name what is visible, from the effective disclosure (`GetStudentContactForTeacherHandler`, #7500): «бачить телефон» / «бачить email» / «бачить телефон і email» / «лише повідомлення у FlowOS». A row opens the sheet.
- **Spaces** — read-only, one row per space where a `Client` exists for the person; under the name «імʼя й телефон із запису · власник і адміністратори» (DEC-032, D27). No sheet, no action: erasure of data at a space is a request for erasure, not here (D28-M4).
- **A rented slot shows the teacher, not the space** (DEC-276): a booking on a slot owned by a practitioner creates the teacher's edge and no `Client` at the host space, so the space is not listed for it.
- **Footnote** — «Викладачі бачать лише те, що ви відкрили. Простір отримує імʼя й телефон, коли ви записуєтесь на його заняття.»

### The sheet «Що бачить <ім'я>»

- **Телефон** and **Email** — two switches, each `SetEdgeContactDisclosureCommand(channel, show)` (#7500). A switch is **on** when the teacher sees that channel; a channel the student never disclosed globally is shown off and cannot be turned on from here (an override only narrows; **no board draws this state — it is drawn before code**). Turning a switch back to the global value stores `null`.
- **Повідомлення у FlowOS — «завжди»**, not a control: the right to write follows the link (DEC-262), not a disclosure.
- **Instant apply** per switch, no Save button (page-canon §5a); a refused write reverts the switch and shows `flow-inline-message-error`.
- **«Прибрати з моїх викладачів»** opens the confirmation. On a closed channel the teacher is no longer in the list, so the sheet is unreachable.

### The confirmation

Title «Прибрати <ім'я>?»; text «<ім'я> не бачитиме контакт і не зможе писати. Записи лишаються. Повернути звʼязок — лише новим записом або її запрошенням.»; the red action «Прибрати з моїх викладачів» and «Скасувати». **It is irreversible and says so** (INV-REL-007: `IsChannelOpen = false` is terminal): the action is `RevokeRelationshipChannelHandler`, the edge row stays, the bookings stay. After it the sheet closes and the row leaves the list.

### Empty (D29-E5, DEC-286)

Title «Поки нікого»; one line: a teacher appears here after a booking or an accepted invitation, and the phone is not visible until the student opens it; two numbered ways; one action «Знайти заняття». The empty state is not a hint to disclose.

### States

| State | Handling |
|---|---|
| **Loading** | the list's skeleton rows; the sheet is not offered |
| **List** | teachers, then spaces; counts in the section headers |
| **Sheet** | the teacher's two switches; one write in flight disables only that switch |
| **Write refused** | the switch returns to its stored value, inline error |
| **Confirm** | the removal text; «Скасувати» and Esc close it with no change |
| **Removed** | the row leaves the list; no toast that promises a way back |
| **Empty** | per D29-E5 above |

## Not built

- A restore / «re-open the link» action — the domain has no such command (INV-REL-007 makes a closed channel terminal).
- Telling the teacher their link was removed (`RelationshipChannelRevoked` has no consumer; DEC-123 point 3).
- Sorting, filtering or paging the teacher list.
- **Rendering the contact to a teacher** (`StudentDetail`'s tel / mailto glyphs) and its audit — #6562 and `PlatformContactDisclosure` (#6561, Compliance).
- The sentence on the Google / Facebook / Telegram sign-ups and on the booking-page registration (no board).
- A 1440 board for «Безпека» and for the name step (`DeskSettings` has no body).
