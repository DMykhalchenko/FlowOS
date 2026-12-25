// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S3 — the asked teacher accepts: the class (or every following class of the series) changes leader NOW, in the same unit of work as the acceptance,
// so the request is Accepted iff the leader changed. The actor comes from the session, never from a request field.
public sealed record AcceptSubstitutionCommand(TenantId TenantId, SubstitutionRequestId RequestId, PlatformActorId ActorId);

public sealed class AcceptSubstitutionHandler
{
    private readonly ISubstitutionRequestRepository _requests;
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;
    private readonly TimeProvider _clock;

    public AcceptSubstitutionHandler(
        ISubstitutionRequestRepository requests,
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        IPractitionerAvailabilityRepository availability,
        TimeProvider clock)
    {
        _requests = requests;
        _slots = slots;
        _instructors = instructors;
        _availability = availability;
        _clock = clock;
    }

    // Returns how many classes changed leader.
    public async Task<int> HandleAsync(AcceptSubstitutionCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        var request = await _requests.FindAsync(command.TenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("substitution.not_found");

        var anchor = await _slots.FindAsync(request.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        var newLeader = await _instructors.FindAsync(request.NewLeaderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        // Answered first so a stranger or a late answer is refused before anything is read about the classes.
        request.Accept(command.ActorId, now);

        var affected = await LeaderReplacement.ScopeAsync(_slots, anchor, request.Scope, now, cancellationToken).ConfigureAwait(false);
        // #13506 — the class a series was asked about may have been cancelled since: the rest of the series is still what was asked, so it is skipped, not refused.
        var anchorCancelled = request.Scope == SubstitutionScope.WholeSeries && anchor.Status == ScheduleSlotStatus.Cancelled;
        if (anchorCancelled)
            affected = [.. affected.Where(s => s.Id != anchor.Id)];

        await LeaderReplacement.EnsureAvailableAsync(_slots, _availability, newLeader, affected, cancellationToken).ConfigureAwait(false);

        var changed = LeaderReplacement.Apply(affected, newLeader.Id, now, anchorFirst: !anchorCancelled);

        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return changed.Count;
    }
}
