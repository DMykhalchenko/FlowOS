// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

// DEC-097 (owner ruling Q4) — per-client hide preference. Teacher-only, filters
// GetClientRelationshipsForTeacherQuery's result set; never touches a TeacherClientAct row.
public sealed record SetTeacherClientVisibilityCommand(
    PlatformActorId TeacherId, PlatformActorId ClientActorId, bool Hidden);

public sealed class SetTeacherClientVisibilityHandler
{
    private readonly ITeacherClientRepository _repository;

    public SetTeacherClientVisibilityHandler(ITeacherClientRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTeacherClientVisibilityCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository
            .FindProfileAsync(command.TeacherId, command.ClientActorId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.no_client_relationship");

        profile.SetHidden(command.Hidden, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
