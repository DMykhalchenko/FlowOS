// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The read behind the «Заняття» feed cell (#2532, epic #2473): every slot of the tenant starting in
// [From, To], ANY status — DRAFTS INCLUDED, which is the whole point. The studio's existing «Студія» cell
// shows only booking-open slots that have an instructor, so a draft class is invisible in the feed
// entirely: it exists, it has a time, and it is on nobody's screen. Status marks the row; it does not
// select which rows exist.
public sealed record GetTenantSlotsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantSlotsInWindowQueryHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetTenantSlotsInWindowQueryHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        GetTenantSlotsInWindowQuery query, CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return slots.Select(ScheduleSlotDto.From).ToList();
    }
}
