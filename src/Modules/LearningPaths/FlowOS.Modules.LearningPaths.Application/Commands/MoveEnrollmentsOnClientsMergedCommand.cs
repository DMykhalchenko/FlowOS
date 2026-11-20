// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MoveEnrollmentsOnClientsMergedCommand(TenantId TenantId, Guid SurvivorClientId, Guid RetiredClientId);

public sealed record MoveEnrollmentsOnClientsMergedResult(int Moved, int Closed);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every enrolment of the retired client in a plan of THIS studio
// moves onto the survivor. One person must not be Active in one plan twice (FindActiveAsync answers one row), so when the survivor already has an Active
// enrolment in the same plan the retired one is CLOSED (withdrawn) and stays on the retired client — the owner's rule of 20.11: the survivor's enrolment stays, the
// duplicate is closed, and what it earned is kept (the gamification step moves the points to the survivor FIRST).
//
// The order is load-bearing, twice. Withdraw raises EnrollmentWithdrawn, whose consumer gives back the points of the enrolment under the subject the event NAMES:
// (1) this step runs after MoveGamificationOnClientsMergedHandler, so the points are already the survivor's and nothing is found under the retired client;
// (2) the duplicate is withdrawn while it is still the retired client's and is NOT moved afterwards — moved first, the event would name the survivor and the
// consumer would reverse the points of the enrolment the person keeps.
// Re-runnable: it reads the retired client's enrolments fresh. A closed duplicate is no longer Active, so a redelivery does not close it twice — it moves it to the
// survivor as history, which is safe because the withdrawal event it raised has already named the retired client.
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
        var closed = 0;
        foreach (var enrollment in rows)
        {
            if (enrollment.Status == EnrollmentStatus.Active
                && await _enrollments.FindActiveAsync(enrollment.LearningPathId, survivor, cancellationToken).ConfigureAwait(false) is not null)
            {
                enrollment.Withdraw(now);
                closed++;
                continue;
            }

            enrollment.MoveClientOnMerge(command.RetiredClientId, command.SurvivorClientId, now);
        }

        await _enrollments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MoveEnrollmentsOnClientsMergedResult(rows.Count - closed, closed);
    }
}
