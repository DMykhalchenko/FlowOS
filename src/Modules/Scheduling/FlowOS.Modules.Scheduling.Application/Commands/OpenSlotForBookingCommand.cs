// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record OpenSlotForBookingCommand(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class OpenSlotForBookingHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository? _halls;
    private readonly IDisciplineTaxonomyReader? _taxonomy;
    private readonly IProEntitlementQuery? _pro;

    // `halls`, `taxonomy` and `pro` are optional so a caller that only ever opens slots created whole (the seed
    // scenarios, which never pass through a draft) needs nothing more; the container supplies all three. For a slot
    // born as a draft each one FAILS CLOSED when missing — a draft must not skip a gate because the handler was
    // built without it.
    public OpenSlotForBookingHandler(
        IScheduleSlotRepository repository,
        IHallRepository? halls = null,
        IDisciplineTaxonomyReader? taxonomy = null,
        IProEntitlementQuery? pro = null)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
        _pro = pro;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        OpenSlotForBookingCommand command,
        CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        // #7860 — a slot born as a draft skipped the checks CreateScheduleSlotHandler makes before it creates a slot
        // (they live in that handler, not in the aggregate), so they run here, in the same order and with the same
        // keys. A slot created whole passed them at Create.
        if (slot.CreationPending)
            await EnsureDraftMayOpenAsync(slot, command.TenantId, cancellationToken).ConfigureAwait(false);

        // #7306 — a slot born as a draft has not had its hall checked (capacity against the hall, the hall's name for
        // ScheduleCreated); the caller has it, so the aggregate gets it. A slot created whole passed that at Create.
        int? hallCapacity = null;
        string? hallName = null;
        if (slot.CreationPending && slot.HallId is { } hallId)
        {
            // Fail closed: Create throws hall_not_found for a hall that is not the tenant's, and a draft that skipped
            // the hall check would open over a capacity nobody compared. A handler built without the hall repository
            // can only open slots that were created whole.
            var halls = _halls ?? throw new InvalidOperationException("schedule.hall_not_found");
            var hall = await halls.FindAsync(hallId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
            hallName = hall.Name;
        }

        slot.OpenBooking(hallCapacity: hallCapacity, location: hallName);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }

    // The Pro gate on an online class is the FIRST check and is asked of the slot's OWNER — the studio, since this
    // command is tenant-scoped and a studio's online class is the studio's (DEC-094 rules 3/7, DEC-163); no
    // entitlement query wired fails closed, as it does at create. Then the discipline must be in the declared
    // taxonomy (#2093), then the hall or instructor must be free of another overlapping non-cancelled class (#3352),
    // with this very slot excluded so it never conflicts with itself. An online class has no hall: only a named
    // instructor can still double-book, and with none there is nothing to compare, exactly as at create.
    // A draft with no time or no discipline is left to the aggregate, which refuses it with the keys Create uses.
    private async Task EnsureDraftMayOpenAsync(
        Domain.Entities.ScheduleSlot slot, TenantId tenantId, CancellationToken cancellationToken)
    {
        if (slot.Format == ClassFormat.Online)
        {
            var pro = _pro ?? throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
            if (!await pro.IsProAsync(tenantId, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
        }

        if (!string.IsNullOrWhiteSpace(slot.Discipline))
        {
            var taxonomy = _taxonomy ?? throw new InvalidOperationException("schedule.discipline_unknown");
            if (!taxonomy.TryGetElement(slot.Discipline, out _))
                throw new InvalidOperationException("schedule.discipline_unknown");
        }

        // Create resolves the studio's own space for an in-person class named without one (#2534) and compares against
        // THAT hall; a draft opened without a hall is given the same space first, so the capacity and overlap checks
        // below have a hall to use and the class does not open hall-less. A studio with none is the same refusal.
        if (slot.Format == ClassFormat.InPerson && slot.HallId is null && slot.TenantId is not null)
        {
            var halls = _halls ?? throw new InvalidOperationException("schedule.studio_has_no_space");
            var spaces = await halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
            slot.AssignSpace((spaces.Count > 0 ? spaces[0] : throw new InvalidOperationException("schedule.studio_has_no_space")).Id);
        }

        if (slot.TimeRange is not { } range)
            return;

        if (slot.Format == ClassFormat.Online && slot.InstructorId is null)
            return;

        await SlotAvailabilityGuard.EnsureAvailableAsync(
            _repository, tenantId, range.StartUtc, range.EndUtc,
            slot.Format == ClassFormat.Online ? null : slot.HallId, slot.InstructorId,
            excludeSlotId: slot.Id, cancellationToken).ConfigureAwait(false);
    }
}
