// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// DEC-283 (D28-M2) — the student decides whether ONE teacher sees one contact channel; Show = null returns
// the channel to the student's global setting.
public sealed record SetEdgeContactDisclosureCommand(
    PlatformActorId StudentId,
    PlatformActorId TeacherId,
    TeacherContactDisclosureKind Channel,
    bool? Show);

public sealed class SetEdgeContactDisclosureHandler
{
    private readonly IEdgeRepository _edges;
    private readonly TimeProvider _clock;

    public SetEdgeContactDisclosureHandler(IEdgeRepository edges, TimeProvider? clock = null)
    {
        _edges = edges;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(SetEdgeContactDisclosureCommand command, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindTeacherEdgeAsync(command.TeacherId, command.StudentId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.edge_not_found");

        edge.SetContactDisclosureOverride(command.Channel, command.Show, _clock.GetUtcNow());
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
