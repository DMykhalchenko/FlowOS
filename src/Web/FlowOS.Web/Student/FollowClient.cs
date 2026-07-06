using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Student;

// Student → teacher follow (the student-teacher edge). Backs the «Мої вчителі» lens (#2061b); a silent
// one-tap toggle, no confirmation (Smith's call). Establish/Sever are idempotent in their handlers.
public interface IFollowClient
{
    Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken);
    Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken);
}

public sealed class FollowClient : IFollowClient
{
    private readonly EstablishStudentEdgeHandler _establish;
    private readonly SeverStudentEdgeHandler _sever;
    private readonly IEdgeRepository _edges;

    public FollowClient(EstablishStudentEdgeHandler establish, SeverStudentEdgeHandler sever, IEdgeRepository edges)
    {
        _establish = establish;
        _sever = sever;
        _edges = edges;
    }

    public async Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken)
        => await _edges.FindStudentEdgeAsync(student, teacher, cancellationToken).ConfigureAwait(false) is not null;

    public async Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken)
    {
        if (follow)
            await _establish.HandleAsync(new EstablishStudentEdgeCommand(student, teacher), cancellationToken).ConfigureAwait(false);
        else
            await _sever.HandleAsync(new SeverStudentEdgeCommand(student, teacher), cancellationToken).ConfigureAwait(false);
    }
}
