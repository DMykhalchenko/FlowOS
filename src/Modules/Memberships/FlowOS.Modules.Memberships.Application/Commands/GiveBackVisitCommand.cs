// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-459 — the mark a visit was drawn for was taken off after the close. TenantId is the class's studio, null for a class with none.
public sealed record GiveBackVisitCommand(TenantId? TenantId, Guid AttendanceId);

public sealed class GiveBackVisitHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly ITeacherMembershipRepository _teacherMemberships;
    private readonly TimeProvider _time;

    public GiveBackVisitHandler(IMembershipRepository memberships, ITeacherMembershipRepository teacherMemberships, TimeProvider time)
    {
        _memberships = memberships;
        _teacherMemberships = teacherMemberships;
        _time = time;
    }

    // False when nothing was drawn for the attendance, so a second delivery of the same message changes nothing.
    public Task<bool> HandleAsync(GiveBackVisitCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            if (command.TenantId is { } studio
                && await _memberships.FindByDrawnAttendanceAsync(studio, command.AttendanceId, cancellationToken).ConfigureAwait(false) is { } membership)
            {
                membership.ReturnVisit(command.AttendanceId, _time.GetUtcNow());
                await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }

            if (await _teacherMemberships.FindByDrawnAttendanceAsync(command.AttendanceId, cancellationToken).ConfigureAwait(false) is not { } abonement)
                return false;

            abonement.ReturnVisit(command.AttendanceId, _time.GetUtcNow());
            await _teacherMemberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}
