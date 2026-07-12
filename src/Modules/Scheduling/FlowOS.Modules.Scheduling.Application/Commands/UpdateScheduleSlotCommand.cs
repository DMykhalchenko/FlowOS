using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record UpdateScheduleSlotCommand(
    TenantId TenantId,
    ScheduleSlotId SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    // #2507 — required on edit too: clearing a class's discipline would silently remove it from every
    // student's feed. Editing must not be a back door out of the create rule.
    string Discipline,
    HallId? HallId = null,
    long? PriceKopecks = null,
    string? Description = null);

public sealed class UpdateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public UpdateScheduleSlotHandler(IScheduleSlotRepository repository, IHallRepository halls, IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        UpdateScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        // #2507 + #2093: same invariants as create — required, and from the declared taxonomy.
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        // Load the target hall's capacity exactly like the create handler so UpdateDetails can re-run the
        // hall-capacity invariant (INV-SCH-HALL-001) against the edited capacity/hall pair.
        int? hallCapacity = null;
        if (command.HallId is not null)
        {
            var hall = await _halls.FindAsync(command.HallId.Value, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
        }

        slot.UpdateTimeRange(new TimeRange(command.StartUtc, command.EndUtc));
        slot.UpdateDetails(command.Title, command.Discipline, command.HallId, command.Capacity, command.PriceKopecks, hallCapacity, command.Description);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
