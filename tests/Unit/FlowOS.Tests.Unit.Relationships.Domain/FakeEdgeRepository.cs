using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeEdgeRepository : IEdgeRepository
{
    private readonly List<TeacherStudentEdge> _teacherEdges = [];
    private readonly List<StudentTeacherEdge> _studentEdges = [];
    private readonly List<StudentStudioEdge> _studioEdges = [];
    private readonly List<FollowEdge> _followEdges = [];
    private readonly List<FollowBlock> _followBlocks = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken ct)
        => Task.FromResult(_teacherEdges.FirstOrDefault(e => e.TeacherId == teacher && e.StudentId == student));

    public Task<StudentTeacherEdge?> FindStudentEdgeAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken ct)
        => Task.FromResult(_studentEdges.FirstOrDefault(e => e.StudentId == student && e.TeacherId == teacher));

    public Task<IReadOnlyList<PlatformActorId>> GetTeachersForStudentAsync(PlatformActorId studentId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _teacherEdges.Where(e => e.StudentId == studentId).Select(e => e.TeacherId).ToList());

    public Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _teacherEdges.Where(e => e.TeacherId == teacherId).Select(e => e.StudentId).ToList());

    public Task<IReadOnlyList<RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<RecentStudentEdge>>(
            _teacherEdges.Where(e => e.TeacherId == teacherId)
                .OrderByDescending(e => e.EstablishedAt)
                .Take(take)
                .Select(e => new RecentStudentEdge(e.StudentId, e.EstablishedAt))
                .ToList());

    public Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken ct)
    {
        _teacherEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task AddStudentEdgeAsync(StudentTeacherEdge edge, CancellationToken ct)
    {
        _studentEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken ct)
    {
        _teacherEdges.Remove(edge);
        return Task.CompletedTask;
    }

    public Task RemoveStudentEdgeAsync(StudentTeacherEdge edge, CancellationToken ct)
    {
        _studentEdges.Remove(edge);
        return Task.CompletedTask;
    }

    public Task<StudentStudioEdge?> FindStudentStudioEdgeAsync(PlatformActorId student, TenantId studio, CancellationToken ct)
        => Task.FromResult(_studioEdges.FirstOrDefault(e => e.StudentId == student && e.StudioId == studio));

    public Task<IReadOnlyList<TenantId>> GetStudiosForStudentAsync(PlatformActorId studentId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<TenantId>>(
            _studioEdges.Where(e => e.StudentId == studentId).Select(e => e.StudioId).ToList());

    public Task AddStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken ct)
    {
        _studioEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken ct)
    {
        _studioEdges.Remove(edge);
        return Task.CompletedTask;
    }

    public Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken ct)
        => Task.FromResult(_followEdges.FirstOrDefault(e => e.FollowerId == follower && e.FollowedId == followed));

    public Task<IReadOnlyList<PlatformActorId>> GetFollowedActorsAsync(PlatformActorId followerId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            _followEdges.Where(e => e.FollowerId == followerId).Select(e => e.FollowedId).ToList());

    public Task<bool> IsFollowingAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken ct)
        => Task.FromResult(_followEdges.Any(e => e.FollowerId == follower && e.FollowedId == followed));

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

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }

    public IReadOnlyList<TeacherStudentEdge> TeacherEdges => _teacherEdges.AsReadOnly();
    public IReadOnlyList<FollowEdge> FollowEdges => _followEdges.AsReadOnly();
    public IReadOnlyList<FollowBlock> FollowBlocks => _followBlocks.AsReadOnly();
}
