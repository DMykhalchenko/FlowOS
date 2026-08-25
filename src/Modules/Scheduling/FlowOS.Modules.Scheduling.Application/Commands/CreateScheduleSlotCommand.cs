// SPDX-License-Identifier: Apache-2.0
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
    // #2534 — the PLACE. Optional at the boundary, required in the domain: when the caller names none,
    // the handler resolves the studio's default space (every studio has one — the studio IS a space until
    // its owner says otherwise), so the rule never blocks a first-run host who has authored no halls yet.
    HallId? HallId = null,
    StudioInstructorId? InstructorId = null,
    long? PriceKopecks = null,
    string? Description = null,
    // The class cover image URL (#2095): the Web host uploads the file via MediaUploadService first
    // (same shape as Hall.PhotoUrl) and carries only the resulting URL here.
    string? CoverImageUrl = null,
    // #3330 — Class or Masterclass only; Series always goes through CreateSlotSeriesCommand, which is
    // the only path allowed to pair EventType.Series with a RecurrenceGroupId.
    ScheduleEventType EventType = ScheduleEventType.Class,
    // #3659 (owner ruling, variant 3, 2026-08-07) — a slot created through the normal host flow opens
    // for booking immediately; staying a Draft is now the DELIBERATE exception, not the silent default.
    // Before this, every slot was created Draft and needed a SECOND action ("Відкрити для бронювання")
    // to become visible to clients — a host who filled the whole form and pressed create believed the
    // class was published while the storefront stayed empty (Zenbook's live-run finding). A hint on the
    // form (the earlier version of this fix, PR #3784) was rejected: it would have needed a CONDITIONAL
    // default to stay true, which is the same defect in a new shape ("I filled it in and it's still a
    // draft, for a reason I have to remember"). `true` is a plain, unconditional default; a host who
    // wants a draft passes `false` via the form's explicit "Зберегти чернеткою" action.
    bool OpenForBooking = true);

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

        var hall = await ResolveSpaceAsync(command.TenantId, command.HallId, cancellationToken).ConfigureAwait(false);

        // #3352 — refuse a hall/instructor already committed to another overlapping, non-cancelled class.
        await SlotAvailabilityGuard.EnsureAvailableAsync(
            _repository, command.TenantId, command.StartUtc, command.EndUtc, hall.Id, command.InstructorId,
            excludeSlotId: null, cancellationToken).ConfigureAwait(false);

        var slot = ScheduleSlot.Create(
            command.TenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.Discipline,
            hall.Id,
            command.InstructorId,
            hallCapacity: hall.Capacity,
            priceKopecks: command.PriceKopecks,
            description: command.Description,
            coverImageUrl: command.CoverImageUrl,
            eventType: command.EventType,
            location: hall.Name);

        if (command.OpenForBooking)
            slot.OpenBooking();

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }

    // The named space, or the studio's own. A studio always has at least one (created with it, #2534) —
    // if it somehow has none, say so plainly rather than silently creating a class that happens nowhere.
    private async Task<Domain.Entities.Hall> ResolveSpaceAsync(
        TenantId tenantId, HallId? hallId, CancellationToken cancellationToken)
    {
        if (hallId is { } id)
            return await _halls.FindAsync(id, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");

        var spaces = await _halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return spaces.Count > 0
            ? spaces[0]
            : throw new InvalidOperationException("schedule.studio_has_no_space");
    }
}

// #3351 — the seed-only counterpart of CreateScheduleSlotCommand. #2836's create-side backdating was
// superseded (owner ruling 2026-07-28): a live user create now refuses a past start, because a
// past-started class is unbookable everywhere else anyway. But demo seeding still legitimately needs to
// produce a slot representing a class that already happened (DemoTeacherRegularCycleScenario's
// "conducted yesterday" fixture, #2599) — this is that route, named for exactly what it does so it is
// never mistaken for a second live-create path. Same shape and validation as CreateScheduleSlotCommand;
// the only difference is calling ScheduleSlot.CreateHistoricalFixture instead of ScheduleSlot.Create.
public sealed record CreateHistoricalScheduleSlotCommand(
    TenantId TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Discipline,
    HallId? HallId = null,
    StudioInstructorId? InstructorId = null,
    long? PriceKopecks = null,
    string? Description = null,
    string? CoverImageUrl = null);

public sealed class CreateHistoricalScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public CreateHistoricalScheduleSlotHandler(IScheduleSlotRepository repository, IHallRepository halls, IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        CreateHistoricalScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        Domain.Entities.Hall hall;
        if (command.HallId is { } id)
        {
            hall = await _halls.FindAsync(id, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
        }
        else
        {
            var spaces = await _halls.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
            hall = spaces.Count > 0 ? spaces[0] : throw new InvalidOperationException("schedule.studio_has_no_space");
        }

        var slot = ScheduleSlot.CreateHistoricalFixture(
            command.TenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.Discipline,
            hall.Id,
            command.InstructorId,
            hallCapacity: hall.Capacity,
            priceKopecks: command.PriceKopecks,
            description: command.Description,
            coverImageUrl: command.CoverImageUrl,
            location: hall.Name);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
