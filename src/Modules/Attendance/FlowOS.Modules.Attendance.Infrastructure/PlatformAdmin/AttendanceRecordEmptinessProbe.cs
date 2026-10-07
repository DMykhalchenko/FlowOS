// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.PlatformAdmin;

/// <summary>
/// #6064 — closes the exclusion left by <c>AttendanceOccurrenceEmptinessProbe</c>:
/// <c>attendance_records.client_id</c> is a module-local CRM client id, not an actor id
/// (docs/ui/pages/platform/users/spec.md → "client-scoped modules go through CRM"). Resolves the actor's
/// linked CRM client ids first. An actor with no linked client has no client id an attendance record could
/// be filed under, so the answer is <see cref="ProbeAnswer.Zero"/> — answering Unknown here made «Порожній»
/// unreachable for every account (#7046): an actor with a client is NonZero via <c>CRM.Client</c>, one without
/// was Unknown here.
/// </summary>
public sealed class AttendanceRecordEmptinessProbe : IEmptinessProbe
{
    private readonly AttendanceDbContext _db;
    private readonly ICrmLinkedClientIdsResolver _linkedClientIds;

    public AttendanceRecordEmptinessProbe(AttendanceDbContext db, ICrmLinkedClientIdsResolver linkedClientIds)
    {
        _db = db;
        _linkedClientIds = linkedClientIds;
    }

    public string SourceName => "Attendance.AttendanceRecord";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var linkedClientIds = await _linkedClientIds.ResolveAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (linkedClientIds.Count == 0)
            return ProbeAnswer.Zero;

        // VO-to-VO Contains (not clientIds.Contains(r.ClientId.Value)) — the same shape
        // EnrollmentRepository.GetByClientIdsAsync uses: a member access on the mapped value object inside
        // the predicate does not translate to SQL here, while comparing the wrapper type itself does.
        var clientIds = linkedClientIds.Select(id => new ClientId(id)).ToList();
        var any = await _db.AttendanceRecords
            .AnyAsync(r => clientIds.Contains(r.ClientId), cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
