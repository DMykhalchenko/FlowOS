// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Commands;

public sealed record ReopenHallSeekRequestOnRefusalCommand(PlatformActorId TeacherActorId, Guid HallId, DateTimeOffset Now);

// D52-X63x (4), #12476: a rental the hall's owner refused had closed the teacher's «Шукаю зал» request (the row «зал підійшов», or a booked offer), so the refusal gives it back.
// Only the teacher's LATEST request, only when it is the Booked one, only when that hall is the one that answered it (a notice or the booked offer names it) and only while its own 30 days
// have not run out: a request the teacher has since replaced, or one that ended otherwise, stays as it is. Returns whether this call reopened it; every reason it did not is an answer.
public sealed class ReopenHallSeekRequestOnRefusalHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly IHallSeekNoticeRepository _notices;
    private readonly IHallSeekOfferRepository _offers;

    public ReopenHallSeekRequestOnRefusalHandler(IHallSeekRepository requests, IHallSeekNoticeRepository notices, IHallSeekOfferRepository offers)
    {
        _requests = requests;
        _notices = notices;
        _offers = offers;
    }

    public async Task<bool> HandleAsync(ReopenHallSeekRequestOnRefusalCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindLatestTrackedAsync(command.TeacherActorId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.Status != HallSeekStatus.Booked || command.Now >= request.ExpiresAtUtc)
            return false;

        var answeredByThatHall = (await _notices.ListForRequestAsync(request.Id, cancellationToken).ConfigureAwait(false)).Any(n => n.HallId == command.HallId)
            || await _offers.HasBookedAsync(request.Id, command.HallId, cancellationToken).ConfigureAwait(false);
        if (!answeredByThatHall)
            return false;

        request.Reopen(command.Now);
        return await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
