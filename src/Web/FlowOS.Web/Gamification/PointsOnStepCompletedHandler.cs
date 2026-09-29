// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

// #6533 — see PointsOnStudentEnrolledHandler's own note: this and PointsOnEnrollmentCompletedHandler are
// its siblings for the other two LearningPaths outbox events that used to flow through the deleted
// GamificationPointsAdapter/IPointsPort indirection in LearningPaths.Infrastructure.
public sealed class PointsOnStepCompletedHandler : IOutboxEventHandler
{
    private const int StepCompletedPoints = 5;

    private readonly IPointsAwardPort _points;
    public PointsOnStepCompletedHandler(IPointsAwardPort points) => _points = points;

    public string EventType => typeof(StepCompleted).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<StepCompletedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.step_completed_unreadable");

        // DEC-146 rule 5 — points stay on studio plans; see PointsOnStudentEnrolledHandler.
        if (payload.TenantId is not { } tenantId || payload.Subject.Kind != EnrollmentSubjectKind.Client)
            return Task.CompletedTask;

        return _points.AwardAsync(
            new TenantId(tenantId.Value), payload.Subject.Id, StepCompletedPoints,
            $"step:{payload.EnrollmentId.Value}:{payload.StepId.Value}", "step_completed", cancellationToken);
    }

    private sealed record StepCompletedPayload(GuidValue? TenantId, GuidValue EnrollmentId, GuidValue StepId, SubjectPayload Subject);
    private sealed record SubjectPayload(EnrollmentSubjectKind Kind, Guid Id);
    private sealed record GuidValue(Guid Value);
}
