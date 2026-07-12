using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #2507 — Discipline is required. A class without a practice is nobody's class: since #2500 the
// student's disciplines hard-filter discovery, so an untagged slot reaches no feed at all.
public sealed record CreateScheduleSlotCommand(
    TenantId TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Discipline,
    StudioInstructorId? InstructorId = null,
    HallId? HallId = null,
    long? PriceKopecks = null,
    string? Description = null);

public sealed class CreateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public CreateScheduleSlotHandler(IScheduleSlotRepository repository, IHallRepository halls, IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        CreateScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        // #2507: required — the aggregate enforces it too, but failing here keeps the error at the
        // boundary the caller can act on. #2093: it must also belong to the declared taxonomy —
        // previously any string was accepted (the slug never resolved to an element, silently
        // breaking the aura blend).
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        int? hallCapacity = null;
        if (command.HallId is not null)
        {
            var hall = await _halls.FindAsync(command.HallId.Value, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
        }

        var slot = ScheduleSlot.Create(
            command.TenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.Discipline,
            command.InstructorId,
            hallId: command.HallId,
            hallCapacity: hallCapacity,
            priceKopecks: command.PriceKopecks,
            description: command.Description);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
