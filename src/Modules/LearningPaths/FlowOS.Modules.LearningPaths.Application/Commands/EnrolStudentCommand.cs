// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record EnrolStudentCommand(PlanOwner Owner, LearningPathId LearningPathId, EnrollmentSubject Subject);

public sealed class EnrolStudentHandler
{
    private readonly ILearningPathRepository _pathRepository;
    private readonly IEnrollmentRepository _enrollmentRepository;
    private readonly IPointsPort _points;

    public EnrolStudentHandler(
        ILearningPathRepository pathRepository,
        IEnrollmentRepository enrollmentRepository,
        IPointsPort points)
    {
        _pathRepository = pathRepository;
        _enrollmentRepository = enrollmentRepository;
        _points = points;
    }

    public async Task<StudentEnrollmentView> HandleAsync(EnrolStudentCommand command, CancellationToken cancellationToken)
    {
        // A plan another owner holds reads as absent, and absent keeps the key it always had. Whether a
        // FOUND plan is enrollable (Published, subject kind, own plan) is the domain's call, in Enrol.
        var path = await _pathRepository.FindAsync(command.LearningPathId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.path_not_published");

        // Enrol runs BEFORE the duplicate lookup so an unpublished plan reports path_not_published even to
        // a client who already holds an enrolment in it — the order this handler had before DEC-146.
        var enrollment = Enrollment.Enrol(path, command.Subject, DateTimeOffset.UtcNow);
        var existing = await _enrollmentRepository
            .FindActiveAsync(command.LearningPathId, command.Subject, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("enrollment.already_enrolled");

        await _enrollmentRepository.AddAsync(enrollment, cancellationToken).ConfigureAwait(false);
        await _enrollmentRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #5246 — correlation key is the new enrollment's own id, never a bare "enrolled" label (see
        // IPointsPort's own doc: a fixed label collides with every other award under the same tenant).
        // DEC-146 rule 5 — points only on a studio plan (see MarkStepCompleteHandler).
        if (enrollment.TenantId is { } tenantId)
            await _points.AwardAsync(tenantId, enrollment.ClientId, 10, $"enrolled:{enrollment.Id}", "enrolled", cancellationToken).ConfigureAwait(false);

        return StudentEnrollmentView.From(enrollment);
    }
}
