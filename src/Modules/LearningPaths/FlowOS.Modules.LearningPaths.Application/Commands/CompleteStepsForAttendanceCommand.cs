// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

/// <summary>
/// D20-L3 (#7392): a class of <paramref name="Discipline"/> was attended — every active plan of the person that has a step waiting for that
/// discipline closes its first such step. The subjects are everything the person is to the plans (their platform actor, a CRM client in each
/// studio that knows them); only their own enrolments are read. One class closes at most one step in one plan, and a redelivery closes nothing.
/// <paramref name="SeriesId"/> is the class's recurring series (null for a one-off class): a step bound to a series closes only by it (D52-J4).
/// </summary>
public sealed record CompleteStepsForAttendanceCommand(PlatformActorId Actor, IReadOnlyCollection<EnrollmentSubject> Subjects, string Discipline, Guid OccurrenceId, Guid? SeriesId = null);

public sealed class CompleteStepsForAttendanceHandler
{
    private readonly IEnrollmentRepository _enrollments;
    private readonly ILearningPathRepository _paths;
    private readonly TimeProvider _clock;

    public CompleteStepsForAttendanceHandler(IEnrollmentRepository enrollments, ILearningPathRepository paths, TimeProvider clock)
    {
        _enrollments = enrollments;
        _paths = paths;
        _clock = clock;
    }

    public async Task<int> HandleAsync(CompleteStepsForAttendanceCommand command, CancellationToken cancellationToken)
    {
        var closed = 0;
        foreach (var enrollment in await _enrollments.GetForSubjectsAsync(command.Subjects, cancellationToken).ConfigureAwait(false))
        {
            var path = await _paths.FindAsync(enrollment.LearningPathId, enrollment.PlanOwner, cancellationToken).ConfigureAwait(false);
            if (path is null)
                continue;

            if (enrollment.CompleteStepForAttendance(path.Steps, command.Discipline, command.OccurrenceId, _clock.GetUtcNow(), command.SeriesId) is not null)
                closed++;
        }

        if (closed > 0)
            await _enrollments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return closed;
    }
}
