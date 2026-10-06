# TeacherContactConsent — spec

| field | value |
|---|---|
| **Type** | `TeacherContactConsent` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/TeacherContactConsent.razor` |
| **Host** | the header block of the student lens of [`PeopleSettingsBody`](../PeopleSettingsBody/spec.md) (owner ruling 5, DEC-162) |
| **Issue** | #6560 (DEC-153 piece 1) · moved out of `TeacherChannelSettingsBody` by #6950 |
| **Status** | shipped, unchanged in behaviour — only its home moved |

The grammar below is carried over **verbatim** from the retired `TeacherChannelSettingsBody` spec (the file was
deleted when «Доступ вчителів» became part of «Люди»; this section is the part of it that was not about the list).
Class prefix is `tcc-` (was `tcs-`).

## Student's own contact-disclosure consent (DEC-153 piece 1, #6560)

DEC-153 gates a teacher's read of a student's contact on TWO things: the edge's own
`IsChannelOpen` (the safety valve above) AND a separate, explicit choice by the student of WHAT
to disclose. This section is that second half — the consent control only. **Nothing here renders
a contact to a teacher** — that is `StudentDetail`'s own gated read (#6562), a different task that
depends on this one and on the platform disclosure audit (#6561).

**Deliberately NOT sourced from the account** (DEC-153 decision #2): the phone/email the student
signed in with (`SecuritySettingsBody`'s own row) is never itself disclosable. A student who wants
teachers to reach them re-enters the value here, as its own separate, revocable choice — the same
reasoning `PersonalInfoSettingsBody`'s `SocialMediaLink` field already lives by (an account fact
and a disclosed-to-others fact are not the same fact, even when their values happen to match).

**Placement — the top of this category, above the teacher list.** The choice is per-STUDENT, not
per-teacher-edge (every teacher who currently holds channel-right sees the same disclosed contact,
or none) — a single control belongs above a list keyed by something else, not inside a row of it.
This category is also where the fact "some teachers can reach me" already lives, so "what they see
when they do" reads as the same subject, not a second, unrelated setting bolted on.

- **Control** — `FlowSegmented` (`Filled="true"`, the §4a form-segmented-toggle treatment
  `RecordPaymentSheet`'s payer-mode toggle already uses for a mode choice): three segments,
  `Localizer["TeacherChannel.ContactNone"]` / `ContactPhone` / `ContactEmail`, bound to the
  student's current `TeacherContactDisclosureKind` (`StudentProfileDto.TeacherContactDisclosureKind`).
- **Value field** — shown only when the active segment is Phone or Email: one `FlowLineField`
  (`Type="tel"`/`"email"` respectively), pre-filled from `DisclosedTeacherPhone`/`DisclosedTeacherEmail`
  when already set. Switching segments swaps the field, it does not stack two fields.
- **Save** — instant-apply on the segment change (None commits immediately — there is no value to
  collect) and on the value field's blur/change (mirrors `PersonalInfoSettingsBody`'s per-row
  autosave law, page-canon §5a: no page-level Save button here either). Routed through
  `IStudentClient.SetTeacherContactDisclosureAsync` → `StudentProfile.SetTeacherContactDisclosure`.
  A refused write (`student.teacher_contact_phone_invalid` / `_email_invalid`) surfaces inline,
  `flow-inline-message-error`, same vocabulary as every other settings category's autosave; the
  segment visually reverts to the last-saved kind (mirrors `PersonalInfoSettingsBody`'s `@key`-bump
  revert on a refused display-name write) rather than staying on a choice that did not actually save.
- **Hint** — a line under the control naming the scope in plain words: shown only to teachers who
  currently hold channel-right, per `TeacherChannel.ContactHint`. This is the same fact the list
  below demonstrates, said once in words before the list demonstrates it in rows.

### States

| State | Handling |
|---|---|
| **None (default)** | segment on «Немає», no value field rendered — the state every profile starts in; no disclosure exists until the student sets one |
| **Phone / Email set** | segment on the matching option, value field pre-filled from the stored value |
| **Switching segment** | value field swaps instantly (client-side only) — nothing saves until the None segment is committed or the value field itself commits |
| **Save error** | inline `flow-inline-message-error` above the control; segment reverts to the last-saved kind |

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
