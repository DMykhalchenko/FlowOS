// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetUnclaimedOpenSlotsQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetUnclaimedOpenSlotsHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetUnclaimedOpenSlotsHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(GetUnclaimedOpenSlotsQuery query, CancellationToken cancellationToken)
    {
        var slots = await _repository.GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return slots.Where(s => s.InstructorId is null).Select(ScheduleSlotDto.From).ToList();
    }
}
