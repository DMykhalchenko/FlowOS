// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using DomainTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;

namespace FlowOS.Web.Gamification;

// #6571, DEC-154 item 5 — what Gamification reads of a LearningPaths outbox event. Web is the only layer that may reference both
// modules, so the mapping from a plan's owner and an enrollment's subject onto Gamification's own RewardOwner and
// GamificationSubject lives here. The four events carry the same five fields; StepId is only on StepCompleted. Read from the
// REAL event's JSON (the way DomainEventOutboxInterceptor writes it), so a renamed field breaks a test and not production.
internal sealed record LearningPlanOutboxPayload(
    LearningPlanOutboxPayload.GuidValue? TenantId,
    LearningPlanOutboxPayload.PlanOwnerPayload PlanOwner,
    LearningPlanOutboxPayload.GuidValue EnrollmentId,
    LearningPlanOutboxPayload.SubjectPayload Subject,
    LearningPlanOutboxPayload.GuidValue? StepId)
{
    internal sealed record GuidValue(Guid Value);

    internal sealed record PlanOwnerPayload(PlanOwnerKind Kind, Guid Id);

    internal sealed record SubjectPayload(EnrollmentSubjectKind Kind, Guid Id);

    internal static LearningPlanOutboxPayload Read(OutboxMessage message, string unreadableKey) =>
        JsonSerializer.Deserialize<LearningPlanOutboxPayload>(message.Payload)
        ?? throw new InvalidOperationException(unreadableKey);

    // Present iff the plan is a studio's (DEC-146): the tenant of a teacher's plan is none.
    internal DomainTenantId? Tenant => TenantId is { } t ? new DomainTenantId(t.Value) : null;

    internal RewardOwner Owner => PlanOwner.Kind switch
    {
        PlanOwnerKind.Studio => RewardOwner.Studio(new DomainTenantId(PlanOwner.Id)),
        PlanOwnerKind.Practitioner => RewardOwner.Practitioner(PlatformActorId.From(PlanOwner.Id)),
        _ => throw new InvalidOperationException("outbox.learning_plan_owner_unreadable"),
    };

    internal GamificationSubject GamificationSubject => Subject.Kind switch
    {
        EnrollmentSubjectKind.Client => GamificationSubject.OfClient(Subject.Id),
        EnrollmentSubjectKind.PlatformActor => GamificationSubject.OfActor(PlatformActorId.From(Subject.Id)),
        _ => throw new InvalidOperationException("outbox.learning_plan_subject_unreadable"),
    };
}
