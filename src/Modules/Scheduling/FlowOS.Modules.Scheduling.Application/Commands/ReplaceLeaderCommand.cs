// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S3 — the host assigns an INSTRUCTOR (a roster entry with no platform account) at once. A teacher, who has an account and a say, is asked instead
// (RequestSubstitutionCommand): handing her a class she never agreed to would be the very thing the request exists to prevent. The one teacher who is NOT asked is the
// host who puts THEMSELVES in (#12607): the person acting is the person agreeing, and a request to oneself is refused by SubstitutionRequest.
public sealed record ReplaceLeaderCommand(TenantId TenantId, ScheduleSlotId SlotId, StudioInstructorId NewLeaderId, SubstitutionScope Scope, PlatformActorId? ByActorId = null);

public sealed class ReplaceLeaderHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;
    private readonly ISubstitutionRequestRepository _requests;
    private readonly TimeProvider _clock;

    public ReplaceLeaderHandler(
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

    // Returns how many classes changed leader.
    public async Task<int> HandleAsync(ReplaceLeaderCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        var anchor = await _slots.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        var newLeader = await _instructors.FindAsync(command.NewLeaderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        if (newLeader.LinkedActorId is { } linked && linked != command.ByActorId)
            throw new InvalidOperationException("substitution.teacher_must_be_asked");

        var affected = await LeaderReplacement.ScopeAsync(_slots, anchor, command.Scope, now, cancellationToken).ConfigureAwait(false);
        await LeaderReplacement.EnsureAvailableAsync(_slots, _availability, newLeader, affected, cancellationToken).ConfigureAwait(false);

        // A teacher still being asked about this class is no longer needed once the host has put someone in.
        if (await _requests.FindPendingForSlotAsync(command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false) is { } pending)
            pending.Cancel(pending.RequestedByActorId, now);

        var changed = LeaderReplacement.Apply(affected, newLeader.Id, now);

        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return changed.Count;
    }
}
