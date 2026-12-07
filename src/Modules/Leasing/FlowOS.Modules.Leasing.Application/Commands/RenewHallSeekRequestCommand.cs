// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;

namespace FlowOS.Modules.Leasing.Application.Commands;

// «Продовжити» (D52-X63t): another 30 days from now. `TeacherActorId` comes from the session.
public sealed record RenewHallSeekRequestCommand(PlatformActorId TeacherActorId);

public sealed class RenewHallSeekRequestHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly TimeProvider _clock;

    public RenewHallSeekRequestHandler(IHallSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(RenewHallSeekRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindOpenAsync(command.TeacherActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_seek.not_open");

        request.Renew(_clock.GetUtcNow());

        if (!await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("hall_seek.not_open");
    }
}
