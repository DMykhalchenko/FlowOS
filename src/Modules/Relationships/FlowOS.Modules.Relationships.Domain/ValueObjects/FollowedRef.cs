using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// #2650 (ADR-0016, ACCEPTED) — WHAT CAN BE FOLLOWED.
//
// Owner, 2026-07-13: «актор — человек: учитель, ученик, хост. учитель может временно брать роль хоста».
// So a studio is NOT an actor. It is a place where people practise — it never follows, never blocks, never
// holds trust, never authors an Intent.
//
// But a studio CAN BE FOLLOWED: it is a thing you can point at. **Followable is not the same as actor**, and
// this type is where that distinction lives. Giving a Tenant a PlatformActorId — the option this replaces —
// would have put a PLACE into the keyspace reserved for PEOPLE, and because PlatformActorId is an unvalidated
// Guid, every consumer that assumes an actor is a person would have silently accepted a studio. The trust
// ledger included. Nothing would have failed; no test would have gone red.
//
// Modelled on MediaScope, the same shape the codebase already sanctions and guard-tests for "one reference,
// two scopes". A FollowedRef is a REFERENCE, not an ownership marker — which is why FollowEdge stays
// IPlatformOwned (its ActorId is the FOLLOWER, a person) and why the platform-scope guard (#2387) passes: it
// is not a TenantId.
public enum FollowedKind
{
    Actor = 0,
    Studio = 1,
}

public readonly record struct FollowedRef(FollowedKind Kind, Guid Id)
{
    public static FollowedRef ForActor(PlatformActorId actor) => new(FollowedKind.Actor, actor.Value);
    public static FollowedRef ForStudio(TenantId studio) => new(FollowedKind.Studio, studio.Value);

    public bool IsActor => Kind == FollowedKind.Actor;
    public bool IsStudio => Kind == FollowedKind.Studio;

    public PlatformActorId AsActor => IsActor
        ? new PlatformActorId(Id)
        : throw new InvalidOperationException("follow.followed_is_not_an_actor");

    public TenantId AsStudio => IsStudio
        ? new TenantId(Id)
        : throw new InvalidOperationException("follow.followed_is_not_a_studio");
}
