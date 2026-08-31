// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record DeleteStudioInstructorCommand(TenantId TenantId, StudioInstructorId InstructorId);

// #4750 — the scoped exception to DEC #3335's no-delete stance: removes an unlinked placeholder
// row, refusing when it is linked (the aggregate's own invariant, StudioInstructor.MarkDeleted) or
// still referenced by a ScheduleSlot/RecurringSchedule (a cross-aggregate check no domain method can
// make, since Scheduling.Domain has no query surface — see AGENTS.md's Domain/Application split).
public sealed class DeleteStudioInstructorHandler
{
    private readonly IStudioInstructorRepository _repository;
    private readonly IScheduleSlotRepository _slotRepository;
    private readonly IRecurringScheduleRepository _recurringRepository;

    public DeleteStudioInstructorHandler(
        IStudioInstructorRepository repository,
        IScheduleSlotRepository slotRepository,
        IRecurringScheduleRepository recurringRepository)
    {
        _repository = repository;
        _slotRepository = slotRepository;
        _recurringRepository = recurringRepository;
    }

    // Check-then-act, not transactionally guarded: a concurrent LinkActor or slot/series assignment
    // between these reads and SaveChangesAsync below is a genuine, unclosed race (StudioInstructorId
    // carries no DB-level FK from ScheduleSlot/RecurringSchedule, and StudioInstructor has no
    // concurrency token). Same shape and same accepted risk as CreateStudioInstructorHandler's
    // duplicate-name check above — a narrow, low-traffic cleanup path, not the booking hot path — so
    // this mirrors that precedent rather than introducing new transactional machinery this module
    // doesn't otherwise use. Revisit if this command ever moves off the roster's admin-ish surface.
    public async Task HandleAsync(DeleteStudioInstructorCommand command, CancellationToken cancellationToken)
    {
        var instructor = await _repository.FindAsync(command.InstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        var referenced =
            await _slotRepository.ExistsForInstructorAsync(command.TenantId, command.InstructorId, cancellationToken).ConfigureAwait(false) ||
            await _recurringRepository.ExistsForInstructorAsync(command.TenantId, command.InstructorId, cancellationToken).ConfigureAwait(false);
        if (referenced)
            throw new InvalidOperationException("scheduling.instructor_delete_referenced");

        instructor.MarkDeleted();

        await _repository.RemoveAsync(instructor, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
