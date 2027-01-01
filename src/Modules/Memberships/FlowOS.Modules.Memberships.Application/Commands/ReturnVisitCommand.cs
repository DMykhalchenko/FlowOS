// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #14053 — «came» was taken off a closed class. A null tenant is a class with no studio: only a teacher package can have given that visit.
public sealed record ReturnVisitCommand(TenantId? TenantId, Guid AttendanceId);

public sealed class ReturnVisitHandler
{
    private readonly IMembershipRepository _studio;
    private readonly ITeacherMembershipRepository _teacher;
    private readonly TimeProvider _time;

    public ReturnVisitHandler(IMembershipRepository studio, ITeacherMembershipRepository teacher, TimeProvider time)
    {
        _studio = studio;
        _teacher = teacher;
        _time = time;
    }

    /// <summary>True when a visit went back; false when none was drawn for this attendance, or it is back already.</summary>
    public Task<bool> HandleAsync(ReturnVisitCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            if (command.TenantId is { } tenantId
                && await _studio.FindByConsumedAttendanceAsync(command.AttendanceId, tenantId, cancellationToken).ConfigureAwait(false) is { } membership)
            {
                membership.ReturnVisit(command.AttendanceId, _time.GetUtcNow());
                await _studio.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }

            if (await _teacher.FindByRedeemedAttendanceAsync(command.AttendanceId, cancellationToken).ConfigureAwait(false) is not { } package)
                return false;

            package.ReturnVisit(command.AttendanceId, _time.GetUtcNow());
            await _teacher.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}
