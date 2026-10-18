// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MoveLearningPathsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

// #6305, DEC-137 §4/§6 — this module's step of the orchestrated account merge, which it needs since
// DEC-146 (item 5 is DEC-154's) gave it person references of its own: the retired actor's teacher plans, the owner snapshot on
// every enrolment into them, and any actor-subject enrolment. Studio plans and client subjects are never
// read here. Idempotent the way MoveBookingSubjectsOnMergeHandler is: the retired actor's rows are read
// fresh on every call, so a redelivered PlatformAccountsMerged finds nothing left and no-ops.
public sealed class MoveLearningPathsOnMergeHandler
{
    // The slug column's width (LearningPathsDbContext) and the "-" + 8 hex a re-slug appends: a re-slug
    // that overflowed the column would fail this step on every redelivery, moving nothing.
    private const int MaxSlugLength = 200;
    private const int ReslugSuffixLength = 9;

    private readonly ILearningPathRepository _paths;
    private readonly IEnrollmentRepository _enrollments;

    public MoveLearningPathsOnMergeHandler(ILearningPathRepository paths, IEnrollmentRepository enrollments)
    {
        _paths = paths;
        _enrollments = enrollments;
    }

    public async Task HandleAsync(MoveLearningPathsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retired = PlatformActorId.From(command.RetiredAccountId);
        var survivor = PlatformActorId.From(command.SurvivorAccountId);
        var now = DateTimeOffset.UtcNow;

        var plans = await _paths.GetAllByOwnerAsync(PlanOwner.Practitioner(retired), cancellationToken).ConfigureAwait(false);
        foreach (var plan in plans)
        {
            // The slug is unique per owner, and both accounts may have authored a plan under the same
            // title. Re-slugging the moved one keeps both plans rather than refusing the whole step.
            var slug = await _paths.SlugExistsAsync(PlanOwner.Practitioner(survivor), plan.Slug, cancellationToken).ConfigureAwait(false)
                ? $"{plan.Slug[..Math.Min(plan.Slug.Length, MaxSlugLength - ReslugSuffixLength)]}-{plan.Id.Value.ToString("N")[..8]}"
                : plan.Slug;
            plan.MoveOwnerOnMerge(retired, survivor, slug, now);
        }

        var enrollments = await _enrollments.GetHeldByActorAsync(retired, cancellationToken).ConfigureAwait(false);
        foreach (var enrollment in enrollments)
        {
            if (await WouldCollideAsync(enrollment, retired, survivor, cancellationToken).ConfigureAwait(false))
                continue;

            enrollment.MoveOnMerge(retired, survivor, now);
        }

        await _paths.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // A second Active enrolment of the survivor in a plan they already follow is the one row a merge must
    // not produce; it is skipped rather than refusing every other row (DEC-137 §6, re-runnable) and keeps
    // the retired id — the same trade Booking makes. (Survivor-in-own-plan is not skipped: Enrollment.
    // MoveOnMerge moves it and withdraws it, so no row is left pointing at the retired owner.)
    private async Task<bool> WouldCollideAsync(
        Enrollment enrollment, PlatformActorId retired, PlatformActorId survivor, CancellationToken cancellationToken)
    {
        var subjectMoves = enrollment.SubjectKind == EnrollmentSubjectKind.PlatformActor && enrollment.SubjectId == retired.Value;
        if (!subjectMoves || enrollment.Status != EnrollmentStatus.Active)
            return false;

        var survivorActive = await _enrollments
            .FindActiveAsync(enrollment.LearningPathId, EnrollmentSubject.OfActor(survivor), cancellationToken)
            .ConfigureAwait(false);
        return survivorActive is not null;
    }
}
