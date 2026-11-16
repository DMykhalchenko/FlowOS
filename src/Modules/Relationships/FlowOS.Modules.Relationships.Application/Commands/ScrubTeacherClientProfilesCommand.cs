// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

// #7481, DEC-278 item 4, INV-REL-004 — a studio erased a client: the one-time copy of the client's first name (and the teacher's note) on every teacher's profile of that person goes. A client
// with no linked actor has no teacher profile to find, so it does nothing. Idempotent: a redelivery finds profiles with nothing left to clear and writes nothing.
public sealed record ScrubTeacherClientProfilesCommand(PlatformActorId? ClientActorId);

public sealed class ScrubTeacherClientProfilesHandler
{
    private readonly ITeacherClientRepository _repository;

    public ScrubTeacherClientProfilesHandler(ITeacherClientRepository repository) => _repository = repository;

    public async Task<int> HandleAsync(ScrubTeacherClientProfilesCommand command, CancellationToken cancellationToken)
    {
        if (command.ClientActorId is not { } actor)
            return 0;

        var scrubbed = 0;
        foreach (var profile in await _repository.FindProfilesByClientActorAsync(actor, cancellationToken).ConfigureAwait(false))
        {
            if (profile.DisplayLabel is null && profile.Note is null)
                continue;

            profile.ScrubOnClientDataErased();
            scrubbed++;
        }

        if (scrubbed > 0)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return scrubbed;
    }
}
