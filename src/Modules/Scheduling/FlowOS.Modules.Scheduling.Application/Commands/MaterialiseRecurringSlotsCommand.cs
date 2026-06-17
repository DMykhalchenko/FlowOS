using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record MaterialiseRecurringSlotsCommand(
    TenantId TenantId,
    RecurringScheduleId ScheduleId,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed record MaterialiseRecurringSlotsResult(int SlotCount, IReadOnlyList<Guid> SlotIds);

public sealed class MaterialiseRecurringSlotsHandler
{
    private readonly IRecurringScheduleRepository _scheduleRepository;
    private readonly IScheduleSlotRepository _slotRepository;

    public MaterialiseRecurringSlotsHandler(
        IRecurringScheduleRepository scheduleRepository,
        IScheduleSlotRepository slotRepository)
    {
        _scheduleRepository = scheduleRepository;
        _slotRepository = slotRepository;
    }

    public async Task<MaterialiseRecurringSlotsResult> HandleAsync(
        MaterialiseRecurringSlotsCommand command,
        CancellationToken cancellationToken)
    {
        var schedule = await _scheduleRepository
            .FindAsync(command.ScheduleId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.recurring_schedule_not_found");

        var slots = schedule.MaterialiseSlots(command.From, command.To);

        foreach (var slot in slots)
            await _slotRepository.AddAsync(slot, cancellationToken).ConfigureAwait(false);

        await _slotRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MaterialiseRecurringSlotsResult(slots.Count, slots.Select(s => s.Id.Value).ToList());
    }
}
