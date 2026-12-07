// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;

namespace FlowOS.Modules.Leasing.Application.Commands;

// «Скасувати» (D52-X63t). The teacher's own open request; `TeacherActorId` comes from the session.
public sealed record WithdrawHallSeekRequestCommand(PlatformActorId TeacherActorId);

public sealed class WithdrawHallSeekRequestHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly TimeProvider _clock;

    public WithdrawHallSeekRequestHandler(IHallSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(WithdrawHallSeekRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindOpenAsync(command.TeacherActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_seek.not_open");

        request.Withdraw(_clock.GetUtcNow());

        if (!await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("hall_seek.not_open");
    }
}
