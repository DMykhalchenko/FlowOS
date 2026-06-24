using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeEdgeRepository : IEdgeRepository
{
    private readonly List<TeacherStudentEdge> _teacherEdges = [];
    private readonly List<StudentTeacherEdge> _studentEdges = [];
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

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }

    public IReadOnlyList<TeacherStudentEdge> TeacherEdges => _teacherEdges.AsReadOnly();
}
