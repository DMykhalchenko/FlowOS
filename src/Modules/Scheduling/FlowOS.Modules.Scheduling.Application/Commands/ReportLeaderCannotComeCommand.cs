// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S1 (#10431, boards EventTeacher / EventTeacherFind) — the leader of a class tells the space she cannot come. The caller is a person; she is a leader of the
// class when her linked instructor of this studio leads it. The slot refuses a started or cancelled class and a person who does not lead it.
public sealed record ReportLeaderCannotComeCommand(TenantId TenantId, ScheduleSlotId SlotId, PlatformActorId ActorId);

public sealed class ReportLeaderCannotComeHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly TimeProvider _clock;

    public ReportLeaderCannotComeHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors, TimeProvider clock)
    {
        _slots = slots;
        _instructors = instructors;
        _clock = clock;
    }

    public async Task HandleAsync(ReportLeaderCannotComeCommand command, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        var mine = await _instructors.GetByLinkedActorIdsAsync([command.ActorId], cancellationToken).ConfigureAwait(false);
        var me = mine.FirstOrDefault(i => i.TenantId == command.TenantId)
            ?? throw new InvalidOperationException("schedule.not_the_leader");

        slot.ReportLeaderCannotCome(me.Id, _clock.GetUtcNow());

        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
