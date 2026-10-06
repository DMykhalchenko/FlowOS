# «Люди» — Unified People List Blueprint

Parent epic: #6941 (settings reorganisation). Issue: #6949. Consumer: #6950 (UI).
Status: Design proposed; open questions below need an owner ruling before #6950 starts.
Related:
- `docs/architecture/domain/practitioner-client-relationship-blueprint.md` — §4–7, §13 (edges, acts, privacy)
- `docs/domain/decision-log.md` — DEC-011, DEC-097, DEC-105, DEC-153
- `docs/adr/0014-web-client-scope-isolation-for-circuit-scoped-dbcontext.md`
- `docs/ui/pages/settings/spec.md` — the unified tree this list lives in

## Decision in one line

«Люди» is a **viewer-seat read model composed in `FlowOS.Web`**: no new aggregate, no new
module, no new table, no new domain event. Every action delegates to the handler of the
aggregate that owns the row.

Why not a module: the dependency graph shows `Web` as the only node that references CRM,
Relationships and Memberships together; every module points only at `BuildingBlocks`. A
«People» module would add a sibling-module edge. Why not merge aggregates: `Client` is
`ITenantOwned`, the Relationships aggregates are `IPlatformOwned`, and DEC-097 already
rejected `ClientRelationshipEdge`, a platform-scoped `Client`, and extending
`TeacherStudentEdge`.

## Organising principle

«Люди» = people who stand in a relationship **to me**, seen from my own seat. «Мої вчителі» /
«Мої студії» (outbound `FollowEdge`) are not replaced.

| Context | Scope | Contributes |
|---|---|---|
| Relationships | `IPlatformOwned` | `FollowEdge`, `FollowBlock`, `TeacherStudentEdge`, `TeacherClientAct`, `TeacherClientProfile`, `StudentProfile` |
| CRM | `ITenantOwned` | `Client` (consent, contact, note, status, erasure), `ClientInvitation` |
| Memberships | `ITenantOwned` | `Membership`, reached through the CRM `ClientId` |

The only join between the platform and tenant sides is `Client.LinkedActorId` ↔
`PlatformActorId`. The composite lives in a Web client that resolves its dependencies per
operation from an `IServiceScopeFactory` child scope (ADR-0014) and joins the
`WebClientScopeIsolationGuardTests` discipline. Precedent: `StudentMembershipClient`,
`FollowClient`.

## Lenses (scopes)

| Lens | Keyed by | Filters |
|---|---|---|
| Teacher (works without a studio) | viewer `PlatformActorId` from the claim | Клієнти · Учні · Підписники · Заблоковані · Приховані |
| Space (Host facet only) | active `TenantId` + Host facet | Клієнти · Підписники |
| Student | viewer `PlatformActorId` | Вчителі з відкритим каналом · Підписники |

A person who is both Host and Teacher sees one lens at a time, chosen by the active facet.
Lenses are never merged into one row.

## Read model (Web layer, not domain types)

- `PeopleScope`: `Teacher | Space | Student`.
- `PersonRef`: `readonly record struct (Kind: Actor | CrmClient, Id)`. Rows dedupe by
  `PlatformActorId` within a lens; an unlinked CRM client has no actor and appears only in
  the Space lens.
- `PersonRelation` flags: `Client | Student | Subscriber | TeacherWithChannel`.
- `PersonIndicators`: `HasActiveMembership` (+ plan, valid-until; Space only), `IsHidden`
  (chain clients only), `IsBlockedByMe`, `ChannelOpen`, `CrmStatus`, `IsLinked`,
  `RelationshipSince`, `LastActAt`, `ActCount`.
- `PersonAction`: `BlockFollower`, `UnblockFollower`, `HideClient`, `ShowClient`,
  `SeverStudent`, `RevokeChannel`, `DeactivateClient`, `ReactivateClient`, `BlockClient`,
  `InviteAsStudent`, `OpenDetail`. The server computes the allowed set per row.
- `IPeopleClient`: `GetAsync(PeopleQuery) → PeopleListDto`,
  `ExecuteAsync(PersonActionRequest)`. Server-side paging, batched name and avatar
  resolution (`FollowClient` is N+1 today).

Row sources:

| Lens | Filter | Source | Contract |
|---|---|---|---|
| Teacher | Клієнти | `TeacherClientAct` chain + `TeacherClientProfile` | `GetClientRelationshipsForTeacherHandler` (`IncludeHidden: true`) |
| Teacher | Учні | `TeacherStudentEdge` | **new** edge-facts query (today only bare ids) |
| Teacher | Підписники | `FollowEdge` | `GetFollowersHandler` |
| Teacher | Заблоковані | `FollowBlock` | `GetBlockedByActorAsync` |
| Space | Клієнти | CRM `Client` (+ membership indicator) | `ICrmAdminClient`; **paged list unverified** |
| Space | Підписники | `FollowEdge` on the studio | **missing** reverse query (see Q3) |
| Student | Teachers with channel | `TeacherStudentEdge` | `GetTeachersWithOpenChannelForStudentHandler` |
| Student | Підписники | followers of me | as Teacher |

## Events, aggregates, persistence

- **No new aggregate roots; none of the existing ones change.**
- **No new domain events.** The list reads state and does not react to events.
- **No persisted projection in v1.** Blueprint §7 already set "event-fed read model not
  introduced"; a stored name copy re-opens the erasure gap (`ClientDataErased` carries no
  `PlatformActorId`, DEC-097); an account merge (`ClientLinkedActorMovedOnMerge`) would need
  its own handler; and a projection needs an `IOutboxEventHandler` per event type. Promote
  only if latency demands it, with its own DEC.

