// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

/// <summary>
/// #7337 — answers Leasing's <see cref="IHallWindowAvailability"/> from Scheduling: the hall must be the landlord's own, and the
/// studio's own classes must not already fill the window. In the Web layer because it needs both modules and neither may
/// reference the other — the same reason RentChargeOnScheduleCreatedHandler lives here.
/// </summary>
/// <remarks>
/// It does not look at hall opening hours: the model has no such notion yet (the D16/D18 decisions do not define one), so a
/// window outside the hours the studio actually works is not refused here. That is a stated gap, not an oversight.
/// </remarks>
public sealed class HallWindowAvailability : IHallWindowAvailability
{
    private readonly IHallRepository _halls;
    private readonly IScheduleSlotRepository _slots;

    public HallWindowAvailability(IHallRepository halls, IScheduleSlotRepository slots)
    {
        _halls = halls;
        _slots = slots;
    }

    public async Task EnsureFreeAsync(
        TenantId landlordTenantId, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken)
    {
        var id = new HallId(hallId);

        _ = await _halls.FindAsync(id, landlordTenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        // The studio's own non-cancelled classes in the hall — the same overlap read slot creation uses (#3352). A class of
        // a teacher who rents here is in the hall too, which is why a SECOND rental of the window is refused by the
        // confirmed-request check and not by this one.
        var overlapping = await _slots
            .GetOverlappingAsync(landlordTenantId, startUtc, endUtc, id, instructorId: null, excludeSlotId: null, cancellationToken)
            .ConfigureAwait(false);

        if (overlapping.Count > 0)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.HallUnavailable);
    }
}
