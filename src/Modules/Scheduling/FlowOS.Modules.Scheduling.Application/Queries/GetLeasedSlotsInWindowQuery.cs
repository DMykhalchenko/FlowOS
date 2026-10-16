// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #6328 — the classes a FREE host lease was used for, as its detail sheet lists them. A paid lease is listed
// from its rent charges instead, because those record the grant that authorised each class at its creation
// instant — which a slot does not store. A free lease raises no charges (DEC-096), so a slot's own fields are
// all there is (owner ruling on #6328): owned by the grantee, in the granting studio's tenant, in the leased
// hall (null = the whole studio, HostLease.AuthorisesAt's own meaning), starting inside [From, To) — the lease
// window's exclusive end — and not cancelled (a cancelled occurrence never happened, DEC-096).
// HallId is the Leasing side's opaque Guid, compared by value, never parsed into Scheduling's HallId there.
public sealed record GetLeasedSlotsInWindowQuery(
    TenantId LandlordTenantId,
    PlatformActorId GranteeActorId,
    Guid? HallId,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetLeasedSlotsInWindowQueryHandler
{
    private readonly IScheduleSlotRepository _slots;

    public GetLeasedSlotsInWindowQueryHandler(IScheduleSlotRepository slots) => _slots = slots;

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        GetLeasedSlotsInWindowQuery query, CancellationToken cancellationToken)
    {
        var owner = SlotOwner.Practitioner(query.GranteeActorId);
        var slots = await _slots
            .GetInWindowAsync(query.LandlordTenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return slots
            .Where(s => s.Owner == owner
                && s.Status != ScheduleSlotStatus.Cancelled
                && s.ScheduledRange.StartUtc < query.To
                && (query.HallId is null || s.HallId?.Value == query.HallId))
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .Select(ScheduleSlotDto.From)
            .ToList();
    }
}
