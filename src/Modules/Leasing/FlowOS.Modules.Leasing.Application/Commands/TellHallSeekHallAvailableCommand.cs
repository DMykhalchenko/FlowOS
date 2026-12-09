// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Commands;

// «Шукаю зал» (D52-X63u, #12320 layer 9): a hall fitting this request exists. `EventAtUtc` is when the hall opened or the rental was cancelled — the event's own time, never the delivery time.
public sealed record TellHallSeekHallAvailableCommand(HallSeekRequestId RequestId, Guid HallId, HallSeekNoticeTrigger Trigger, DateTimeOffset EventAtUtc, DateTimeOffset? WindowEndUtc = null);

// What this does NOT decide is whether the hall fits: capacity and the hall's own terms belong to Scheduling and Leasing's terms, so the caller (the host, which composes them) asks that first.
// It decides the rest of D52-X63u: the request is open, the event is not older than the request (no retroactive notice), nobody was told yet, and no host has a live offer to it.
public sealed class TellHallSeekHallAvailableHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly IHallSeekOfferRepository _offers;
    private readonly IHallSeekNoticeRepository _notices;
    private readonly TimeProvider _clock;

    public TellHallSeekHallAvailableHandler(IHallSeekRepository requests, IHallSeekOfferRepository offers, IHallSeekNoticeRepository notices, TimeProvider clock)
    {
        _requests = requests;
        _offers = offers;
        _notices = notices;
        _clock = clock;
    }

    // True when the teacher is told now; false for every reason they are not (all of them are an answer, none a failure).
    public async Task<bool> HandleAsync(TellHallSeekHallAvailableCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var request = await _requests.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.Status != HallSeekStatus.Open || request.ExpiresAtUtc <= now || command.EventAtUtc < request.PublishedAtUtc)
            return false;

        if ((await _notices.ListNoticedAsync([request.Id], cancellationToken).ConfigureAwait(false)).Contains(request.Id.Value))
            return false;

        if ((await _offers.ListLiveForRequestAsync(request.Id, cancellationToken).ConfigureAwait(false)).Count > 0)
            return false;

        await _notices.AddAsync(HallSeekNotice.Tell(request, command.HallId, command.Trigger, now, command.WindowEndUtc), cancellationToken).ConfigureAwait(false);
        return await _notices.TrySaveAsync(cancellationToken).ConfigureAwait(false);
    }
}
