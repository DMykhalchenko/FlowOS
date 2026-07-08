using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Student;

// Student follow of a teacher (actor edge) or a studio (tenant edge). Backs the «Мої вчителі» (#2061b1)
// and «Мої студії» (#2061b2) lenses; silent one-tap toggles, no confirmation (Smith's call). The
// Establish/Sever handlers are idempotent.
public interface IFollowClient
{
    Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken);
    Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken);
    Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken);
    Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken);

    // Generalized actor→actor follow (#2189, FollowEdge) — any follower to any followed actor.
    Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken);
    Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken);
}

public sealed class FollowClient : IFollowClient
{
    private readonly EstablishStudentEdgeHandler _establish;
    private readonly SeverStudentEdgeHandler _sever;
    private readonly EstablishStudentStudioEdgeHandler _establishStudio;
    private readonly SeverStudentStudioEdgeHandler _severStudio;
    private readonly FollowActorHandler _follow;
    private readonly UnfollowActorHandler _unfollow;
    private readonly IsFollowingHandler _isFollowing;
    private readonly IEdgeRepository _edges;

    public FollowClient(
        EstablishStudentEdgeHandler establish,
        SeverStudentEdgeHandler sever,
        EstablishStudentStudioEdgeHandler establishStudio,
        SeverStudentStudioEdgeHandler severStudio,
        FollowActorHandler follow,
        UnfollowActorHandler unfollow,
        IsFollowingHandler isFollowing,
        IEdgeRepository edges)
    {
        _establish = establish;
        _sever = sever;
        _establishStudio = establishStudio;
        _severStudio = severStudio;
        _follow = follow;
        _unfollow = unfollow;
        _isFollowing = isFollowing;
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

    public async Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken)
        => await _edges.FindStudentStudioEdgeAsync(student, studio, cancellationToken).ConfigureAwait(false) is not null;

    public async Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken)
    {
        if (follow)
            await _establishStudio.HandleAsync(new EstablishStudentStudioEdgeCommand(student, studio), cancellationToken).ConfigureAwait(false);
        else
            await _severStudio.HandleAsync(new SeverStudentStudioEdgeCommand(student, studio), cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken)
        => _isFollowing.HandleAsync(new IsFollowingQuery(follower, followed), cancellationToken);

    public async Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken)
    {
        if (follow)
            await _follow.HandleAsync(new FollowActorCommand(follower, followed), cancellationToken).ConfigureAwait(false);
        else
            await _unfollow.HandleAsync(new UnfollowActorCommand(follower, followed), cancellationToken).ConfigureAwait(false);
    }
}
