// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;

namespace FlowOS.Modules.Leasing.Application.Commands;

public sealed record CloseHallSeekRequestOnRentalCommand(PlatformActorId TeacherActorId, Guid HallId, DateTimeOffset Now);

// D52-X63x (4), #12375: a teacher who booked a hall straight from the «зал підійшов» row has answered their own request. The request is closed only when that hall is the one they were told about
// (a notice of this request names it): a booking of any other hall says nothing about the request. The offer path already books its own request, so a request found booked here is left alone.
// Returns whether this call booked it; a request answered by someone else in the meantime is a lost race and the answer, not a failure.
public sealed class CloseHallSeekRequestOnRentalHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly IHallSeekNoticeRepository _notices;

    public CloseHallSeekRequestOnRentalHandler(IHallSeekRepository requests, IHallSeekNoticeRepository notices)
    {
        _requests = requests;
        _notices = notices;
    }

    public async Task<bool> HandleAsync(CloseHallSeekRequestOnRentalCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindOpenAsync(command.TeacherActorId, cancellationToken).ConfigureAwait(false);
        if (request is null || !request.IsOpenAt(command.Now))
            return false;

        var told = await _notices.ListForRequestAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (!told.Any(n => n.HallId == command.HallId))
            return false;

        request.Book(command.Now);
        return await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
