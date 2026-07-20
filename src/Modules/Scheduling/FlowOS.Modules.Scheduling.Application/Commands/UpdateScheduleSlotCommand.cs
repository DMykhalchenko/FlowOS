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
    // #2534 — the same for the PLACE: an edit that cleared it would put the class back to happening
    // nowhere. Null here means "keep resolving the studio's own space", not "no space".
    HallId? HallId = null,
    long? PriceKopecks = null,
    string? Description = null,
    // #2095 — the class cover image URL, resent whole on every save (same convention as Description):
    // the edit form carries the slot's current value forward, or the freshly uploaded one, or null to
    // clear it. Null/whitespace clears the image.
    string? CoverImageUrl = null);

public sealed class UpdateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly TimeProvider _clock;

    public UpdateScheduleSlotHandler(
        IScheduleSlotRepository repository,
        IHallRepository halls,
        IDisciplineTaxonomyReader taxonomy,
        TimeProvider? clock = null)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
        _clock = clock ?? TimeProvider.System;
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

        // The target space: the one named, or the class's current one. An edit must never be able to
        // leave a class placeless (#2534) — the same reason it cannot clear the discipline (#2507).
        var hallId = command.HallId ?? slot.HallId;
        var hall = await _halls.FindAsync(hallId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        // #3067 — the aggregate refuses a MOVE of a class that has begun; an unchanged range passes through
        // untouched, so the details below can still be corrected on a past class.
        slot.UpdateTimeRange(new TimeRange(command.StartUtc, command.EndUtc), _clock.GetUtcNow());
        slot.UpdateDetails(command.Title, command.Discipline, hall.Id, command.Capacity, command.PriceKopecks, hall.Capacity, command.Description);
        slot.SetCoverImage(command.CoverImageUrl);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
