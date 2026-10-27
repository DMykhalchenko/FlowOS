// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #8667 — a Queued entry does not outlive its client's booking for the same slot. A promotion holds no seat, so a
// queued client can book directly; the entry would then only be offered a seat they cannot accept.
// Idempotent: a redelivery, or a client who was never queued, finds no Queued entry.
public sealed record CloseQueuedEntryOnBookingCommand(TenantId TenantId, ClientId ClientId, SlotId SlotId);

public sealed class CloseQueuedEntryOnBookingHandler
{
    public const string BookedDirectlyReasonCode = "booked_directly";

    private readonly IWaitlistRepository _repository;
    private readonly TimeProvider _clock;

    public CloseQueuedEntryOnBookingHandler(IWaitlistRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<bool> HandleAsync(CloseQueuedEntryOnBookingCommand command, CancellationToken cancellationToken)
    {
        var entry = await _repository
            .FindQueuedAsync(command.TenantId, command.ClientId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        if (entry is null)
            return false;

        entry.Remove(BookedDirectlyReasonCode, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
