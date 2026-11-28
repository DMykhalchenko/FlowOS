// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Load of one slot's editable fields (#2173) for the admin edit form. Returns null when the slot does
// not exist — the edit page then shows a not-found state.
//
// #6523 — TenantId is nullable so this same query serves a practitioner's own edit page too, the
// same shape DEC-109 already gave CreateScheduleSlotCommand: one aggregate operation, not a second
// query for that case. It answers the owner of a class with no studio and of one held in a rented hall
// (#11698). RequestingActorId is consulted ONLY on that path — a tenant-scoped caller is already
// authorized by tenant-claim membership upstream and never needs to supply it.
public sealed record GetSlotForEditQuery(TenantId? TenantId, ScheduleSlotId SlotId, PlatformActorId? RequestingActorId = null);

public sealed class GetSlotForEditHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _clock;

    public GetSlotForEditHandler(IScheduleSlotRepository slots, TimeProvider? clock = null)
    {
        _slots = slots;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<SlotEditDto?> HandleAsync(GetSlotForEditQuery query, CancellationToken cancellationToken)
    {
        if (query.TenantId is { } tenantId)
        {
            var tenantScopedSlot = await _slots.FindAsync(query.SlotId, tenantId, cancellationToken).ConfigureAwait(false);
            // #7306 — a draft with no time yet has no edit model on this (pre-wizard) form, which needs one; the
            // wizard (#7317) reads drafts through its own nullable projection.
            return tenantScopedSlot is null || tenantScopedSlot.TimeRange is null ? null : await WithSeriesAsync(tenantScopedSlot, cancellationToken).ConfigureAwait(false);
        }

        // #6523 — a practitioner's own class is looked up by id (cross-tenant, the same
        // read GetEventDetailQuery already uses): it has no studio, or the studio is only its venue. Ownership is enforced HERE, server-side, never trusted
        // from the Web layer (EditPlatformContentPage's own discipline) — a slot that exists but belongs
        // to someone else collapses to the same null a missing slot returns, matching that precedent:
        // there is nothing for either case that the caller should be told apart.
        var slot = await _slots.FindByIdAsync(query.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TimeRange is null)
            return null;
        if (query.RequestingActorId is not { } actorId || slot.Owner.Kind != SlotOwnerKind.Practitioner || slot.Owner.Id != actorId.Value)
            return null;

        return await WithSeriesAsync(slot, cancellationToken).ConfigureAwait(false);
    }

    private async Task<SlotEditDto> WithSeriesAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        var dto = SlotEditDto.From(slot);
        if (!dto.InSeries)
            return dto;

        var following = await SlotSeries.FollowingAsync(_slots, slot, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return dto with { FollowingCount = following.Count };
    }
}
