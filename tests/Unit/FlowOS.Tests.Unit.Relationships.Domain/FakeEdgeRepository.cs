using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeEdgeRepository : IEdgeRepository
{
    private readonly List<TeacherStudentEdge> _teacherEdges = [];
    private readonly List<FollowEdge> _followEdges = [];
    private readonly List<FollowBlock> _followBlocks = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken ct)
        => Task.FromResult(_teacherEdges.FirstOrDefault(e => e.TeacherId == teacher && e.StudentId == student));

    public Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _teacherEdges.Where(e => e.TeacherId == teacherId).Select(e => e.StudentId).ToList());

    public Task<IReadOnlyList<RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RecentStudentEdge>>(
            _teacherEdges.Where(e => e.TeacherId == teacherId)
                .OrderByDescending(e => e.EstablishedAt)
                .Take(take)
                .Select(e => new RecentStudentEdge(e.StudentId, e.EstablishedAt, e.IsChannelOpen))
                .ToList());

    public Task<IReadOnlyList<PlatformActorId>> GetTeachersWithOpenChannelForStudentAsync(PlatformActorId studentId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _teacherEdges.Where(e => e.StudentId == studentId && e.IsChannelOpen).Select(e => e.TeacherId).ToList());

    public Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken ct)
    {
        _teacherEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken ct)
    {
        _teacherEdges.Remove(edge);
        return Task.CompletedTask;
    }


    public Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, FollowedRef followed, CancellationToken ct)
        => Task.FromResult(_followEdges.FirstOrDefault(e => e.FollowerId == follower && e.Followed == followed));

    public Task<int> CountStudioFollowersAsync(TenantId studio, CancellationToken ct)
        => Task.FromResult(_followEdges.Count(e => e.FollowedKind == FollowedKind.Studio && e.FollowedId == studio.Value));

    // #2650 — the studio leg comes from the SAME list now. There is no second collection to keep in step.
    public Task<IReadOnlyList<TenantId>> GetFollowedStudiosAsync(PlatformActorId followerId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<TenantId>>(_followEdges
            .Where(e => e.FollowerId == followerId && e.FollowedKind == FollowedKind.Studio)
            .Select(e => new TenantId(e.FollowedId))
            .ToList());

    public Task<IReadOnlyList<PlatformActorId>> GetFollowedActorsAsync(PlatformActorId followerId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _followEdges.Where(e => e.FollowerId == followerId && e.FollowedKind == FollowedKind.Actor).Select(e => new PlatformActorId(e.FollowedId)).ToList());

    public Task<IReadOnlyList<PlatformActorId>> GetFollowersAsync(PlatformActorId followedId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _followEdges.Where(e => e.FollowedKind == FollowedKind.Actor && e.FollowedId == followedId.Value).Select(e => e.FollowerId).ToList());

    public Task<bool> IsFollowingAsync(PlatformActorId follower, FollowedRef followed, CancellationToken ct)
        => Task.FromResult(_followEdges.Any(e => e.FollowerId == follower && e.Followed == followed));

    public Task AddFollowAsync(FollowEdge edge, CancellationToken ct)
    {
        _followEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveFollowAsync(FollowEdge edge, CancellationToken ct)
    {
        _followEdges.Remove(edge);
        return Task.CompletedTask;
    }

    public Task<FollowBlock?> FindFollowBlockAsync(PlatformActorId blocker, PlatformActorId blocked, CancellationToken ct)
        => Task.FromResult(_followBlocks.FirstOrDefault(e => e.BlockerId == blocker && e.BlockedId == blocked));

    public Task<IReadOnlyList<PlatformActorId>> GetActorsBlockingAsync(PlatformActorId blockedId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _followBlocks.Where(e => e.BlockedId == blockedId).Select(e => e.BlockerId).ToList());

    public Task<IReadOnlyList<PlatformActorId>> GetBlockedByActorAsync(PlatformActorId blockerId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _followBlocks.Where(e => e.BlockerId == blockerId).Select(e => e.BlockedId).ToList());

    public Task AddFollowBlockAsync(FollowBlock block, CancellationToken ct)
    {
        _followBlocks.Add(block);
        return Task.CompletedTask;
    }

    public Task RemoveFollowBlockAsync(FollowBlock block, CancellationToken ct)
    {
        _followBlocks.Remove(block);
        return Task.CompletedTask;
    }

    public List<FollowRefusal> FollowRefusals { get; } = [];

    public Task<FollowRefusal?> FindFollowRefusalAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken ct)
        => Task.FromResult(FollowRefusals.FirstOrDefault(e => e.FollowerId == follower && e.FollowedId == followed));

    public Task AddFollowRefusalAsync(FollowRefusal refusal, CancellationToken ct)
    {
        FollowRefusals.Add(refusal);
        return Task.CompletedTask;
    }

    public Task RemoveFollowRefusalAsync(FollowRefusal refusal, CancellationToken ct)
    {
        FollowRefusals.Remove(refusal);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }

    public IReadOnlyList<TeacherStudentEdge> TeacherEdges => _teacherEdges.AsReadOnly();
    public IReadOnlyList<FollowEdge> FollowEdges => _followEdges.AsReadOnly();
    public IReadOnlyList<FollowBlock> FollowBlocks => _followBlocks.AsReadOnly();
}
