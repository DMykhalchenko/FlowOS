// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7905 / DEC-362 B-6 — a studio opens a slot of its own by `TenantId`; a PRACTITIONER opens their own (a draft with no studio, or one placed in a leased
// hall) by naming themselves in `RequestingActorId` with no `TenantId`. The owner path answers «no such slot» and «not yours» the same way.
// `CopiedFrom` (#13365): a draft made as a copy is opened with the class it was copied from; see TeacherOwnDisciplineGuard.
public sealed record OpenSlotForBookingCommand(TenantId? TenantId, ScheduleSlotId SlotId, PlatformActorId? RequestingActorId = null, ScheduleSlotId? CopiedFrom = null);

public sealed class OpenSlotForBookingHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository? _halls;
    private readonly IDisciplineTaxonomyReader? _taxonomy;
    private readonly IPlanQuotaQuery? _quota;
    private readonly IScheduleTimeZone? _zone;
    private readonly IHallRentalClosure? _closure;
    private readonly IConfidentialClassDefaults? _confidentialDefaults;
    private readonly ILeasedHostGrantRepository? _leases;
    private readonly ITeacherOwnDisciplinesReader? _ownDisciplines;
    private readonly IStudioInstructorRepository? _roster;
    private readonly IReleaseFlagGate? _flags;

    // `halls`, `taxonomy`, `quota` and `zone` are optional so a caller that only ever opens slots created whole (the seed
    // scenarios, which never pass through a draft) needs nothing more; the container supplies them. For a slot
    // born as a draft each one FAILS CLOSED when missing — a draft must not skip a gate because the handler was
    // built without it.
    public OpenSlotForBookingHandler(
        IScheduleSlotRepository repository,
        IHallRepository? halls = null,
        IDisciplineTaxonomyReader? taxonomy = null,
        IPlanQuotaQuery? quota = null,
        IScheduleTimeZone? zone = null,
        IHallRentalClosure? closure = null,
        IConfidentialClassDefaults? confidentialDefaults = null,
        ILeasedHostGrantRepository? leases = null,
        ITeacherOwnDisciplinesReader? ownDisciplines = null,
        IStudioInstructorRepository? roster = null,
        IReleaseFlagGate? flags = null)
    {
        _ownDisciplines = ownDisciplines;
        _roster = roster;
        _flags = flags;
        _leases = leases;
        _confidentialDefaults = confidentialDefaults;
        _closure = closure;
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
        _quota = quota;
        _zone = zone;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        OpenSlotForBookingCommand command,
        CancellationToken cancellationToken)
    {
        var slot = await FindAsync(command, cancellationToken).ConfigureAwait(false);

        // #12066 — an open class is already open: answered before anything below takes a hall or stamps it confidential, so a repeated open changes nothing.
        if (slot.Status is ScheduleSlotStatus.BookingOpen)
            return ScheduleSlotDto.From(slot);

        // #11695 — a draft that planned a rented hall takes it now, so every check below is made for that hall. Nothing is saved unless the class opens.
        if (slot.CreationPending && slot.PlannedLeasedHall is { } planned)
            await TakePlannedHallAsync(slot, planned, cancellationToken).ConfigureAwait(false);

        var venue = slot.TenantId;

        // #7860 — a slot born as a draft skipped the checks CreateScheduleSlotHandler makes before it creates a slot
        // (they live in that handler, not in the aggregate), so they run here, in the same order and with the same
        // keys. A slot created whole passed them at Create.
        if (slot.CreationPending)
            await EnsureDraftMayOpenAsync(slot, venue, command.CopiedFrom, cancellationToken).ConfigureAwait(false);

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
            var hall = await halls.FindAsync(hallId, venue ?? throw new InvalidOperationException("schedule.hall_not_found"), cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
            hallName = hall.Name;
        }

        // D52-X10b — a draft was born without the stamp (no taxonomy in the draft path), and it is booked from this moment.
        await ConfidentialDefaultStamp.ApplyAsync(slot, _confidentialDefaults, cancellationToken).ConfigureAwait(false);
        slot.OpenBooking(hallCapacity: hallCapacity, location: hallName);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }

    // Fail closed, like the checks of a draft below: without the hall and lease readers a planned hall cannot be judged, so the class does not open.
    private async Task TakePlannedHallAsync(Domain.Entities.ScheduleSlot slot, PlannedLeasedHall planned, CancellationToken cancellationToken)
    {
        if (_halls is null || _leases is null)
            throw new InvalidOperationException("schedule.no_lease_for_hall");

        var range = slot.TimeRange ?? throw new InvalidOperationException("schedule.slot_invalid_time_range");
        await LeasedHallCoverage
            .EnsureAsync(_halls, _leases, new PlatformActorId(slot.Owner.Id), planned, range.StartUtc, range.EndUtc, cancellationToken)
            .ConfigureAwait(false);
        slot.PlaceInLeasedHall(planned.Studio, planned.Hall);
    }

    // The studio opens its own slot by its tenant (the slot's venue is then the tenant, as it always was); a practitioner opens their own by the
    // actor, whatever the venue. Either way a stranger and a missing slot are the same answer.
    private async Task<Domain.Entities.ScheduleSlot> FindAsync(OpenSlotForBookingCommand command, CancellationToken cancellationToken)
    {
        if (command.TenantId is { } tenantId)
            return await _repository.FindAsync(command.SlotId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.slot_not_found");

        var slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null
            || command.RequestingActorId is not { } actorId
            || slot.Owner.Kind != SlotOwnerKind.Practitioner
            || slot.Owner.Id != actorId.Value)
            throw new InvalidOperationException("schedule.slot_not_found");

        return slot;
    }

    // The online-class quota is the FIRST check and is asked of the slot's OWNER — the studio for a studio's class, the person for a practitioner's
    // (DEC-094 rules 3/7, DEC-222): a subject without Pro may hold a few online classes a week, counted for the week of the start, this very draft
    // left out of the count because it is already in it. No quota query wired fails closed, as it does at create. Then the discipline must be in the
    // declared taxonomy (#2093), then the hall or instructor must be free of another overlapping non-cancelled class (#3352), with this very slot
    // excluded so it never conflicts with itself. An online class has no hall: only a named instructor can still double-book, and with none there is
    // nothing to compare, exactly as at create. A draft with no time or no discipline is left to the aggregate, which refuses it with the keys Create uses.
    private async Task EnsureDraftMayOpenAsync(
        Domain.Entities.ScheduleSlot slot, TenantId? tenantId, ScheduleSlotId? copiedFrom, CancellationToken cancellationToken)
    {
        if (slot.Format.HasOnlinePart() && slot.TimeRange is { } onlineRange)
        {
            await OnlineClassQuota
                .EnsureWithinAsync(
                    _quota, _repository, _zone?.Zone ?? TimeZoneInfo.Utc,
                    slot.Owner.Kind == SlotOwnerKind.Studio ? new TenantId(slot.Owner.Id) : null,
                    slot.Owner.Kind == SlotOwnerKind.Practitioner ? new PlatformActorId(slot.Owner.Id) : null,
                    [onlineRange.StartUtc], cancellationToken, excludeSlotId: slot.Id)
                .ConfigureAwait(false);
        }
        else if (slot.Format.HasOnlinePart() && _quota is null)
        {
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
        }

        if (!string.IsNullOrWhiteSpace(slot.Discipline))
        {
            var taxonomy = _taxonomy ?? throw new InvalidOperationException("schedule.discipline_unknown");
            if (!taxonomy.TryGetElement(slot.Discipline, out _))
                throw new InvalidOperationException("schedule.discipline_unknown");
        }

        // D49-D8 (#7669) — a draft is a NEW discipline: each part's, or the class's with none, is one of its leader's own.
        await TeacherOwnDisciplineGuard.EnsureAsync(
            _flags, _ownDisciplines, _roster, slot.Owner, slot.TenantId, slot.EffectiveParts.Select(p => ((string?)p.Discipline, p.LeaderId)), cancellationToken, _repository, copiedFrom ?? slot.CopiedFrom).ConfigureAwait(false);

        // Create resolves the studio's own space for an in-person class named without one (#2534) and compares against
        // THAT hall; a draft opened without a hall is given the same space first, so the capacity and overlap checks
        // below have a hall to use and the class does not open hall-less. A studio with none is the same refusal.
        if (slot.Format.HasPlace() && slot.HallId is null && slot.TenantId is not null && slot.Owner.Kind == SlotOwnerKind.Studio)
        {
            var halls = _halls ?? throw new InvalidOperationException("schedule.studio_has_no_space");
            var spaces = await halls.GetByTenantAsync(slot.TenantId.Value, cancellationToken).ConfigureAwait(false);
            slot.AssignSpace((spaces.Count > 0 ? spaces[0] : throw new InvalidOperationException("schedule.studio_has_no_space")).Id);
        }

        if (slot.TimeRange is not { } range)
            return;

        if (slot.Format == ClassFormat.Online && slot.InstructorId is null)
            return;

        await SlotAvailabilityGuard.EnsureAvailableAsync(
            _repository, tenantId, range.StartUtc, range.EndUtc,
            slot.Format == ClassFormat.Online ? null : slot.HallId, slot.Parts.Count > 0 ? null : slot.InstructorId,
            excludeSlotId: slot.Id, cancellationToken).ConfigureAwait(false);
        if (tenantId is { } partsTenant)
            await SlotPartsResolver.EnsureLeadersFreeAsync(_repository, partsTenant, range.StartUtc, slot.Parts, slot.Id, cancellationToken).ConfigureAwait(false);

        // D16-R6 — opening a studio draft is the moment it takes the hall: a rental confirmed since the draft was written closes the window.
        if (slot.Format != ClassFormat.Online)
            await HallRentalClosureGuard.EnsureOpenAsync(_closure, slot.Owner, tenantId, slot.HallId, range.StartUtc, range.EndUtc, cancellationToken).ConfigureAwait(false);
    }
}