## Invariants (read model, Web layer)

- **PEOPLE-001 scope isolation.** Teacher/Student lenses are keyed only by the claim's
  `PlatformActorId`; the Space lens only by active `TenantId` + Host facet. Never from a UI
  parameter. No response mixes the two; no studio CRM contact reaches a teacher list or the
  reverse.
- **PEOPLE-002 no contact data in rows.** Contact appears only through the gated
  `StudentDetail` read (DEC-153: channel open, student consent, audited).
- **PEOPLE-003 names per source.** DEC-097 ruling 1: do not share `StudentProfile` with the
  chain label. The row takes the name from its own source.
- **PEOPLE-004 every action delegates to the owning handler.** The list never mutates acts,
  edges or CRM rows itself.
- **PEOPLE-005 three distinct blocks, never collapsed:** «Заблокувати підписника»
  (`FollowBlock`), «Заблокувати клієнта» (`Client.Block`), «Закрити канал» (`RevokeChannel`).

Typed errors: reuse existing keys (`follow.cannot_block_self`, `crm.client_blocked`,
`relationships.no_client_relationship`, …). One new Web-layer key,
`people.action_not_available`, to be registered in `DomainErrorCodes.cs`.

Tenant rules: no new entity, so no new marker. A platform actor has no tenant (DEC-011), so
Teacher and Student lenses never carry a `TenantId`. `IsTrusted` is teacher-private and never
projected onto a tenant surface (blueprint §13.4, DEC-035).

## What happens to FollowBlock, DEC-097 and the teacher channel

**FollowBlock** — unchanged (`IPlatformOwned`, blocker→blocked, block-to-stop).
`FollowersSettingsBody` and `GetFollowersAsync` are replaced by the «Підписники» filter plus
Block/Unblock. Gap: if a blocked actor later severs their `FollowEdge` they drop off the
follower list while the block persists, and nothing lists it. «Люди» must be able to source a
row from `FollowBlock` alone, under a «Заблоковані» chip. A studio has no will and cannot
block, so the Space «Підписники» filter is read-only unless ruled otherwise.

**DEC-097** — unchanged and binding. The «Приховані» filter and Hide/Show toggle replace the
checkbox in `ClientRelationshipsSettingsBody`. Ruling 5 holds: a studio-derived act never
creates a `TeacherStudentEdge`; a person with both a chain and an edge shows two independent
flags on one row, merged in the view only. `SetTeacherClientVisibilityHandler` throws
`relationships.no_client_relationship` without a `TeacherClientProfile`, so Hide is offered
only on chain clients; an edge-only student is removed with `SeverTeacherEdge`.

**Teacher channel («Канал вчителя»)** — it is a **student-side** surface (teachers holding
channel-right on the student's edge, one-way `RevokeChannel`), not a teacher contact list.
Student lens: rows are teachers with `IsChannelOpen`, action `RevokeChannel`. Teacher lens: a
`ChannelOpen` indicator; after the student revokes, the row stays and the contact disappears
(DEC-153 point 1).

## Retired / kept UI after #6950

Retired: `FollowersSettingsBody`, `TeacherChannelSettingsBody` (apart from the consent
control), `ClientRelationshipsSettingsBody`. Kept: «Мої вчителі», «Мої студії»,
`/practitioner/students/invite`, `/practitioner/collaborations*` (linked from «Люди»).

## Vocabulary

«Абонемент» = Membership (the indicator); never «підписка», which is platform billing
(`Platform.Subscriptions.Subscription`). «Підписник» = `FollowEdge` follower. «Учень» = a
`TeacherStudentEdge` target, not a Client. Interface vocabulary of #6943 applies (Студія →
Простір, Інструктор → Ведучий); no domain-type rename.

## Open questions (owner ruling needed before #6950)

1. **Placement.** The settings spec has no `people` row or `?active=` id; Акаунт is fixed at
   four categories. Proposed: a `people` category in the role section(s); #6951 and the spec
   must follow the ruling.
2. **Host feed cell «Клієнти» (#2540).** Not covered by the «було → стало» table. Recommended:
   keep it as a time-axis feed; «Люди» is the management list. It has an «Активні | Усі»
   sub-view (#6596) that «Люди» must match.
3. **Studio-follower exposure.** Does the Host see which actors follow the studio (DEC-105
   audience)? New exposure; needs a reverse query that does not exist.
4. **Can a Host act on a studio follower?** Model says a studio cannot block → read-only.
5. **Student's contact-disclosure consent control.** Recommended: header block of the
   student's «Люди»; alternative Безпека → Приватність.
6. **Membership indicator for a studio-less teacher** is always absent (Membership is
   tenant-scoped; team default 6 has no independent-teacher mirror). Accept?
7. **One person, both Client and Student of the same teacher:** name from
   `StudentProfile.DisplayName`, else the chain label. Confirm acceptable in the teacher's
   private view.
8. **Hide for edge-only students:** keep chain-only, or provision a `TeacherClientProfile` at
   edge creation (a domain change; regenerate the Relationships diagram if chosen).
9. **A DEC** recording the composition-in-Web decision and the Q1–Q3 answers of #6949.

## Not verified (carry into #6950)

Whether `UnfollowActorHandler` / `UnblockFollowerHandler` / `SeverTeacherEdgeHandler` clean up
a `FollowBlock` or edge (the orphaned-block gap is inferred); whether CRM block/inactivate
exist as Application handlers and whether a paged unwindowed client list exists; whether
DEC-153 pieces 2–3 shipped; the event consumer census; performance at thousands of clients;
`ubiquitous-language.md` reconciliation. Design only — nothing was run.
