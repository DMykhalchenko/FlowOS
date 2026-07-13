# ADR-0016: What can be followed — the studio-follow leg, and whether a studio is an actor

Trace ID: TRC-FOLLOW-001
Status: **Accepted** — owner decision, 2026-07-13: *«актор — человек: учитель, ученик, хост. учитель может временно брать роль хоста»*
Related: #2387, #2191 (student→teacher convergence), #2190 (the block valve), #2643 (the block valve is bypassed today), ADR-0013 (ContentHub faced this same fork), ADR-0015 / #2544 (the outbox — this must land *before* it)

## Context

#2191 converged student→teacher onto `FollowEdge` and retired `StudentTeacherEdge`. It deliberately
left student→studio on `StudentStudioEdge`, and #2387 tracks that unfinished half so the follow model
is not left half-converged silently.

**Correction, and it matters: the blocker everyone believed in is not real.** #2387's own body says
"`PlatformScopeInvariantTests` forbids a `TenantId` on an `IPlatformOwned` aggregate". It does not.

- `IPlatformOwned_ExposesActorId_AndNotTenantId` inspects `typeof(IPlatformOwned)` — **the interface's
  own declaration**. It asserts a fact about a file nobody edits and can never fail on an aggregate.
- `PlatformOwned_Implementations_MustNotImplement_ITenantOwned` does scan implementations, but only for
  the **interface**.

An aggregate that merely *holds* a `TenantId`-typed property sails through both — and one does:
`StudentStudioEdge` is `IPlatformOwned` and carries `public TenantId StudioId`, in production, with the
suite green. Its author knew, and wrote the reason down in the file: *"`StudioId` is a reference, not a
tenancy-ownership marker"*. That distinction — **a TenantId as a reference vs. as an ownership
marker** — is the whole argument, and it is already sanctioned, shipped, and persisted.

So the question was never "can we", and no option here needs to route around a wall that isn't there.

## What is actually true today

| Fact | Evidence |
|---|---|
| A studio has **no** actor identity, and nothing else wants one. | `Tenant` has no actor id, no owner id. Trust is deliberately person-only: *"the bond lives outside any studio… no studio can appropriate it because no studio stores it"* (`trust-mechanism-spec.md`). Notifications address `actor:` / `client:`, never a studio — the studio **is** the tenant. |
| `PlatformActorId` **is** a person. | `Person ≡ FlowOSUser ≡ PlatformActorId` (practitioner-client blueprint). In `src/` it is *only* ever `PlatformActorId.From(user.Id)`. |
| The codebase already solved "one reference, two scopes" — three times. | `MediaScope` (`Kind: Tenant \| Platform` + `Guid OwnerId`), guard-tested as deliberately **neither** tenant- nor platform-owned. |
| ContentHub hit this exact fork and chose **duplication**, not studio-as-actor. | ADR-0013: `ContentPage : ITenantOwned` alongside `PlatformContentPage : IPlatformOwned`. |
| The studio-follow leg has **one** entry point in the whole product. | `EventDetail.razor` — a single toggle. There is no studio profile page (`/p/{Slug}` has follow; `/s/{Slug}/classes` does not). |
| The half-converged model is **already leaking**. | The block valve is applied in 1 of 3 follow projections — a blocked follower still sees the blocker's classes (#2643). The second copy silently did not get the new rule. |

That last row is the argument. This is not tidiness: **every rule added to follow must be remembered
twice, and the first time we forgot, it was the safety valve.**

## Options

### (a) Studio-as-actor — give every `Tenant` a `PlatformActorId`

**Recommend against.** It is the expensive option, it was chosen to get past a wall that does not
exist, and its worst cost is invisible:

`PlatformActorId` is an unvalidated `Guid` wrapper. The moment a studio has one, *every* consumer that
assumes an actor is a person silently accepts a studio: `TrustSubjectRef.From(actor)` (a studio could
receive a trust signal — inverting the constitutional defence against studio capture), the
`actor:<guid>` notification refs, the `platform_actor_id` claim. **Nothing would fail. No test would go
red.** That is not a broken build; it is the unreachable-code defect class this repo keeps producing.

It also forces a cross-schema join (`relationships` → `platform.tenants`) inside a Relationships
migration, which no architecture test catches and which #2191's own migration was careful not to do.

### (b) A distinct generalized followed-**tenant** edge

**Recommend against — it converges nothing.** It renames `StudentStudioEdge` and generalises the
follower. There are still two aggregates, two tables, two event pairs, two projections. #2643 stays
structurally possible. If we pick this, we should say plainly that it is a rename of the
half-converged state, not a convergence.

### (c) One `FollowEdge`, whose `FollowedId` becomes a scope-polymorphic `FollowedRef` — **recommended**

Modelled on the pattern the codebase already sanctions and guard-tests (`MediaScope`):

