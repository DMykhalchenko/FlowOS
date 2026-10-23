// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public interface IEdgeRepository
{
    Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken);
    // #5329 — the reverse leg, filtered to IsChannelOpen == true only (mirrors GetFollowedActorsAsync's
    // block-subtracted shape, not GetFollowersAsync's unfiltered one): there is no "restore" command, so
    // a revoked edge has nothing left for the student to manage and is deliberately not returned here.
    Task<IReadOnlyList<PlatformActorId>> GetTeachersWithOpenChannelForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken cancellationToken);
    Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken);
    Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken);

    // Follow (TRC-FOLLOW-001) — type-agnostic follower → followed edge.
    Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, FollowedRef followed, CancellationToken cancellationToken);
    // Who this actor follows AND who has not blocked them back (#2643). The block is subtracted HERE, not by
    // the caller: every consumer of this list is a feed projection, and the one that forgot to subtract it
    // showed a blocked follower the blocker's classes. There is deliberately no unfiltered variant — the
    // safety valve must not be something a new projection can fail to remember (TRC-FOLLOW-001 §4).
    Task<IReadOnlyList<PlatformActorId>> GetFollowedActorsAsync(PlatformActorId followerId, CancellationToken cancellationToken);
    // Reverse of GetFollowedActorsAsync — who follows THIS actor (#4907). Unfiltered by block on purpose:
    // the block surface itself needs to show an already-blocked follower so it can be unblocked.
    Task<IReadOnlyList<PlatformActorId>> GetFollowersAsync(PlatformActorId followedId, CancellationToken cancellationToken);
    Task<bool> IsFollowingAsync(PlatformActorId follower, FollowedRef followed, CancellationToken cancellationToken);

    // #2650 — the studio leg, now the same table (ADR-0016). No block filter: a studio has no will and cannot
    // block. That is the model, not a gap.
    Task<IReadOnlyList<TenantId>> GetFollowedStudiosAsync(PlatformActorId followerId, CancellationToken cancellationToken);
    // «Люди» (#6950, space lens) — how many people follow this studio. A COUNT, not a list: until #7024 decides
    // whether a studio may see who follows it, the space lens shows only this number (DEC-162 ruling 3).
    Task<int> CountStudioFollowersAsync(TenantId studio, CancellationToken cancellationToken);
    // #7572 — how many people follow each of these actors, in one read. A COUNT per actor, never a list: the
    // public head of /p and the catalog card show the number, and INV-PRIV-003 keeps the names out. An actor
    // nobody follows is absent from the result, so a caller reads a missing key as 0.
    Task<IReadOnlyDictionary<Guid, int>> CountActorFollowersAsync(IReadOnlyCollection<PlatformActorId> actors, CancellationToken cancellationToken);
    Task AddFollowAsync(FollowEdge edge, CancellationToken cancellationToken);
    Task RemoveFollowAsync(FollowEdge edge, CancellationToken cancellationToken);

    // Follow block (TRC-FOLLOW-001 §4) — blocker → blocked; the follow safety valve.
    Task<FollowBlock?> FindFollowBlockAsync(PlatformActorId blocker, PlatformActorId blocked, CancellationToken cancellationToken);
    // Actors who have blocked the given actor — the projection excludes their Intents from that actor's feed.
    Task<IReadOnlyList<PlatformActorId>> GetActorsBlockingAsync(PlatformActorId blockedId, CancellationToken cancellationToken);
    // The blocker's OWN block list — who they, themselves, have blocked (#4907). Distinct from
    // GetActorsBlockingAsync above, which answers the opposite direction (who blocks a given actor).
    Task<IReadOnlyList<PlatformActorId>> GetBlockedByActorAsync(PlatformActorId blockerId, CancellationToken cancellationToken);
    Task AddFollowBlockAsync(FollowBlock block, CancellationToken cancellationToken);
    Task RemoveFollowBlockAsync(FollowBlock block, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
