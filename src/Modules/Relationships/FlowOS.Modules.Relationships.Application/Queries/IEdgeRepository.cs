using FlowOS.BuildingBlocks.Domain.Platform;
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
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
