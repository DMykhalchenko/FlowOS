// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record EnrolStudentCommand(TenantId TenantId, LearningPathId LearningPathId, Guid ClientId);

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
        var path = await _pathRepository.FindAsync(command.LearningPathId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (path is null || path.Status != LearningPathStatus.Published)
            throw new InvalidOperationException("enrollment.path_not_published");

        var existing = await _enrollmentRepository
            .FindActiveAsync(command.TenantId, command.LearningPathId, command.ClientId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("enrollment.already_enrolled");

        var enrollment = Enrollment.Enrol(command.TenantId, command.LearningPathId, command.ClientId, path.Steps, DateTimeOffset.UtcNow);
        await _enrollmentRepository.AddAsync(enrollment, cancellationToken).ConfigureAwait(false);
        await _enrollmentRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #5246 — correlation key is the new enrollment's own id, never a bare "enrolled" label (see
        // IPointsPort's own doc: a fixed label collides with every other award under the same tenant).
        await _points.AwardAsync(command.TenantId, command.ClientId, 10, $"enrolled:{enrollment.Id}", "enrolled", cancellationToken).ConfigureAwait(false);

        return StudentEnrollmentView.From(enrollment);
    }
}
