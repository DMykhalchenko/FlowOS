// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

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
    // ADR-0014 (#2454/#3154): each operation resolves its handlers/repository from a fresh DI child scope
    // instead of constructor-injecting them, so overlapping calls on the same Blazor circuit never share
    // (and race on) the one circuit-scoped DbContext — the #2453 hazard.
    private readonly IServiceScopeFactory _scopeFactory;

    public FollowClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    // #2191 — the student→teacher follow leg converged onto FollowEdge (TRC-FOLLOW-001). A teacher is
    // just an actor, so "follow this teacher" is the generalized actor follow; StudentTeacherEdge is
    // retired. The studio leg still rides its own edge (TenantId followee can't sit on FollowEdge).
    public async Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IsFollowingHandler>()
            .HandleAsync(new IsFollowingQuery(student, teacher), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (follow)
            await sp.GetRequiredService<FollowActorHandler>().HandleAsync(new FollowActorCommand(student, teacher), cancellationToken).ConfigureAwait(false);
        else
            await sp.GetRequiredService<UnfollowActorHandler>().HandleAsync(new UnfollowActorCommand(student, teacher), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEdgeRepository>()
            .FindFollowAsync(student, FollowedRef.ForStudio(studio), cancellationToken).ConfigureAwait(false) is not null;
    }

    public async Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (follow)
            await sp.GetRequiredService<FollowStudioHandler>().HandleAsync(new FollowStudioCommand(student, studio), cancellationToken).ConfigureAwait(false);
        else
            await sp.GetRequiredService<UnfollowStudioHandler>().HandleAsync(new UnfollowStudioCommand(student, studio), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IsFollowingHandler>()
            .HandleAsync(new IsFollowingQuery(follower, followed), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (follow)
            await sp.GetRequiredService<FollowActorHandler>().HandleAsync(new FollowActorCommand(follower, followed), cancellationToken).ConfigureAwait(false);
        else
            await sp.GetRequiredService<UnfollowActorHandler>().HandleAsync(new UnfollowActorCommand(follower, followed), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var edges = scope.ServiceProvider.GetRequiredService<IEdgeRepository>();

        // Actor leg first — GetFollowedActorsAsync already subtracts blockers (#2643), which is the right
        // reading here: someone you follow who blocked you back is no longer a live source for your feed.
        var actors = await edges.GetFollowedActorsAsync(follower, cancellationToken).ConfigureAwait(false);
        if (actors.Count > 0)
            return true;

        var studios = await edges.GetFollowedStudiosAsync(follower, cancellationToken).ConfigureAwait(false);
        return studios.Count > 0;
    }
}
