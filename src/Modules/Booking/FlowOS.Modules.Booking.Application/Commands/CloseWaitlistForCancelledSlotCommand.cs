// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #8668 — a cancelled class closes its queue, the way CancelBookingsForCancelledSlotCommand takes its bookings.
// Keyed by the slot alone for the same reason: a SlotId is globally unique and the caller is the Scheduling
// event's consumer, so the slot id is already the trusted scope.
public sealed record CloseWaitlistForCancelledSlotCommand(SlotId SlotId);

public sealed class CloseWaitlistForCancelledSlotHandler
{
    private readonly IWaitlistRepository _repository;
    private readonly TimeProvider _clock;

    public CloseWaitlistForCancelledSlotHandler(IWaitlistRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<int> HandleAsync(
        CloseWaitlistForCancelledSlotCommand command,
        CancellationToken cancellationToken)
    {
        var entries = await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false);
        var live = entries.Where(e => e.Status is WaitlistStatus.Queued or WaitlistStatus.Promoted).ToList();
        if (live.Count == 0)
        {
            return 0;
        }

        var now = _clock.GetUtcNow();
        foreach (var entry in live)
        {
            entry.CloseBecauseClassCancelled(now);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return live.Count;
    }
}
