// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record DismissTeacherSeekRequestCommand(TeacherSeekRequestId RequestId, PlatformActorId TeacherId);

// «Не цікаво» (D52-X63c): the teacher's row leaves «Потребує дії» and the space never sees it. Dismissing twice is a no-op; dismissing
// after responding is refused (the space already sees the teacher).
public sealed class DismissTeacherSeekRequestHandler
{
    private readonly ITeacherSeekRepository _requests;
    private readonly TimeProvider _clock;

    public DismissTeacherSeekRequestHandler(ITeacherSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(DismissTeacherSeekRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindRequestForAnswerAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekNotFound);

        var existing = await _requests.FindResponseAsync(command.RequestId, command.TeacherId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            if (existing.Kind == TeacherSeekResponseKind.Responded)
                throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekAlreadyAnswered);
            return;
        }

        await _requests.AddAsync(TeacherSeekResponse.Dismiss(request, command.TeacherId, _clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
