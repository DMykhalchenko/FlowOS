# «Люди» — Unified People List Blueprint

Parent epic: #6941 (settings reorganisation). Issue: #6949. Consumer: #6950 (UI).
Status: Design ratified by the owner 2026-10-06 (DEC-162); question 3 ratified 2026-10-07 (DEC-166, #7024).
Related:
- `docs/architecture/domain/practitioner-client-relationship-blueprint.md` — §4–7, §13 (edges, acts, privacy)
- `docs/domain/decision-log.md` — DEC-011 (only its InstructorAssignment part is DEC-031's), DEC-097, DEC-105, DEC-153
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
`WebClientScopeIsolationGuardTests` discipline. Precedent: `FollowClient`.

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
| Space | Підписники | `FollowEdge` on the studio | **new** `GetFollowersOfStudioAsync(TenantId, page)` (DEC-166) |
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
- **PEOPLE-005 «Контакт розкрито» (#7489, owner 2026-11-01).** A row of the teacher lens says the contact is shared when the student shared it with THIS teacher under DEC-153 / DEC-283 (the edge override) and the channel is open — `GetStudentContactForTeacherQuery` answers a non-empty permission. An open channel with nothing shared is «не розкрито». The row carries the fact, never the value (PEOPLE-002).
- **PEOPLE-006 «Чекає оплату» (#7489, owner 2026-11-01).** The teacher holds an unpaid order of this person for a class the teacher OWNS (DEC-276 G2: personally, online, or in a rented hall). It is read from the orders whose payee is the practitioner; a studio's class is the studio's payee and its debt is studio data (G1), so it is never in this list.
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

## Owner rulings (2026-10-06, DEC-162)

1. **Placement** — a separate `people` category (`?active=people`) inside the role sections
   (Викладач / Простір / Учень); not in Акаунт. #6951/#6950 and the settings spec follow.
2. **Host feed cell «Клієнти» (#2540)** — stays a time-axis feed; «Люди» is the management
   list. «Люди» matches its «Активні | Усі» sub-view (#6596).
3. **Studio-follower exposure** — decided by DEC-166 (#7024): the Host sees the identities of the
   studio's followers — display name and avatar only, paged, read-only. No contact data, no CRM
   binding (DEC-032), no export. Until the query ships the filter shows the count only.
4. **Host action on a studio follower** — none; a studio has no will and cannot block, so the
   Space «Підписники» filter is read-only.
5. **Student's contact-disclosure consent control** — a header block of the student's «Люди».
6. **Membership indicator for a studio-less teacher** — absent, stated in the spec.
7. **One person both Client and Student of the same teacher** — name from
   `StudentProfile.DisplayName`, else the chain label; teacher's private view only.
8. **Hide for edge-only students** — chain clients only; an edge-only student is removed with
   `SeverTeacherEdge`. No `TeacherClientProfile` is provisioned at edge creation.
9. **DEC** — recorded as DEC-162.

## Not verified (carry into #6950)

Whether `UnfollowActorHandler` / `UnblockFollowerHandler` / `SeverTeacherEdgeHandler` clean up
a `FollowBlock` or edge (the orphaned-block gap is inferred); whether CRM block/inactivate
exist as Application handlers and whether a paged unwindowed client list exists; whether
DEC-153 pieces 2–3 shipped; the event consumer census; performance at thousands of clients;
`ubiquitous-language.md` reconciliation. Design only — nothing was run.
