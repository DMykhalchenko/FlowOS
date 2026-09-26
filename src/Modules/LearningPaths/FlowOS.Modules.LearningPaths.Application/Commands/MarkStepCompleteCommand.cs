// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record MarkStepCompleteCommand(PlanOwner Owner, EnrollmentId EnrollmentId, StepId StepId);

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
        var enrollment = await _repository.FindAsync(command.EnrollmentId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        enrollment.MarkStepComplete(command.StepId, DateTimeOffset.UtcNow);

        // #5246 — snapshot BEFORE SaveChangesAsync, not after: DomainEventOutboxInterceptor drains AND
        // CLEARS every tracked aggregate's DomainEvents as part of the save itself (ADR-0015,
        // DomainEventOutboxInterceptor.cs's own Drain — `entry.Entity.ClearDomainEvents()`), so reading
        // the collection after the save sees it already empty. Measured live (2026-09-22): this foreach
        // executed zero iterations on every real call — silently, no exception — because nothing had
        // ever exercised MarkStepComplete against a real EF SaveChanges before this task's own UI gave
        // it its first caller. The unit tests below never caught it because FakeEnrollmentRepository's
        // SaveChangesAsync is a no-op that never clears anything.
        var events = enrollment.DomainEvents.ToList();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // DEC-146 rule 5 — points stay on studio plans: Gamification is tenant-scoped, and a teacher plan
        // has no tenant to award in. A tenant-less event is simply not awarded.
        foreach (var ev in events)
        {
            if (ev is StepCompleted { TenantId: { } stepTenantId } sc)
                await _points.AwardAsync(stepTenantId, sc.Subject.AsClientId(), 5, $"step:{sc.EnrollmentId}:{sc.StepId}", "step_completed", cancellationToken).ConfigureAwait(false);
            else if (ev is EnrollmentCompleted { TenantId: { } completedTenantId } ec)
                await _points.AwardAsync(completedTenantId, ec.Subject.AsClientId(), 50, $"completed:{ec.EnrollmentId}", "path_completed", cancellationToken).ConfigureAwait(false);
        }

        return EnrollmentProgressView.From(enrollment);
    }
}
