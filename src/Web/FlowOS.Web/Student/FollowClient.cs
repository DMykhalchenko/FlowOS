using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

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

    // Does this actor follow ANYONE at all — an actor or a studio (#2781)? Window-independent, used to tell
    // an empty «Обране» apart: follows nobody (→ find practitioners) vs follows people who are simply quiet.
    Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken);
}

public sealed class FollowClient : IFollowClient
{
    private readonly FollowStudioHandler _establishStudio;
    private readonly UnfollowStudioHandler _severStudio;
    private readonly FollowActorHandler _follow;
    private readonly UnfollowActorHandler _unfollow;
    private readonly IsFollowingHandler _isFollowing;
    private readonly IEdgeRepository _edges;

    public FollowClient(
        FollowStudioHandler establishStudio,
        UnfollowStudioHandler severStudio,
        FollowActorHandler follow,
        UnfollowActorHandler unfollow,
        IsFollowingHandler isFollowing,
        IEdgeRepository edges)
    {
        _establishStudio = establishStudio;
        _severStudio = severStudio;
        _follow = follow;
        _unfollow = unfollow;
        _isFollowing = isFollowing;
        _edges = edges;
    }

    // #2191 — the student→teacher follow leg converged onto FollowEdge (TRC-FOLLOW-001). A teacher is
    // just an actor, so "follow this teacher" is the generalized actor follow; StudentTeacherEdge is
    // retired. The studio leg still rides its own edge (TenantId followee can't sit on FollowEdge).
    public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken)
        => _isFollowing.HandleAsync(new IsFollowingQuery(student, teacher), cancellationToken);

    public async Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken)
    {
        if (follow)
            await _follow.HandleAsync(new FollowActorCommand(student, teacher), cancellationToken).ConfigureAwait(false);
        else
            await _unfollow.HandleAsync(new UnfollowActorCommand(student, teacher), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken)
        => await _edges.FindFollowAsync(student, FollowedRef.ForStudio(studio), cancellationToken).ConfigureAwait(false) is not null;

    public async Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken)
    {
        if (follow)
            await _establishStudio.HandleAsync(new FollowStudioCommand(student, studio), cancellationToken).ConfigureAwait(false);
        else
            await _severStudio.HandleAsync(new UnfollowStudioCommand(student, studio), cancellationToken).ConfigureAwait(false);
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

    public async Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken)
    {
        // Actor leg first — GetFollowedActorsAsync already subtracts blockers (#2643), which is the right
        // reading here: someone you follow who blocked you back is no longer a live source for your feed.
        var actors = await _edges.GetFollowedActorsAsync(follower, cancellationToken).ConfigureAwait(false);
        if (actors.Count > 0)
            return true;

        var studios = await _edges.GetFollowedStudiosAsync(follower, cancellationToken).ConfigureAwait(false);
        return studios.Count > 0;
    }
}
