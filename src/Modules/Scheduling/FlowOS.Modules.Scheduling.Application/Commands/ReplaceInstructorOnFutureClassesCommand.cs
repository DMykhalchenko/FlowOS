// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-258 D23-L4/K5 — «Замінити на N заняттях»: every class the leaving instructor has not finished leading goes to another INSTRUCTOR in one unit of work, so
// the archive that follows finds none. A teacher is asked, not assigned (DEC-255 D21-S3). All or nothing: the new leader being busy at one class refuses them all.
public sealed record ReplaceInstructorOnFutureClassesCommand(TenantId TenantId, StudioInstructorId FromInstructorId, StudioInstructorId ToInstructorId);

public sealed class ReplaceInstructorOnFutureClassesHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;
    private readonly TimeProvider _clock;

    public ReplaceInstructorOnFutureClassesHandler(
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        IPractitionerAvailabilityRepository availability,
        TimeProvider clock)
    {
        _slots = slots;
        _instructors = instructors;
        _availability = availability;
        _clock = clock;
    }

    // Returns how many classes changed leader.
    public async Task<int> HandleAsync(ReplaceInstructorOnFutureClassesCommand command, CancellationToken cancellationToken)
    {
        if (command.FromInstructorId == command.ToInstructorId)
            throw new InvalidOperationException("scheduling.instructor_replacement_same_person");

        var now = _clock.GetUtcNow();

        _ = await _instructors.FindAsync(command.FromInstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        var newLeader = await _instructors.FindAsync(command.ToInstructorId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        if (newLeader.LinkedActorId is not null)
            throw new InvalidOperationException("substitution.teacher_must_be_asked");

        if (newLeader.IsArchived)
            throw new InvalidOperationException("scheduling.instructor_archived");

        var affected = await _slots.GetFutureForInstructorAsync(command.TenantId, command.FromInstructorId, now, cancellationToken).ConfigureAwait(false);
        if (affected.Count == 0)
            return 0;

        await LeaderReplacement.EnsureAvailableAsync(_slots, _availability, newLeader, affected, cancellationToken).ConfigureAwait(false);

        foreach (var slot in affected)
            slot.ReplaceLeader(newLeader.Id, now);

        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return affected.Count;
    }
}
