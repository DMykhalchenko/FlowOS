// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S1/S3 — the host (or the leader who cannot come) asks a TEACHER to take the class, or the rest of its series. Nothing changes about the class until she
// accepts. The deadline defaults to the class start and may be shorter, never later.
public sealed record RequestSubstitutionCommand(
    TenantId TenantId,
    ScheduleSlotId SlotId,
    StudioInstructorId NewLeaderId,
    SubstitutionScope Scope,
    PlatformActorId RequestedByActorId,
    DateTimeOffset? ResponseDeadlineUtc = null);

public sealed class RequestSubstitutionHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;
    private readonly ISubstitutionRequestRepository _requests;
    private readonly TimeProvider _clock;

    public RequestSubstitutionHandler(
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        IPractitionerAvailabilityRepository availability,
        ISubstitutionRequestRepository requests,
        TimeProvider clock)
    {
        _slots = slots;
        _instructors = instructors;
        _availability = availability;
        _requests = requests;
        _clock = clock;
    }

    public async Task<SubstitutionRequestId> HandleAsync(RequestSubstitutionCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        var slot = await _slots.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        var newLeader = await _instructors.FindAsync(command.NewLeaderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        // An instructor without an account has no one to ask: the host assigns her (ReplaceLeaderCommand).
        if (newLeader.LinkedActorId is not { } askedActor)
            throw new InvalidOperationException("substitution.instructor_is_assigned_directly");

        if (slot.TimeRange is not { } range)
            throw new InvalidOperationException("schedule.slot_has_no_time");

        if (await _requests.FindPendingForSlotAsync(command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException("substitution.already_pending");

        // Asked at the door with the same rules Accept will apply, so a request that could never be honoured (the teacher is busy, the class has no leader to replace) is
        // refused now and not left Pending for the teacher to discover — the promise SlotHostingRequest makes too.
        if (slot.InstructorId is null)
            throw new InvalidOperationException("schedule.no_leader_to_replace");

        if (slot.InstructorId == newLeader.Id)
            throw new InvalidOperationException("schedule.leader_unchanged");

        var affected = await LeaderReplacement.ScopeAsync(_slots, slot, command.Scope, now, cancellationToken).ConfigureAwait(false);
        await LeaderReplacement.EnsureAvailableAsync(_slots, _availability, newLeader, affected, cancellationToken).ConfigureAwait(false);

        var request = SubstitutionRequest.Request(
            command.TenantId,
            slot.Id,
            command.Scope,
            command.Scope == SubstitutionScope.WholeSeries ? slot.RecurrenceGroupId : null,
            newLeader.Id,
            askedActor,
            command.RequestedByActorId,
            range.StartUtc,
            command.ResponseDeadlineUtc,
            now);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The availability check above takes the hall's window lock, which opens a transaction on the shared context that only the SLOT repository's save commits. Saving the request
        // alone leaves that transaction open, and it rolls back with the scope: the request would be written and then gone (found live on #7432, the host's «Запросити»).
        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }
}
