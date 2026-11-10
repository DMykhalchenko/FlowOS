// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Hiding;

public sealed record ApplySubjectHidingChangedCommand(PlatformActorId ActorId, int Level, long Version);

public sealed class ApplySubjectHidingChangedHandler
{
    private readonly IHiddenActorProjection _projection;

    public ApplySubjectHidingChangedHandler(IHiddenActorProjection projection) => _projection = projection;

    public Task HandleAsync(ApplySubjectHidingChangedCommand command, CancellationToken cancellationToken) =>
        _projection.ApplyAsync(command.ActorId, command.Level, command.Version, cancellationToken);
}
