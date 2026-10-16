// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>
/// The platform write basis (<see cref="IPlatformWriteBasis"/>, ADR-0025 item 3, D24-A0-1) read from
/// <c>TeacherStudentEdge</c> — here, in <c>Relationships</c>, so the edge events are never consumed outside it
/// (<c>TeacherEdgeDeliveryReadGuardTests</c> stays untouched).
/// </summary>
public sealed class PlatformWriteBasis : IPlatformWriteBasis
{
    private readonly IEdgeRepository _edges;

    public PlatformWriteBasis(IEdgeRepository edges) => _edges = edges;

    public async Task<ChannelState> GetAsync(PlatformActorId a, PlatformActorId b, CancellationToken cancellationToken)
    {
        if (a == b)
            return ChannelState.None;

        var aTeaches = await _edges.FindTeacherEdgeAsync(a, b, cancellationToken).ConfigureAwait(false);
        var bTeaches = await _edges.FindTeacherEdgeAsync(b, a, cancellationToken).ConfigureAwait(false);

        // SeverTeacherEdgeHandler hard-deletes a severed edge, so absence is already «no basis». A closed channel is
        // terminal (INV-REL-007) and is checked first: an open edge in the other direction does not reopen it.
        if (aTeaches is { IsChannelOpen: false } || bTeaches is { IsChannelOpen: false })
            return ChannelState.Revoked;

        return aTeaches is not null || bTeaches is not null ? ChannelState.Open : ChannelState.None;
    }
}
