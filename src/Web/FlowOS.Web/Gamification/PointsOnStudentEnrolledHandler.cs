// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

// #6533 — LearningPaths must not reference Gamification directly (IPointsAwardPort's own doc: "never by
// referencing the Gamification context directly"). Lives in the web host, the only layer that may
// reference both modules — mirrors GamificationTriggerService's booking-side trigger, but reacts to the
// outbox event rather than being called inline from an endpoint, since StudentEnrolled is already
// drained universally by DomainEventOutboxInterceptor (ADR-0015).
public sealed class PointsOnStudentEnrolledHandler : IOutboxEventHandler
{
    private const int EnrolledPoints = 10;

    private readonly IPointsAwardPort _points;
    public PointsOnStudentEnrolledHandler(IPointsAwardPort points) => _points = points;

    public string EventType => typeof(StudentEnrolled).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<StudentEnrolledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.student_enrolled_unreadable");

        // DEC-146 rule 5 — points stay on studio plans: Gamification is tenant-scoped, and a teacher
        // plan enrolment carries no TenantId. EnrollmentSubject.KindFor ties Subject.Kind to the same
        // axis (Client iff studio-owned), so the two checks agree by construction.
        if (payload.TenantId is not { } tenantId || payload.Subject.Kind != EnrollmentSubjectKind.Client)
            return Task.CompletedTask;

        // #5246 — correlation key is the enrollment's own id, never a bare "enrolled" label: a fixed
        // label collides with every other award under the same tenant (Gamification's uniqueness is
        // per (TenantId, Source), not per event instance).
        return _points.AwardAsync(
            new TenantId(tenantId.Value), payload.Subject.Id, EnrolledPoints,
            $"enrolled:{payload.EnrollmentId.Value}", "enrolled", cancellationToken);
    }

    private sealed record StudentEnrolledPayload(GuidValue? TenantId, GuidValue EnrollmentId, SubjectPayload Subject);
    private sealed record SubjectPayload(EnrollmentSubjectKind Kind, Guid Id);
    private sealed record GuidValue(Guid Value);
}
