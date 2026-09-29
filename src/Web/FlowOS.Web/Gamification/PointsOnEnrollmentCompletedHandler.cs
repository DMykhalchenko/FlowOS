// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

// #6533 — see PointsOnStudentEnrolledHandler's own note.
public sealed class PointsOnEnrollmentCompletedHandler : IOutboxEventHandler
{
    private const int EnrollmentCompletedPoints = 50;

    private readonly IPointsAwardPort _points;
    public PointsOnEnrollmentCompletedHandler(IPointsAwardPort points) => _points = points;

    public string EventType => typeof(EnrollmentCompleted).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<EnrollmentCompletedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.enrollment_completed_unreadable");

        // DEC-146 rule 5 — points stay on studio plans; see PointsOnStudentEnrolledHandler.
        if (payload.TenantId is not { } tenantId || payload.Subject.Kind != EnrollmentSubjectKind.Client)
            return Task.CompletedTask;

        return _points.AwardAsync(
            new TenantId(tenantId.Value), payload.Subject.Id, EnrollmentCompletedPoints,
            $"completed:{payload.EnrollmentId.Value}", "path_completed", cancellationToken);
    }

    private sealed record EnrollmentCompletedPayload(GuidValue? TenantId, GuidValue EnrollmentId, SubjectPayload Subject);
    private sealed record SubjectPayload(EnrollmentSubjectKind Kind, Guid Id);
    private sealed record GuidValue(Guid Value);
}
