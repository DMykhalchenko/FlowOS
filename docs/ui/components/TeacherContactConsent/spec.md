# TeacherContactConsent — spec

> **D28 (DEC-283, owner 2026-10-13):** the disclosure is an override per edge on top of the global setting («Що бачить <ім'я>»).

| field | value |
|---|---|
| **Type** | `TeacherContactConsent` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/TeacherContactConsent.razor` |
| **Host** | the header block of the student lens of [`PeopleSettingsBody`](../PeopleSettingsBody/spec.md) (owner ruling 5, DEC-162) |
| **Issue** | #6560 (DEC-153 piece 1) · moved out of `TeacherChannelSettingsBody` by #6950 · #7118 · #7152 (DEC-170) · «Мої викладачі» (per-teacher sheet, removal): #7501 on top of #7500 |
| **Status** | the global consent control shipped; «Взяти з профілю» added by #7118 (DEC-169); both channels at once, inline take/remove by #7152 (DEC-170) · «Мої викладачі» (per-edge sheet and removal): #7501, on top of #7500 |

The grammar below is carried over **verbatim** from the retired `TeacherChannelSettingsBody` spec (the file was
deleted when «Доступ вчителів» became part of «Люди»; this section is the part of it that was not about the list).
Class prefix is `tcc-` (was `tcs-`).

## Student's own contact-disclosure consent (DEC-153 piece 1, #6560)

DEC-153 gates a teacher's read of a student's contact on TWO things: the edge's own
`IsChannelOpen` (the safety valve above) AND a separate, explicit choice by the student of WHAT
to disclose. This section is that second half — the consent control only. **Nothing here renders
a contact to a teacher** — that is `StudentDetail`'s own gated read (#6562), a different task that
depends on this one and on the platform disclosure audit (#6561).

**Sourced from the account only by an explicit action** (DEC-153 decision #2 as refined by DEC-169, #7118): the phone/email the student signed in with (`SecuritySettingsBody`'s own row) is never itself disclosable — having one discloses nothing. «Взяти з профілю» copies the account value into the field **once**; the usual commit (blur/change) is what saves it. The two are not linked: a later edit in «Безпека» does not change what teachers see. Social links are not a source.

**Placement — the top of this category, above the teacher list.** The choice is per-STUDENT, not
per-teacher-edge (every teacher who currently holds channel-right sees the same disclosed contact,
or none) — a single control belongs above a list keyed by something else, not inside a row of it.
This category is also where the fact "some teachers can reach me" already lives, so "what they see
when they do" reads as the same subject, not a second, unrelated setting bolted on.

**Both channels, independently (#7152, DEC-170).** The control is two flat line-fields, always shown — **Номер телефону** and **Email** — with no segmented control (the owner's review: a mode switch hid one of two things the student can plainly fill). Each field discloses on its own: filling one never clears the other, and the student may disclose neither, one or both.

- **Fields** — two `FlowLineField`s (`Type="tel"` / `"email"`), pre-filled from `DisclosedTeacherPhone` / `DisclosedTeacherEmail`. Both are rendered whatever the stored state is; there is no "None" state to pick.
- **Inline action (`tcc-take`)** — one text button in the field's `Trailing` slot, 44 px hit area, per field:
  - field **empty** and the account holds a value for it (phone ← `FlowOSUser.PhoneNumber`, e-mail ← `FlowOSUser.Email`) → «Взяти з профілю» copies it in and saves through the same path as typing;
  - field **has a value** → the button becomes «Видалити» (`TeacherChannel.ContactRemove`) and clears that field, saved through the same path as saving it empty. No confirm dialog: it narrows what teachers see and the student can type it back;
  - field empty and no account value → no button (absent, not disabled).
- **Save** — instant-apply on each field's blur/change and on the inline action (mirrors `PersonalInfoSettingsBody`'s per-row autosave law, page-canon §5a: no page-level Save button). Routed through `IStudentClient.SetTeacherContactDisclosureAsync(channel, raw)` → `StudentProfile.SetTeacherContactDisclosure`; a blank value clears that channel only. A refused write (`student.teacher_contact_phone_invalid` / `_email_invalid`) surfaces inline, `flow-inline-message-error`, and the field reverts to the last-saved value (`@key`-bump, as `PersonalInfoSettingsBody` does on a refused display-name write).
- **No hint line.** The sentence «Показується лише вчителям з відкритим доступом до вас.» (`TeacherChannel.ContactHint`) is removed, with the segmented-control keys (`ContactAria`, `ContactNone`, `ContactPhone`, `ContactEmail`) — the scope is what the list below demonstrates.

### States

| State | Handling |
|---|---|
| **Nothing disclosed (default)** | both fields empty; each offers «Взяти з профілю» when the account has the matching value |
| **One disclosed** | that field filled, its button reads «Видалити»; the other field untouched |
| **Both disclosed** | both fields filled, both buttons read «Видалити» |
| **Save error** | inline `flow-inline-message-error` above the fields; the failing field reverts to its last-saved value |

## «Мої викладачі» — the per-teacher surface (DEC-283, #7501)

The global control above stays: it is what a teacher the student has not yet decided about inherits. DEC-283 adds the place where the student decides **per teacher**, and moves the student's list of teachers out of «Люди» (the student lens of [`PeopleSettingsBody`](../PeopleSettingsBody/spec.md) is retired when #7501 ships; «Люди» stays for a teacher and a space).

**Boards** (the only visual source; index: `board-index.md` → `TeacherContactConsent`): list `MyTeachers` / `DeskMyTeachers`; empty `MyTeachersEmpty` / `DeskMyTeachersEmpty`; the sheet `TeacherShare` / `DeskTeacherShare`; the confirmation `TeacherShareRemove` / `DeskTeacherShareRemove`. On 1440 the list is on the left and the sheet's content is a panel on the right; on 390 it is a sheet. A sheet is a URL place (R5) and has no «Назад» key (D52-E2).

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

## Not built in this task

- A restore/"re-open channel" action — the domain has no such command (see *Domain grounding* above);
  inventing one here would assert a product decision this issue does not make.
- Telling the teacher their channel-right was revoked (`RelationshipChannelRevoked` has no consumer;
  DEC-123 point 3's own delivery-pipeline question, addressed by a separate DEC rather than by this
  surface — see `docs/domain/decision-log.md`).
- Sorting, filtering, or paging the teacher list (no DoD requirement; the query returns the full set).
- **Rendering the disclosed contact to a teacher** — `StudentDetail`'s tel/mailto reach glyphs are
  #6562, a separate task blocked on this one and on the platform-scoped disclosure audit (#6561, DEC-153
  piece 2). This task ships the consent state and its student-facing control only.
- Auditing a read of the disclosed contact — that is `PlatformContactDisclosure` (#6561, Compliance
  module), not this surface. Setting or clearing a consent is not itself a "read" and writes nothing
  there.
