// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Ports;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Adapters;

public sealed class GamificationPointsAdapter : IPointsPort
{
    private readonly IPointsAwardPort _inner;
    public GamificationPointsAdapter(IPointsAwardPort inner) => _inner = inner;

    // #5246 — the correlation key is namespaced (not the bare caller-supplied key) so a LearningPaths
    // event can never collide with an identically-keyed one from a different module sharing the same
    // (tenant, source) idempotency space — Gamification's uniqueness is per-tenant, not per-module.
    public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string correlationKey, string reason, CancellationToken cancellationToken)
        => _inner.AwardAsync(tenantId, clientId, points, $"learning-paths:{correlationKey}", reason, cancellationToken);
}
