# Follow — Actor→Actor Intention Subscription — Domain Specification

Trace ID: TRC-FOLLOW-001
Status: Model settled (design). Implementation decomposed — see §8. Rollout gates open — see §9.
Related:
- ADR-0010 (TRC-ADR-0010) — Relationships Platform Context (teacher↔student graph); the follow edge lives here.
- intent-commitment-event-spec.md (TRC-INTENT-EVENT-001) — Stage 1 Intent (Намір); the surface Follow projects.
- page-canon.md — the "Підписка"/subscription naming collision this spec resolves.
- Issue #1949 (parent Epic #1414 — UI Shell & Feed surface).

Purpose: define the **Follow** relationship — a follower actor subscribing to another actor's
public **Intents (Намір)** so they surface in the follower's Актуальне feed. This is a
who-sees-whose-intentions visibility concern, not a visual-canon task and not a trust relationship.

---

> **D19 (DEC-242, owner 2026-10-12): the UI term for a follow is «В обране» / «В обраному».** The vocabulary of §3 («Follow / стежити») is replaced for the UI and the canon; the code names (`FollowEdge`, `FollowActor`, …) and the rest of this spec stand. «Підписка» is only the payment. No notification channel comes with it (DEC-032).

## Prior-art finding

The premise "zero traces in domain or UI" is only half true. A follow concept **already ships**,
built on the existing relationship graph, and is semantically overloaded onto it:

