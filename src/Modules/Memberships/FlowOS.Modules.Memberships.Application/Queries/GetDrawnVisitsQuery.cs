// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Memberships.Application.Queries;

// DEC-459 — which of these attendances had a visit drawn, from a studio's membership or a teacher's abonement.
public sealed record GetDrawnVisitsQuery(TenantId? TenantId, IReadOnlyCollection<Guid> AttendanceIds);

public sealed class GetDrawnVisitsQueryHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly ITeacherMembershipRepository _teacherMemberships;

    public GetDrawnVisitsQueryHandler(IMembershipRepository memberships, ITeacherMembershipRepository teacherMemberships)
    {
        _memberships = memberships;
        _teacherMemberships = teacherMemberships;
    }

    public async Task<IReadOnlySet<Guid>> HandleAsync(GetDrawnVisitsQuery query, CancellationToken cancellationToken)
    {
        var drawn = new HashSet<Guid>();
        if (query.AttendanceIds.Count == 0)
            return drawn;

        if (query.TenantId is { } studio)
            drawn.UnionWith(await _memberships.GetDrawnAttendanceIdsAsync(studio, query.AttendanceIds, cancellationToken).ConfigureAwait(false));

        drawn.UnionWith(await _teacherMemberships.GetDrawnAttendanceIdsAsync(query.AttendanceIds, cancellationToken).ConfigureAwait(false));
        return drawn;
    }
}
