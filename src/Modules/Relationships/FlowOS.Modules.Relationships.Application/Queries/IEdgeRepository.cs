using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public interface IEdgeRepository
{
    Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken cancellationToken);
    Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken);
    Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken);
    Task<StudentStudioEdge?> FindStudentStudioEdgeAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantId>> GetStudiosForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken);
    Task AddStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken cancellationToken);
    Task RemoveStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken cancellationToken);

    // Follow (TRC-FOLLOW-001) — type-agnostic follower → followed edge.
    Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken);
    // Who this actor follows AND who has not blocked them back (#2643). The block is subtracted HERE, not by
    // the caller: every consumer of this list is a feed projection, and the one that forgot to subtract it
    // showed a blocked follower the blocker's classes. There is deliberately no unfiltered variant — the
    // safety valve must not be something a new projection can fail to remember (TRC-FOLLOW-001 §4).
    Task<IReadOnlyList<PlatformActorId>> GetFollowedActorsAsync(PlatformActorId followerId, CancellationToken cancellationToken);
    Task<bool> IsFollowingAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken);
    Task AddFollowAsync(FollowEdge edge, CancellationToken cancellationToken);
    Task RemoveFollowAsync(FollowEdge edge, CancellationToken cancellationToken);

    // Follow block (TRC-FOLLOW-001 §4) — blocker → blocked; the follow safety valve.
    Task<FollowBlock?> FindFollowBlockAsync(PlatformActorId blocker, PlatformActorId blocked, CancellationToken cancellationToken);
    // Actors who have blocked the given actor — the projection excludes their Intents from that actor's feed.
    Task<IReadOnlyList<PlatformActorId>> GetActorsBlockingAsync(PlatformActorId blockedId, CancellationToken cancellationToken);
    Task AddFollowBlockAsync(FollowBlock block, CancellationToken cancellationToken);
    Task RemoveFollowBlockAsync(FollowBlock block, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
