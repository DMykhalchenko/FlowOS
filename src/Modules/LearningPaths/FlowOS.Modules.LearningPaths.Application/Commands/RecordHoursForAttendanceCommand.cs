// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

/// <summary>
/// D20-L2 (#7396, DEC-246): a class of <paramref name="Disciplines"/> lasting <paramref name="Minutes"/> was attended — every active Hours plan of the person that
/// has a step bound to one of those disciplines adds the class's minutes. «The classes of a plan» are the ones its steps name by discipline, the same match that
/// closes a step, but counted whether or not a step is still waiting for that discipline. The subjects are everything the person is
/// to the plans (their platform actor, a CRM client in each studio that knows them). A redelivery adds nothing: the occurrence is the key (Enrollment.RecordHours).
/// </summary>
public sealed record RecordHoursForAttendanceCommand(
    PlatformActorId Actor, IReadOnlyCollection<EnrollmentSubject> Subjects, IReadOnlyCollection<string> Disciplines, Guid OccurrenceId, int Minutes);

public sealed class RecordHoursForAttendanceHandler
{
    private readonly IEnrollmentRepository _enrollments;
    private readonly ILearningPathRepository _paths;
    private readonly RecordEnrollmentHoursHandler _record;

    public RecordHoursForAttendanceHandler(IEnrollmentRepository enrollments, ILearningPathRepository paths, RecordEnrollmentHoursHandler record)
    {
        _enrollments = enrollments;
        _paths = paths;
        _record = record;
    }

    /// <returns>How many enrolments gained the minutes (a plan that already held this class, or does not count hours, is not counted).</returns>
    public async Task<int> HandleAsync(RecordHoursForAttendanceCommand command, CancellationToken cancellationToken)
    {
        if (command.Minutes is <= 0 or > Enrollment.MaxMinutesPerClass || command.Disciplines.Count == 0)
            return 0;

        var recorded = 0;
        foreach (var enrollment in await _enrollments.GetForSubjectsAsync(command.Subjects, cancellationToken).ConfigureAwait(false))
        {
            if (enrollment.Form != PathForm.Hours || enrollment.Status == EnrollmentStatus.Withdrawn
                || enrollment.Hours.Any(h => h.OccurrenceId == command.OccurrenceId))
                continue;

            var path = await _paths.FindAsync(enrollment.LearningPathId, enrollment.PlanOwner, cancellationToken).ConfigureAwait(false);
            if (path is null || !path.Steps.Any(s => s.DisciplineKey is { } key
                    && command.Disciplines.Contains(key, StringComparer.OrdinalIgnoreCase)))
                continue;

            await _record.HandleAsync(
                new RecordEnrollmentHoursCommand(enrollment.PlanOwner, enrollment.Id, command.OccurrenceId, command.Minutes), cancellationToken)
                .ConfigureAwait(false);
            recorded++;
        }

        return recorded;
    }
}
