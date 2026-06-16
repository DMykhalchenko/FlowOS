using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record ClearPractitionerAvatarCommand(PlatformActorId ActorId);

public sealed class ClearPractitionerAvatarHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public ClearPractitionerAvatarHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        ClearPractitionerAvatarCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.ClearAvatar();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
