// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record ActivateStudentFacetCommand(PlatformActorId ActorId, string DisplayName);

public sealed class ActivateStudentFacetHandler
{
    private readonly IStudentProfileRepository _repository;

    public ActivateStudentFacetHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto> HandleAsync(ActivateStudentFacetCommand command, CancellationToken ct)
    {
        var existing = await _repository.FindByActorAsync(command.ActorId, ct).ConfigureAwait(false);
        if (existing is not null)
            return StudentProfileDto.From(existing);

        var profile = StudentProfile.Provision(command.ActorId, command.DisplayName);
        await _repository.AddAsync(profile, ct).ConfigureAwait(false);
        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
        return StudentProfileDto.From(profile);
    }
}
