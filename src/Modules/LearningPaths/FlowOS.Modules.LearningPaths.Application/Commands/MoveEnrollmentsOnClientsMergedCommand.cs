// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MoveEnrollmentsOnClientsMergedCommand(TenantId TenantId, Guid SurvivorClientId, Guid RetiredClientId);

public sealed record MoveEnrollmentsOnClientsMergedResult(int Moved, int Skipped);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every enrolment of the retired client in a plan of THIS studio
// moves onto the survivor. One person must not be Active in one plan twice (FindActiveAsync answers one row), so when the survivor already has
// an Active enrolment in the same plan the retired one is SKIPPED and keeps the retired id — the survivor's wins, the same trade the account-merge
// step makes. It is deliberately not withdrawn: Withdraw raises EnrollmentWithdrawn, which reverses the points of that enrolment, and whether the
// merged person loses them is a product choice nobody has made (to settle with the owner together with the gamification step).
// Re-runnable: it reads the retired client's enrolments fresh; a skipped one is read again and skipped again.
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
        var skipped = 0;
        foreach (var enrollment in rows)
        {
            if (enrollment.Status == EnrollmentStatus.Active
                && await _enrollments.FindActiveAsync(enrollment.LearningPathId, survivor, cancellationToken).ConfigureAwait(false) is not null)
            {
                skipped++;
                continue;
            }

            enrollment.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId, now);
        }

        if (skipped < rows.Count)
            await _enrollments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MoveEnrollmentsOnClientsMergedResult(rows.Count - skipped, skipped);
    }
}
