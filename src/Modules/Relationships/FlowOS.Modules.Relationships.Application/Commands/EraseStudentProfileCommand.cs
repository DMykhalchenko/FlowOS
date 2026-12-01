// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record EraseStudentProfileCommand(PlatformActorId ActorId);

// #7673 (R8, F11) — the account was erased (DEC-303), and the profile of the student goes with it: the declared disciplines and the city were held nowhere an erasure reached. No profile is nothing to erase.
public sealed class EraseStudentProfileHandler
{
    private readonly IStudentProfileRepository _repository;
    private readonly TimeProvider _clock;

    public EraseStudentProfileHandler(IStudentProfileRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<bool> HandleAsync(EraseStudentProfileCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return false;

        profile.Erase(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
