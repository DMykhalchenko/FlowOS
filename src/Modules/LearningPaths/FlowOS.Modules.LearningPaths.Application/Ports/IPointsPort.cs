// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.LearningPaths.Application.Ports;

public interface IPointsPort
{
    // #5246 — correlationKey is a per-EVENT-INSTANCE identifier (e.g. "step:{enrollmentId}:{stepId}"),
    // never a per-module label: Gamification enforces award idempotency with a (TenantId, Source)
    // UNIQUE constraint (PointTransaction.cs's own doc comment), so a caller that reuses one label for
    // every call — this module's own GamificationPointsAdapter did exactly that, passing the literal
    // "learning_paths" — gets at most ONE recorded award per tenant, ever, across every student and
    // every curriculum; every later call silently collides with the first and is dropped. reason stays
    // the human-readable label (mirrors IPointsAwardPort's own source/reason split, which the booking/
    // attendance triggers already get right: GamificationTriggerService.cs's `$"booking-created:{id}"`).
    Task AwardAsync(TenantId tenantId, Guid clientId, int points, string correlationKey, string reason, CancellationToken cancellationToken);
}
