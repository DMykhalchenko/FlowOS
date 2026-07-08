using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public interface IEdgeRepository
{
    Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);
    Task<StudentTeacherEdge?> FindStudentEdgeAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlatformActorId>> GetTeachersForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken cancellationToken);
    Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken);
    Task AddStudentEdgeAsync(StudentTeacherEdge edge, CancellationToken cancellationToken);
    Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken);
    Task RemoveStudentEdgeAsync(StudentTeacherEdge edge, CancellationToken cancellationToken);
    Task<StudentStudioEdge?> FindStudentStudioEdgeAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantId>> GetStudiosForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken);
    Task AddStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken cancellationToken);
    Task RemoveStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken cancellationToken);

    // Follow (TRC-FOLLOW-001) — type-agnostic follower → followed edge.
    Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken);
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
