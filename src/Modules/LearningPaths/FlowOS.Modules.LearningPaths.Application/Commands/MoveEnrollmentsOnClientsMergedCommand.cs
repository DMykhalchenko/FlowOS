// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MoveEnrollmentsOnClientsMergedCommand(TenantId TenantId, Guid SurvivorClientId, Guid RetiredClientId);

public sealed record MoveEnrollmentsOnClientsMergedResult(int Moved, int Withdrawn);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every enrolment of the retired client in a plan of THIS studio
// moves onto the survivor. One person must not be Active in one plan twice (FindActiveAsync answers one row), so when the survivor already has
// an Active enrolment in the same plan the retired one is withdrawn first — the survivor's wins, the other's progress stays as a Withdrawn row.
// Re-runnable: it reads the retired client's enrolments fresh, so a redelivery finds nothing left.
public sealed class MoveEnrollmentsOnClientsMergedHandler
{
    private readonly IEnrollmentRepository _enrollments;
    private readonly TimeProvider _clock;

    public MoveEnrollmentsOnClientsMergedHandler(IEnrollmentRepository enrollments, TimeProvider clock)
    {
        _enrollments = enrollments;
        _clock = clock;
    }

    public async Task<MoveEnrollmentsOnClientsMergedResult> HandleAsync(MoveEnrollmentsOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var owner = PlanOwner.Studio(command.TenantId);
        var rows = await _enrollments.GetBySubjectAsync(owner, EnrollmentSubject.OfClient(command.RetiredClientId), cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return new MoveEnrollmentsOnClientsMergedResult(0, 0);

        var survivor = EnrollmentSubject.OfClient(command.SurvivorClientId);
        var now = _clock.GetUtcNow();
        var withdrawn = 0;
        foreach (var enrollment in rows)
        {
            if (enrollment.Status == EnrollmentStatus.Active
                && await _enrollments.FindActiveAsync(enrollment.LearningPathId, survivor, cancellationToken).ConfigureAwait(false) is not null)
            {
                enrollment.Withdraw(now);
                withdrawn++;
            }

            enrollment.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId, now);
        }

        await _enrollments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MoveEnrollmentsOnClientsMergedResult(rows.Count, withdrawn);
    }
}
