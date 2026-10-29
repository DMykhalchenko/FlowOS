// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #8667 — a Queued entry does not outlive its client's booking for the same slot. A promotion holds no seat, so a
// queued client can book directly; the entry would then only be offered a seat they cannot accept.
// Idempotent: a redelivery, or a client who was never queued, finds no Queued entry.
public sealed record CloseQueuedEntryOnBookingCommand(TenantId TenantId, BookingSubject Subject, SlotId SlotId)
{
    public CloseQueuedEntryOnBookingCommand(TenantId TenantId, ClientId ClientId, SlotId SlotId)
        : this(TenantId, BookingSubject.OfClient(ClientId), SlotId)
    {
    }
}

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
            .FindQueuedAsync(command.TenantId, command.Subject, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        // DEC-282 (#8781) — a practitioner's student who books the seat they were OFFERED has accepted it: the offer is over, the entry is
        // Accepted and keeps the seat key (that seat is answered and taken). A client's offer is closed by the expiry job as before.
        if (entry is null && command.Subject.Kind == BookingSubjectKind.PlatformActor)
            return await AcceptOfferedAsync(command, cancellationToken).ConfigureAwait(false);

        if (entry is null)
            return false;

        entry.Remove(BookedDirectlyReasonCode, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<bool> AcceptOfferedAsync(CloseQueuedEntryOnBookingCommand command, CancellationToken cancellationToken)
    {
        var offered = await _repository
            .FindPromotedAsync(command.TenantId, command.Subject, command.SlotId, cancellationToken)
            .ConfigureAwait(false);
        if (offered is null)
            return false;

        var now = _clock.GetUtcNow();
        if (offered.IsPromotionExpired(now))
        {
            // The offer lapsed before the job noticed. The person holds the seat now, so they leave the queue rather than be offered one again.
            offered.ExpirePromotion(now);
            offered.Remove(BookedDirectlyReasonCode, now);
        }
        else
        {
            offered.AcceptPromotion(now);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
