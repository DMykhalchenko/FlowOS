// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetTenantScheduleQuery(TenantId TenantId, PageRequest Page);

public sealed class GetTenantScheduleQueryHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetTenantScheduleQueryHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<PagedResult<ScheduleSlotDto>> HandleAsync(
        GetTenantScheduleQuery query,
        CancellationToken cancellationToken)
    {
        var total = await _repository.CountByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var slots = await _repository.GetByTenantAsync(query.TenantId, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<ScheduleSlotDto>.From(slots.Select(ScheduleSlotDto.From).ToList(), total, query.Page);
    }
}
