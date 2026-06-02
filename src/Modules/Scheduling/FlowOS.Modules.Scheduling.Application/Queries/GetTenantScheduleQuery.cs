using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetTenantScheduleQuery(TenantId TenantId);

public sealed class GetTenantScheduleQueryHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetTenantScheduleQueryHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        GetTenantScheduleQuery query,
        CancellationToken cancellationToken)
    {
        var slots = await _repository.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return slots.Select(ScheduleSlotDto.From).ToList();
    }
}
