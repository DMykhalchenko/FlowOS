// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record ProvisionStudentProfileCommand(PlatformActorId ActorId, string DisplayName);

public sealed class ProvisionStudentProfileHandler
{
    private readonly IStudentProfileRepository _repository;

    public ProvisionStudentProfileHandler(IStudentProfileRepository repository)
        => _repository = repository;

    public async Task<StudentProfileDto> HandleAsync(
        ProvisionStudentProfileCommand command,
        CancellationToken cancellationToken)
    {
        var existing = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return StudentProfileDto.From(existing);

        var profile = StudentProfile.Provision(command.ActorId, command.DisplayName);
        await _repository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return StudentProfileDto.From(profile);
    }
}
