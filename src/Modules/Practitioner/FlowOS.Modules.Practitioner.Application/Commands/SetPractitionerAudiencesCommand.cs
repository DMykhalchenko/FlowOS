// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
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
    private readonly IReleaseFlagGate? _flags;

    public SetPractitionerAudiencesHandler(IPractitionerProfileRepository repository, TimeProvider time, IReleaseFlagGate? flags = null)
    {
        _repository = repository;
        _time = time;
        _flags = flags;
    }

    public async Task<PractitionerProfileDto> HandleAsync(SetPractitionerAudiencesCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        // #7673 (R11) — the four sensitive audiences are written only while the confidential-class rule is on: declaring one is what makes the leader's classes confidential, so it must not be possible while that rule is dark.
        profile.SetAudiences(command.AudienceKeys, _time.GetUtcNow(), allowSensitive: _flags?.IsEnabled(ReleaseFlags.SchedulingConfidentialClass) == true);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
