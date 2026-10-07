// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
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
    private readonly IProEntitlementQuery? _pro;

    // `pro` is optional only so existing construction sites keep compiling; DI always supplies it. An
    // online template with no query FAILS CLOSED rather than materialising unentitled occurrences.
    public MaterialiseRecurringSlotsHandler(
        IRecurringScheduleRepository scheduleRepository,
        IScheduleSlotRepository slotRepository,
        IProEntitlementQuery? pro = null)
    {
        _scheduleRepository = scheduleRepository;
        _slotRepository = slotRepository;
        _pro = pro;
    }

    public async Task<MaterialiseRecurringSlotsResult> HandleAsync(
        MaterialiseRecurringSlotsCommand command,
        CancellationToken cancellationToken)
    {
        var schedule = await _scheduleRepository
            .FindAsync(command.ScheduleId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.recurring_schedule_not_found");

        // #6978 / DEC-163 rule 5/6 — Pro lapsed means stop NEW online classes: a template cannot silently
        // become in-person without a hall, so it materialises nothing until Pro returns. Existing
        // occurrences are untouched. The subject is the template's owner, never the caller (DEC-094).
        if (schedule.Format == ClassFormat.Online)
            await EnsureOwnerIsProAsync(schedule.Owner, cancellationToken).ConfigureAwait(false);

        // An unknown zone id must not fall back to UTC: that is precisely the mislabelling #3058 exists to
        // end, and it would land silently on every occurrence of the series.
        var zone = TimeZoneInfo.FindSystemTimeZoneById(command.TimeZoneId);

        var slots = schedule.MaterialiseSlots(command.From, command.To, zone);

        // #3352 — the same availability check the ad-hoc create paths enforce: a template materialises many
        // occurrences at once, and nothing else on this path ever queried for a hall/instructor already
        // committed elsewhere at that time.
        // #6978 — an online occurrence has no hall to double-book; only a named instructor can collide.
        foreach (var slot in slots.Where(s => s.Format == ClassFormat.InPerson || s.InstructorId is not null))
            await SlotAvailabilityGuard.EnsureAvailableAsync(
                _slotRepository, command.TenantId, slot.TimeRange.StartUtc, slot.TimeRange.EndUtc, slot.HallId,
                slot.InstructorId, excludeSlotId: null, cancellationToken).ConfigureAwait(false);

        foreach (var slot in slots)
            await _slotRepository.AddAsync(slot, cancellationToken).ConfigureAwait(false);

        await _slotRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MaterialiseRecurringSlotsResult(slots.Count, slots.Select(s => s.Id.Value).ToList());
    }

    private async Task EnsureOwnerIsProAsync(SlotOwner owner, CancellationToken cancellationToken)
    {
        var pro = _pro ?? throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);

        var entitled = owner.Kind == SlotOwnerKind.Studio
            ? await pro.IsProAsync(new TenantId(owner.Id), cancellationToken).ConfigureAwait(false)
            : await pro.IsProAsync(new PlatformActorId(owner.Id), cancellationToken).ConfigureAwait(false);

        if (!entitled)
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
    }
}
