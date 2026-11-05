// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// «Для кого» (D49-D6): the whole set at once; an empty list clears it. The aggregate refuses the sensitive four
// until the privacy review (DEC-354) and anything it does not know.
public sealed record SetPractitionerAudiencesCommand(PlatformActorId ActorId, IReadOnlyList<string> AudienceKeys);

public sealed class SetPractitionerAudiencesHandler
{
    private readonly IPractitionerProfileRepository _repository;

    private readonly TimeProvider _time;

    public SetPractitionerAudiencesHandler(IPractitionerProfileRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<PractitionerProfileDto> HandleAsync(SetPractitionerAudiencesCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.SetAudiences(command.AudienceKeys, _time.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
