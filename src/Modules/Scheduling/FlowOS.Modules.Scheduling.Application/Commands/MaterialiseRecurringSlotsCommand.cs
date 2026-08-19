// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

/// <param name="TimeZoneId">
/// #3058 — the zone in which the template's wall-clock <c>StartTime</c> is meant, e.g. "Europe/Kyiv".
/// Required: "Saturdays at 17:00" is not a moment until someone says where. It is resolved HERE, in
/// Application, and handed to the domain as a <see cref="TimeZoneInfo"/> — the aggregate must not reach
/// for configuration, and the caller must not be able to leave the question unanswered.
/// </param>
public sealed record MaterialiseRecurringSlotsCommand(
    TenantId TenantId,
    RecurringScheduleId ScheduleId,
    DateTimeOffset From,
    DateTimeOffset To,
    string TimeZoneId);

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

        // An unknown zone id must not fall back to UTC: that is precisely the mislabelling #3058 exists to
        // end, and it would land silently on every occurrence of the series.
        var zone = TimeZoneInfo.FindSystemTimeZoneById(command.TimeZoneId);

        var slots = schedule.MaterialiseSlots(command.From, command.To, zone);

        // #3352 — the same availability check the ad-hoc create paths enforce: a template materialises many
        // occurrences at once, and nothing else on this path ever queried for a hall/instructor already
        // committed elsewhere at that time.
        foreach (var slot in slots)
            await SlotAvailabilityGuard.EnsureAvailableAsync(
                _slotRepository, command.TenantId, slot.TimeRange.StartUtc, slot.TimeRange.EndUtc, slot.HallId,
                slot.InstructorId, excludeSlotId: null, cancellationToken).ConfigureAwait(false);

        foreach (var slot in slots)
            await _slotRepository.AddAsync(slot, cancellationToken).ConfigureAwait(false);

        await _slotRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MaterialiseRecurringSlotsResult(slots.Count, slots.Select(s => s.Id.Value).ToList());
    }
}
