// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

/// <summary>#7392 (D20-T9) — the plan steps ONE attended class closed for the person: what «Зараховано» shows as «крок 4 з 8».</summary>
public sealed record GetClassStepCreditQuery(PlatformActorId Actor, IReadOnlyCollection<EnrollmentSubject> Subjects, Guid OccurrenceId);

public sealed record ClassStepCreditDto(string PlanTitle, int Done, int Total);

public sealed class GetClassStepCreditQueryHandler
{
    private readonly IEnrollmentRepository _enrollments;
    private readonly ILearningPathRepository _paths;

    public GetClassStepCreditQueryHandler(IEnrollmentRepository enrollments, ILearningPathRepository paths)
    {
        _enrollments = enrollments;
        _paths = paths;
    }

    public async Task<IReadOnlyList<ClassStepCreditDto>> HandleAsync(GetClassStepCreditQuery query, CancellationToken cancellationToken)
    {
        var credits = new List<ClassStepCreditDto>();
        foreach (var enrollment in await _enrollments.GetForSubjectsAsync(query.Subjects, cancellationToken).ConfigureAwait(false))
        {
            if (!enrollment.Progress.Any(p => p.CompletedByOccurrenceId == query.OccurrenceId))
                continue;

            var path = await _paths.FindAsync(enrollment.LearningPathId, enrollment.PlanOwner, cancellationToken).ConfigureAwait(false);
            if (path is null)
                continue;

            credits.Add(new ClassStepCreditDto(path.Title, enrollment.Progress.Count(p => p.IsComplete), enrollment.Progress.Count));
        }

        return credits;
    }
}
