// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// #2650 (ADR-0016) — following a studio is the SAME gesture as following a person: one edge, one list, one
// count. It differs only in what is pointed at. `EstablishStudentStudioEdge` — a second aggregate with its own
// events, table and repository methods — is gone; the divergence between the two is what let #2643 happen.
public sealed record FollowStudioCommand(PlatformActorId FollowerId, TenantId StudioId);

public sealed class FollowStudioHandler
{
    private readonly IEdgeRepository _edges;

    public FollowStudioHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(FollowStudioCommand command, CancellationToken cancellationToken)
    {
        var followed = FollowedRef.ForStudio(command.StudioId);

        var existing = await _edges.FindFollowAsync(command.FollowerId, followed, cancellationToken).ConfigureAwait(false);
        if (existing is not null) return;

        await _edges.AddFollowAsync(FollowEdge.Open(command.FollowerId, followed), cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record UnfollowStudioCommand(PlatformActorId FollowerId, TenantId StudioId);

public sealed class UnfollowStudioHandler
{
    private readonly IEdgeRepository _edges;

    public UnfollowStudioHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(UnfollowStudioCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges
            .FindFollowAsync(command.FollowerId, FollowedRef.ForStudio(command.StudioId), cancellationToken)
            .ConfigureAwait(false);

        if (edge is null) return;

        edge.Sever();
        await _edges.RemoveFollowAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
