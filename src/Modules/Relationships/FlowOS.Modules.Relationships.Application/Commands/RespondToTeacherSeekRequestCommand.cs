// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record RespondToTeacherSeekRequestCommand(TeacherSeekRequestId RequestId, PlatformActorId TeacherId);

// «Відгукнутися» (D52-X63c): one response per (request, teacher). Whether this teacher is one the request is for — the discipline and
// the city — is a read of the practitioner side that layer 3 adds; here the rule is only that the request is open and the answer is single.
public sealed class RespondToTeacherSeekRequestHandler
{
    private readonly ITeacherSeekRepository _requests;
    private readonly TimeProvider _clock;

    public RespondToTeacherSeekRequestHandler(ITeacherSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(RespondToTeacherSeekRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindRequestForAnswerAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekNotFound);

        var now = _clock.GetUtcNow();
        var existing = await _requests.FindResponseAsync(command.RequestId, command.TeacherId, cancellationToken).ConfigureAwait(false);

        if (existing is null)
            await _requests.AddAsync(TeacherSeekResponse.Respond(request, command.TeacherId, now), cancellationToken).ConfigureAwait(false);
        else
            existing.RespondAfterDismiss(request, now);

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