- `src/Web/FlowOS.Web/Feed/FollowedPeopleFeedSource.cs` (superseded `FollowedTeachersFeedSource` in #2820) —
  *"Follow is the student→teacher edge"* — reads the followed-actor set and, for Актуальне's «відстежувані»
  half, folds those actors' upcoming public slots (`DefaultActiveFeedStore`). As of #2820 the **Обране**
  leg it feeds is person-first: it projects the followed *people* as person cards, not just their slots.
- `FollowedStudiosFeedSource.cs` does the same over `StudentStudioEdge`.
- `GetStudentFeedQuery.cs` — *"surfaces upcoming slots whose instructor is linked to a teacher the student follows."*

What genuinely does **not** exist:
1. A **generalized actor→actor** follow. Current edges are typed (`student→teacher`, `student→studio`)
   and carry trust/channel semantics (trusted-student marking, channel-rights — DEC-035). There is no
   home for teacher→teacher, student→student, or host→teacher follow.
2. **Intent (Намір) as a first-class domain surface.** Grep of `src/**/*.cs` for `Intent`/`Намір`
   returns nothing. The concrete manifestation the feed folds in today is Scheduling's public open
   **Slots** — the current stand-in for a Practitioner's Намір.

This spec introduces a dedicated, type-agnostic follow primitive and binds its projection to the best
available Intent surface (Scheduling slots), with a clean swap point for when a first-class Intent read
model lands (Epic #452).

---

## 1. Bounded-context placement — Relationships (confirmed)

Follow belongs in the platform-scoped `Relationships` context (ADR-0010). It is a stored, cross-tenant,
actor-to-actor bond — exactly the RES-009 "stored, not derived, platform-scoped" class, and the
structural defense against studio capture applies identically. `IPlatformOwned`, **no `TenantId`**,
persisted in `RelationshipsDbContext` (which has no tenant global filter). Following is inherently
cross-tenant; that is the point.

Rejected: a new module (over-fragmentation; identical concurrency/ownership shape to the existing
edges); reusing `StudentTeacherEdge` directly (typed student→teacher, loaded with trust/channel concerns).

---

## 2. Aggregate — `FollowEdge` (single directed edge)

Mirrors the `StudentTeacherEdge` single-directed-edge pattern (ADR-0010: "one per direction, each owned
and severed by its source actor"). The **follower** is the source actor: it owns and severs the edge.

```
FollowEdge : IPlatformOwned
  FollowEdgeId    Id
  PlatformActorId FollowerId          // IPlatformOwned.ActorId => FollowerId
  PlatformActorId FollowedId
  DateTimeOffset  EstablishedAt

  static FollowEdge Open(follower, followed)   // guards self-follow; raises FollowEstablished
  void Sever()                                  // raises FollowSevered
```

Deliberately **type-agnostic** — no `FollowedActorKind` field. The followed actor's facet is resolved at
projection time by the owning module's query, not stored on the edge. One aggregate covers every actor
pair and avoids a cross-context type dependency.

Identity VO (mirrors `StudentTeacherEdgeId`): `readonly record struct FollowEdgeId(Guid Value)` with
`New()` / `From(Guid)`.

### Domain events (`sealed record`)

```
FollowEstablished(FollowEdgeId EdgeId, PlatformActorId FollowerId, PlatformActorId FollowedId, DateTimeOffset OccurredAtUtc)
FollowSevered    (FollowEdgeId EdgeId, PlatformActorId FollowerId, PlatformActorId FollowedId, DateTimeOffset OccurredAtUtc)
```

The feed does **not** consume these events — per ADR-0010 the followed-actor leg is composed live via
published query in the Web root, not event-driven. Events exist for audit/ledger and as the seam for a
future opt-in "X started following you" notification. Raised only inside `Open`/`Sever`; dispatched by
infrastructure after persistence (standard `DomainEvents` collection).

---

## 3. Ubiquitous Language + naming-collision resolution

| Term (EN) | Term (UK) | Definition |
|---|---|---|
| **Follow** (verb) | **стежити за** | A follower's one-sided act of subscribing to another actor's public Intents so they surface in the follower's Актуальне. Pull-based aggregation of already-public data — grants no new access, no delivery channel. |
| **Follow edge** | **відстежування** | The stored directed `Follower → Followed` bond in Relationships. |
| **Follower** | **той, хто стежить** | The source actor; owns and severs the edge. |
| **Followed actor** | **той, за ким стежать** | The target whose Intents are projected. |

**Collision (Tesseract's hazard — confirmed):** `page-canon.md` uses **«Підписка»/"subscription"** for
**platform billing** (the studio's FlowOS subscription) and loosely for role→feed-group. **Decision:
never use "subscription/Підписка" for actor-follows-actor.** Use **Follow / стежити** throughout (code,
events, commands, UI, canon). Register the term in `ubiquitous-language.md` when this design is committed.

---

## 4. Consent / Reciprocity — one-sided, default-allow, no consent gate

Follow is **one-sided** (follower decides), requires **no consent** from the followed actor, and creates
**no delivery channel**. Rationale:

1. **Intent is already public** (Intent spec §Stage 1: "Practitioner Intents visible to Studios and
   Students"). Following only aggregates already-published information — it exposes nothing new, so the
   DEC-032 consent principle (which governs granting access/contact) does not attach.
2. **DEC-032 / Article II govern the channel, not the feed.** In ADR-0010 consent + the revocable
   channel-right live on the teacher→student edge because that edge grants a **delivery channel**.
   `FollowEdge` grants **no channel**: read-only, pull-based; per Article II the edge never caches contact data.
3. **Consistency** with shipped behavior — the existing teacher-follow (`EstablishStudentEdgeCommand`) is
   already one-sided and consent-free; generalizing it must not become stricter.

**Safety valve (deferred out of #1949):** the followed actor may **block** a follower, modeled as a
separate `FollowBlock` edge **owned by the blocker** (never a mutation of the follower's `FollowEdge`,
which the followed actor does not own). The projection excludes blocked followers. Default is **allow**
(block-to-stop, not consent-to-start). Ship as a fast-follow.

---

## 5. Command / Query Scope

**Commands — `Relationships.Application`** (mirror `EstablishStudentEdgeCommand`):

```
FollowActorCommand(PlatformActorId FollowerId, PlatformActorId FollowedId)
  → find existing; if present return (idempotent no-op); else FollowEdge.Open(...) + Add + Save
UnfollowActorCommand(PlatformActorId FollowerId, PlatformActorId FollowedId)
  → find existing; if null return; else Sever + Remove + Save
```

**Queries — `Relationships.Application`:**

```
GetFollowedActorsQuery(PlatformActorId FollowerId) : IReadOnlyList<PlatformActorId>
IsFollowingQuery(PlatformActorId FollowerId, PlatformActorId FollowedId) : bool   // drives the UI toggle
```
(`GetFollowersQuery(FollowedId)` — deferred unless the UI needs a follower count.)

**Intent projection query — `Scheduling.Application`** (parallels `GetStudentFeedQuery`):

```
GetActorIntentsQuery(IReadOnlyList<PlatformActorId> ActorIds, DateTimeOffset From, DateTimeOffset To) : IReadOnlyList<FeedSlotDto>
```
Owned by the module owning Intent declarations — today Scheduling (open slots). Swap this leg's binding
when #452's Intent read model lands; no change to Relationships or the Web composition.

**Repository:** extend the existing `IEdgeRepository` with follow methods (`FindFollowAsync`,
`GetFollowedActorsAsync`, `IsFollowingAsync`, `AddFollowAsync`, `RemoveFollowAsync`) for consistency with
the module's current shape.

---

## 6. Invariants + typed errors (dot-namespaced `InvalidOperationException`)

| Invariant | Key / handling |
|---|---|
| An actor cannot follow itself | `follow.cannot_follow_self` — thrown in `FollowEdge.Open` when `FollowerId == FollowedId` |
| Duplicate follow | **Idempotent no-op** at the handler (find-existing-return) — not an error |
| Unfollow when not following | Idempotent no-op |
| Follow a non-existent actor | Application-layer guard `follow.followed_actor_not_found` via a published Platform identity query (open Q2). Domain edge stays a pure join key — no cross-context FK/nav. |
| Blocked follow (deferred) | `follow.blocked_by_actor` — enforced by the future `FollowBlock` edge in the projection |
| Platform scope | `FollowEdge` has no `TenantId`. **The test did not assert that until #2387** — it inspected the `IPlatformOwned` *interface's own declaration*, which is a fact about a file nobody edits and could never fail on an aggregate. `PlatformScopeInvariantTests` now scans every implementation for a `TenantId`-typed member, whatever it is called; `StudentStudioEdge` (which carries one, as a *reference* — see ADR-0016) is a declared exception until the follow model converges. |

---

## 7. Feed projection — folded into Актуальне «відстежувані», composed in the Web root

No module→module reference (ADR-0010). A new Web source parallels `FollowedPeopleFeedSource` but is
actor-type-agnostic:

```
FollowedActorsIntentFeedSource  (src/Web/FlowOS.Web/Feed/)
  Leg 1 — Relationships:  GetFollowedActorsQuery(followerId)           → followed actor ids
  Leg 2 — Scheduling:     GetActorIntentsQuery(followedIds, from, to)  → their upcoming Intents/slots
  join in Web layer, map → IEventFeedItem
```

Fold into `DefaultActiveFeedStore.ActualAsync` alongside the existing `trackedTeachers`/`trackedStudios`
legs, under the same guards:
- **`SafeLoadAsync`** — a missing follow table degrades this leg to empty; the student's own commitments still render.
- **forward-only `trackedFrom` clamp to «зараз»** — you don't follow a past Intent.
- **`MergeActual` dedup** — a followed Intent the follower has also booked keeps its richer projection and gains the booked badge.

Interim scope: until #452's Intent read model exists, Leg 2 = the followed actors' public **open Slots**
(the current Намір stand-in) — the same surface today's teacher-follow shows, so behavior is coherent.

**Convergence stance:** #1949 ships **additive** — `FollowEdge` is the new generalized primitive for the
newly-enabled actor pairs; the existing `StudentTeacherEdge`/`StudentStudioEdge` follow legs stay as-is to
keep #1949 shippable without a feed rewrite. A later issue converges the student→teacher/studio follow
legs onto `FollowEdge`, leaving `StudentTeacherEdge` to carry only its trust/channel semantics (open Q3).

---

## 8. Decomposition — vertical slices (each independently shippable)

1. **Domain edge + events + tests** — `FollowEdge`, `FollowEdgeId`, `FollowEstablished`, `FollowSevered`.
   Unit: `Open_RaisesFollowEstablished`, `Open_SelfFollow_Throws("follow.cannot_follow_self")`, `Sever_RaisesFollowSevered`. Domain-only.
2. **Persistence + repository** — `FollowEdgeConfiguration`, `RelationshipsDbContext` DbSet, EF migration,
   `IEdgeRepository` follow methods + `EfEdgeRepository` impl, `MigrationSmokeTests` registration.
   Integration: round-trip + cross-tenant retrieval (`RequiresContainer`).
3. **Command handlers** — `FollowActorCommand` / `UnfollowActorCommand` (idempotency, self-follow error).
   Unit incl. `Follow_IsIdempotentOnRepeat`.
4. **Read queries** — `GetFollowedActorsQuery`, `IsFollowingQuery` handlers + tests.
5. **Intent projection query (Scheduling)** — `GetActorIntentsQuery` published handler (or confirm
   `DiscoveryFeedSource` actor-filter suffices) + handler test. No Relationships reference.
6. **Web feed wiring** — `FollowedActorsIntentFeedSource`, registered in `DefaultActiveFeedStore.ActualAsync`
   under `SafeLoadAsync` + clamp + `MergeActual`. Component test paralleling `DefaultActiveFeedStoreMergeTests`.
7. **UI — Follow/Unfollow button** — on the profile page (viewing another in-system user), page-canon §profile.
   **Canon-gated**: run `flowos canon <route>` + `/frontend-ux` before any `src/Web/**` touch; update the
   profile spec/mockup + § first. Button state via `IsFollowingQuery`. Use «стежити»/«не стежити», never «підписка».

Fast-follow (not #1949): `FollowBlock` edge (§4); follow-leg convergence (§7).

---

## 9. Open questions (product call — Smith / Tesseract)

1. **Any-actor scope for this milestone?** Confirm student→student and teacher→teacher follow are in scope
   now, or restrict #1949 to follow-a-practitioner and defer peer follows. (Design supports all; rollout gate.)
2. **Followed-actor existence validation** — validate in the handler via a Platform identity query
   (`follow.followed_actor_not_found`), or leave `FollowedId` as a pure join key like the other edges
   (dangling follows are harmless no-ops in the projection)? Recommend the light handler check.
3. **Convergence of existing follow legs** — accept additive-now / converge-later (§7), or migrate
   `StudentTeacherEdge`/`StudentStudioEdge` follow onto `FollowEdge` inside #1949 (larger blast radius)?
4. **Intent dependency (#452)** — accept binding the projection to Scheduling open Slots as the interim
   Намір surface, or block #1949 on a first-class Intent read model?
5. **Block safety valve** — confirm one-sided default-allow with block deferred to a fast-follow (recommended).
6. **Notify on new follower?** Recommend **no** — a notification reintroduces a delivery channel and pulls
   DEC-032 consent back in. Confirm.