```csharp
public enum FollowedKind { Actor = 0, Studio = 1 }

public readonly record struct FollowedRef(FollowedKind Kind, Guid Id)
{
    public static FollowedRef ForActor(PlatformActorId actor) => new(FollowedKind.Actor, actor.Value);
    public static FollowedRef ForStudio(TenantId studio) => new(FollowedKind.Studio, studio.Value);
}
```

`FollowEdge` stays `IPlatformOwned` (`ActorId => FollowerId`); the followed party is a **reference**,
not an ownership marker — the exact distinction `StudentStudioEdge` already documents and the guards
already permit. Note it is not a `TenantId`, so even the stricter guard added alongside this ADR passes.

It **actually converges**: deletes `StudentStudioEdge`, its id VO, both its events, its EF
configuration, its four repository methods, `FollowedStudiosFeedSource`, and two of the three
`IFollowClient` method pairs. One aggregate, one table, one projection — which is what structurally
**fixes #2643**: one place left that can forget the rule.

The migration mirrors #2191's and stays inside the `relationships` schema. No cross-module join.

Costs, stated honestly rather than discovered later:

1. The unique index becomes `(follower_actor_id, followed_kind, followed_id)`.
2. `follow.cannot_follow_self` applies only when both refs are `Actor`.
3. **`DiscoveryFeedSource` ANDs its filters, it does not OR them.** A single call with both an
   instructor filter and a studio filter returns the *intersection* — i.e. nothing. Either keep two
   calls and merge, or make it OR. A decision, not a detail to meet at runtime.
4. `FollowBlock` is actor→actor. A studio cannot block. Under (c) a studio-kind followee has no block —
   see question 4.

## The question (this is the owner's, not the code's)

**Is a studio an *actor* in FlowOS's constitutional sense — or only a place where people practise?**

This one answer decides the ADR. The trust spec is not neutral: it makes "the bond lives outside any
studio" a *structural defence against studio capture*. If a studio becomes a first-class actor
(profile, trust, blockable, author of Intents), that is an epic with constitutional weight — not a
follow-leg refactor. If a studio is never an actor, **(a) is dead and (c) is correct.**

Three smaller questions the code also cannot answer:

2. **Does the studio-follow leg survive at all?** It has exactly one entry point and no studio profile
   page. If the intent is "you follow *people*, and a studio's classes reach you because you follow its
   teachers", the leg should be **retired**, not converged — and #2387 becomes far smaller than any
   option here.
3. **Are "follow a person" and "follow a studio" the same gesture?** One list, one count, one block
   semantic — or two things sharing a verb? (c) assumes the former.
4. **Can a studio block a follower?** Today it cannot. Acceptable, or a gap?

## Decision

**An actor is a HUMAN — teacher, student, host; a teacher may temporarily take the host role** (owner,
2026-07-13). A studio is **not** an actor. It is a place where people practise.

That answers question 1, and question 1 decided the ADR:

- **(a) studio-as-actor is dead.** It would have put a *place* into the keyspace reserved for *people* —
  and because `PlatformActorId` is an unvalidated Guid, every consumer that assumes an actor is a person
  would have silently accepted a studio, including the trust ledger. The trust spec's defence ("the bond
  lives outside any studio, because no studio stores it") would have been inverted by a type, with no
  test going red.
- **(c) is adopted:** one `FollowEdge`, whose followed party is a scope-polymorphic `FollowedRef`
  (`Actor | Studio`), modelled on `MediaScope`. A studio can be *followed* — it is a thing you can point
  at — without being an *actor*: it never follows, never blocks, never holds trust, never authors an
  Intent. Followable ≠ actor, and this ADR is the place that says so.

The corollary the owner's sentence also settles: **the host is a FACET of a human, not an entity.** "A
teacher may temporarily take the host role" is exactly the facet-identity model (TRC-HUMAN-FIRST-SPEC-001)
— which is another reason a studio cannot be the actor: the actor is the *person* holding the host facet.

Consequences for questions 3 and 4:

- **(3) Follow-a-person and follow-a-studio are one gesture** — one list, one count. They differ only in
  what is pointed at.
- **(4) A studio cannot block.** It has no will; only a person does. A studio-kind followee therefore has
  no block, and that is not a gap — it is the model. If a *practitioner* wants to stop someone seeing
  their classes, they block as themselves, and #2643's repository-level subtraction already carries it.

## Consequences

- Until it is decided, `StudentStudioEdge` stands, and its breach of the platform-scope invariant is now
  **declared** in `PlatformScopeInvariantTests` rather than invisible — a violation you can see is a
  different thing from one you cannot.
- **#2643 does not wait for this.** The block valve is bypassed *today*; that is a live defect and is
  fixed on its own.
- **This must land before #2544 / ADR-0015.** A converged edge changes the event schema
  (`StudentStudioEdgeEstablished` disappears; `FollowEstablished` gains a followed-kind). Converge
  before the outbox starts durably recording the old shape, or an event log gets migrated too.
