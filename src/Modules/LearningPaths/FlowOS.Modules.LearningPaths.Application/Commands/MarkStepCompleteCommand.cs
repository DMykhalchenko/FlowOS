// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MarkStepCompleteCommand(PlanOwner Owner, EnrollmentId EnrollmentId, StepId StepId);

public sealed class MarkStepCompleteHandler
{
    private readonly IEnrollmentRepository _repository;

    public MarkStepCompleteHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<EnrollmentProgressView> HandleAsync(MarkStepCompleteCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await _repository.FindAsync(command.EnrollmentId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        enrollment.MarkStepComplete(command.StepId, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #6533 — StepCompleted/EnrollmentCompleted are drained through the outbox like every other
        // domain event; Gamification picks them up via its own IOutboxEventHandler consumers in the web
        // host (FlowOS.Web.Gamification), never through a direct call from this module.
        return EnrollmentProgressView.From(enrollment);
    }
}
