// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.LearningPaths.Application.Ports;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Adapters;

public sealed class GamificationPointsAdapter : IPointsPort
{
    private readonly IPointsAwardPort _inner;
    public GamificationPointsAdapter(IPointsAwardPort inner) => _inner = inner;

    public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string reason, CancellationToken cancellationToken)
        => _inner.AwardAsync(tenantId, clientId, points, "learning_paths", reason, cancellationToken);
}
