// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record CreatePractitionerProfileCommand(PlatformActorId ActorId, string DisplayName);

public sealed class CreatePractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public CreatePractitionerProfileHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        CreatePractitionerProfileCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await FreeSlugProfileFactory
            .CreateAsync(_repository, command.ActorId, command.DisplayName, cancellationToken)
            .ConfigureAwait(false);

        await _repository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
