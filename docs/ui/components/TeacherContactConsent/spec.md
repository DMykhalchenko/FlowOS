# TeacherContactConsent — spec

> **D28 (DEC-283, owner 2026-10-13):** the disclosure is an override per edge on top of the global setting («Що бачить <ім'я>»).

| field | value |
|---|---|
| **Type** | `TeacherContactConsent` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/TeacherContactConsent.razor` |
| **Host** | the header block of the student lens of [`PeopleSettingsBody`](../PeopleSettingsBody/spec.md) (owner ruling 5, DEC-162) |
| **Issue** | #6560 (DEC-153 piece 1) · moved out of `TeacherChannelSettingsBody` by #6950 · #7118 · #7152 (DEC-170) |
| **Status** | shipped; «Взяти з профілю» added by #7118 (DEC-169); both channels at once, inline take/remove by #7152 (DEC-170) |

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
