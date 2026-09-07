# TeacherChannelSettingsBody — spec

| field | value |
|---|---|
| **Type** | `TeacherChannelSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/TeacherChannelSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a (`AssistRow` — the shared row law; here an inline-action settings row, trailing `FlowButton` offering revoke) · §4a (settings — no page-level primary action, no dock, each row acts on itself) |
| **Page canon** | Rendered inside `/me/settings` only (`Student/SettingsPage.razor`) — revoking a teacher's channel-right is the STUDENT's own action (RES-009); there is no teacher-side equivalent, unlike `FollowersSettingsBody` which is shared because either role can be followed |
| **Vocabulary** | Settings *(drum-cell body — the «Доступ вчителів» category detail)* |
| **Эталон** | none — first surface for this domain concept; modeled directly on `FollowersSettingsBody`'s ratified shape (the direct structural precedent, itself modeled on `ClientRelationshipsSettingsBody`) |
| **Primitives** | `AssistRow` (§6a, `Icon="role-teacher"`) · `FlowButton` (`FlowButtonStyle.Destructive`, the row's only action) |
| **Related** | `FollowersSettingsBody.razor` (direct structural precedent — a private, self-only list ring category with a per-row inline-saving action, no dock, no restore path for the destructive one) · `TeacherStudentEdge` aggregate (`FlowOS.Modules.Relationships.Domain.Aggregates`) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Issue** | #5329 — DEC-123 point 3's channel-right delivery follow-up |
| **Status** | shipped — read + per-teacher revoke. No canon existed for this surface before this task |

## Purpose

The student's own safety-valve surface over `TeacherStudentEdge.IsChannelOpen` (DEC-123 point 3,
RES-009 privacy keystone): a list of every teacher who currently holds channel-right for me, with a
per-row control to revoke it. `RevokeRelationshipChannelHandler` existed with **no caller anywhere in
`src/Web/`** before this task (tracked as an orphan under #2559/#5329) — this body is the first and
only caller, together with the new `GetTeachersWithOpenChannelForStudentQuery`.

Reached at `/me/settings?active=teacherChannel`, a category in the student Settings ring (§5a: a ring
of tabs, line-rows below, no dock — each row acts on itself).

## Domain grounding — one-way, deliberately (do not invent a restore action)

Unlike `FollowersSettingsBody`'s block/unblock pair, `TeacherStudentEdge` exposes exactly one
transition: `RevokeChannel()`, and it is idempotent, not reversible — there is no "re-open channel"
command anywhere in `Relationships.Application` (confirmed by reading `IEdgeRepository` and the
`Commands/` folder before writing this spec). A revoked edge therefore has nothing left for the
student to manage, and the row **disappears from the list** rather than flipping to a second visual
state the way a `FollowerRowDto` row does — `GetTeachersWithOpenChannelForStudentQuery` filters to
`IsChannelOpen == true` at the query layer (`IEdgeRepository.GetTeachersWithOpenChannelForStudentAsync`),
so a revoked teacher is simply absent on the next read, not rendered disabled.

- Read: `GetTeachersWithOpenChannelForStudentHandler.HandleAsync(GetTeachersWithOpenChannelForStudentQuery(StudentId))`
  → `IReadOnlyList<PlatformActorId>`, then each teacher's `PractitionerProfileDto` (`IPractitionerClient
  .GetOwnProfileAsync`) for `DisplayName` — a teacher's profile is always Practitioner, never Student,
  unlike a `FollowerRowDto` which may resolve either way.
- Write: `RevokeRelationshipChannelHandler` (`RevokeRelationshipChannelCommand(StudentId, TeacherId)`),
  idempotent — revoking an edge that is already revoked (a retried command, or a second click racing the
  first) is a no-op on the aggregate and raises no duplicate event (`TeacherStudentEdge.RevokeChannel()`).
- `TeacherChannelRowDto(TeacherId, DisplayName)` (`FlowOS.Web.Relationships.ITeacherStudentEdgeClient`) —
  the Web-layer projection this body renders; both handlers were already registered
  (`RelationshipsInfrastructureExtensions.cs`), this task adds the Web-layer caller (ADR-0014
  scope-isolated, mirroring `TeacherStudentEdgeClient`'s existing `EstablishAsync`/`SeverAsync`).

## Archetype call — Settings, not Feed

Per-touch canon check (AGENTS.md, `frontend-ux` skill): a management list of a bounded, self-owned set
(teachers who can reach me) with one inline-saving destructive action per row is the same shape §4a
defines for Settings, and the same shape `FollowersSettingsBody`/`ClientRelationshipsSettingsBody`
already use for the analogous "list of people I have a relationship with, one action per row" surface.

## Row content (DoD)

Each row is an `AssistRow` with `Icon="role-teacher"` (the role glyph already shipped for `FlowIcon`,
distinguishing a teacher row from `FollowersSettingsBody`'s generic `Icon="clients"`):

- **Title** — `DisplayName`, or a muted fallback label when it resolves empty (a teacher edge whose
  `PractitionerProfile` lookup returns nothing — an edge case, not expected in practice today).
- **Trailing** — a `FlowButton`: `Localizer["TeacherChannel.Revoke"]` (`FlowButtonStyle.Destructive`).
  No secondary state — there is no un-revoke. Disabled while its own row's action is in flight (a
  `HashSet<PlatformActorId>` of in-flight teacher ids), same shape as `FollowersSettingsBody`'s `_saving`
  set.

## States

| State | Shown |
|---|---|
| **Loading** | `aria-busy` text line, `TeacherChannel.Loading` |
| **Empty** | `TeacherChannel.EmptyTitle` + `TeacherChannel.EmptyHint` — states that no teacher currently holds channel-right, not "no data" (also the state a student lands in immediately after revoking their last/only teacher) |
| **Populated** | the `AssistRow` list above, in the query's own order (no explicit sort requirement — mirrors `GetStudentsForTeacherAsync`'s unordered shape) |
| **Action error** | an inline `role="alert"` message above the list; on success the row is REMOVED from the list (not flipped to a second visual state, since there is no second state to flip to) |

No dock, no page-level primary action (§4a) — each row's button is the entire interaction surface.

## Not built in this task

- A restore/"re-open channel" action — the domain has no such command (see *Domain grounding* above);
  inventing one here would assert a product decision this issue does not make.
- Telling the teacher their channel-right was revoked (`RelationshipChannelRevoked` has no consumer;
  DEC-123 point 3's own delivery-pipeline question, addressed by a separate DEC rather than by this
  surface — see `docs/domain/decision-log.md`).
- Sorting, filtering, or paging the teacher list (no DoD requirement; the query returns the full set).
