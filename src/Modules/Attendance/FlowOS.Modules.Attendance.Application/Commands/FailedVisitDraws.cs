// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #8656 — the seal is durable before the visits are drawn and nothing retries a draw, so each failed one is recorded on the
// sealed occurrence (VisitDrawFailed → the studio's alert). Saved on its own: the seal must stand even if this does not.
internal static class FailedVisitDraws
{
    public static async Task RecordAsync(
        IActOccurrenceRepository repository,
        ActOccurrence sealedOccurrence,
        TenantId? tenantId,
        IReadOnlyList<FailedVisitDraw> failures,
        CancellationToken cancellationToken)
    {
        if (failures.Count == 0)
            return;

        await ActOccurrenceConflict.RunAsync(async () =>
        {
            var occurrence = await repository.FindAsync(sealedOccurrence.Id, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("act.occurrence_not_found");

            foreach (var failure in failures)
                occurrence.RecordVisitDrawFailed(failure.AttendanceId, failure.MembershipId, failure.ReasonCode, failure.FailedAt, failure.TeachersAbonement);

            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return occurrence;
        }).ConfigureAwait(false);
    }
}
