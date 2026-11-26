// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Modules.Scheduling.Application.PlatformAdmin;

public sealed record GetStudioClassIdsInWindowForOperatorQuery(OperatorContext Operator, Guid StudioId, DateTimeOffset FromUtc, DateTimeOffset ToUtc);

/// <summary>
/// The ids of the classes of one space that start in [from, to] — ids and nothing else, so the operator's studio card can ask Booking how
/// many of them are booked without Booking reading Scheduling (#7554, D34-S2). Writes no audit entry of its own: it is composed into the
/// studio detail, whose opening the Platform module has already recorded.
/// </summary>
public sealed class GetStudioClassIdsInWindowForOperatorHandler
{
    private readonly IScheduleSlotRepository _slots;

    public GetStudioClassIdsInWindowForOperatorHandler(IScheduleSlotRepository slots) => _slots = slots;

    public async Task<IReadOnlyList<Guid>> HandleAsync(GetStudioClassIdsInWindowForOperatorQuery query, CancellationToken cancellationToken)
    {
        var slots = await _slots.GetInWindowAsync(new TenantId(query.StudioId), query.FromUtc, query.ToUtc, cancellationToken).ConfigureAwait(false);
        return slots.Select(s => s.Id.Value).ToList();
    }
}
