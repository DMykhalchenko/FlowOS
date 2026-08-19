// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// #3121 — who is queued for THIS slot, in order. The «Хто записався» step (#3111) needs a «У черзі»
// section, and none of the three pre-existing waitlist reads answered this: GetWaitlistPositionQuery and
// GetClientWaitlistEntryQuery look up ONE entry you already have the ids for, and GetTenantWaitlistInWindow
// spans the whole studio at ANY status for the «Черга» feed cell. The queue for one slot, still-queued
// only, was unreadable — which is why the sign-up list showed no waitlist and its first draft branched on a
// "Waitlisted" booking status that can never exist (BookingStatus is Requested | Confirmed | Cancelled).
//
// Still-queued is Status == Queued and nothing else: ExpirePromotion resets a lapsed promotion BACK to
// Queued, and Remove/TryPromote move an entry OUT of it — so a promoted or expired-then-removed entry is
// not Queued, and the repository's GetQueuedBySlotAsync (Status == Queued, OrderBy Position) already
// encodes exactly that. This query wraps it; the ordering by position is the whole point, because the
// person at the top is the first a host calls when a seat frees.
public sealed record GetSlotWaitlistQuery(TenantId TenantId, SlotId SlotId);

public sealed class GetSlotWaitlistQueryHandler
{
    private readonly IWaitlistRepository _repository;

    public GetSlotWaitlistQueryHandler(IWaitlistRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<WaitlistDto>> HandleAsync(
        GetSlotWaitlistQuery query, CancellationToken cancellationToken)
    {
        var entries = await _repository
            .GetQueuedBySlotAsync(query.TenantId, query.SlotId, cancellationToken)
            .ConfigureAwait(false);

        return entries.Select(WaitlistDto.From).ToList();
    }
}
