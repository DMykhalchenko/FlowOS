// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MarkStepCompleteCommand(TenantId TenantId, EnrollmentId EnrollmentId, StepId StepId);

public sealed class MarkStepCompleteHandler
{
    private readonly IEnrollmentRepository _repository;
    private readonly IPointsPort _points;

    public MarkStepCompleteHandler(IEnrollmentRepository repository, IPointsPort points)
    {
        _repository = repository;
        _points = points;
    }

    public async Task<EnrollmentProgressView> HandleAsync(MarkStepCompleteCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await _repository.FindAsync(command.EnrollmentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        enrollment.MarkStepComplete(command.StepId, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        foreach (var ev in enrollment.DomainEvents)
        {
            if (ev is StepCompleted sc)
                await _points.AwardAsync(sc.TenantId, sc.ClientId, 5, "step_completed", cancellationToken).ConfigureAwait(false);
            else if (ev is EnrollmentCompleted ec)
                await _points.AwardAsync(ec.TenantId, ec.ClientId, 50, "path_completed", cancellationToken).ConfigureAwait(false);
        }

        return EnrollmentProgressView.From(enrollment);
    }
}
