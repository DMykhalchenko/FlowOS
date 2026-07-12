using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #2171: create a recurring series of slots from a first occurrence + a recurrence pattern. Ends by
// EITHER an UntilUtc date OR an OccurrenceCount (exactly one; count wins if both supplied). Every
// generated slot is an ordinary ScheduleSlot sharing one freshly-minted RecurrenceGroupId.
public sealed record CreateSlotSeriesCommand(
    TenantId TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    RecurrenceFrequency Frequency,
    // #2507 — required: an untagged class reaches no student's feed (see CreateScheduleSlotCommand).
    string Discipline,
    DateTimeOffset? UntilUtc = null,
    int? OccurrenceCount = null,
    StudioInstructorId? InstructorId = null,
    HallId? HallId = null,
    long? PriceKopecks = null,
    string? Description = null);

public sealed class CreateSlotSeriesHandler
{
    // A sane upper bound so an until-date far in the future never generates an unbounded run (#2171).
    public const int MaxOccurrences = 52;

    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public CreateSlotSeriesHandler(IScheduleSlotRepository repository, IHallRepository halls, IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        CreateSlotSeriesCommand command,
        CancellationToken cancellationToken)
    {
        // #2093: same taxonomy invariant as the single-slot create path.
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        if (!Enum.IsDefined(command.Frequency))
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid);

        if (command.OccurrenceCount is null && command.UntilUtc is null)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceEndRequired);

        if (command.OccurrenceCount is int count)
        {
            if (count < 1)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountInvalid);
            if (count > MaxOccurrences)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountExceedsMax);
        }

        // Count takes precedence; only validate the until-date when it is the sole terminator.
        if (command.OccurrenceCount is null && command.UntilUtc is DateTimeOffset until && until < command.StartUtc)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart);

        int? hallCapacity = null;
        if (command.HallId is not null)
        {
            var hall = await _halls.FindAsync(command.HallId.Value, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
        }

        var groupId = Guid.NewGuid();
        var duration = command.EndUtc - command.StartUtc;
        var slots = new List<ScheduleSlot>();
        var start = command.StartUtc;

        for (var i = 0; i < MaxOccurrences; i++)
        {
            if (command.OccurrenceCount is int c && i >= c)
                break;
            if (command.UntilUtc is DateTimeOffset u && start > u)
                break;

            var slot = ScheduleSlot.Create(
                command.TenantId,
                command.Title,
                new TimeRange(start, start + duration),
                command.Capacity,
                command.Discipline,
                command.InstructorId,
                recurrenceGroupId: groupId,
                hallId: command.HallId,
                hallCapacity: hallCapacity,
                priceKopecks: command.PriceKopecks,
                description: command.Description);
            slots.Add(slot);

            start = Advance(start, command.Frequency);
        }

        foreach (var slot in slots)
            await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return [.. slots.Select(ScheduleSlotDto.From)];
    }

    private static DateTimeOffset Advance(DateTimeOffset from, RecurrenceFrequency frequency) => frequency switch
    {
        RecurrenceFrequency.Weekly => from.AddDays(7),
        RecurrenceFrequency.Monthly => from.AddMonths(1),
        _ => throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid),
    };
}
