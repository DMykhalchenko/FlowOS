// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Wires IPointsAwardPort (callable from any module) to the Gamification module's
/// AwardPointsHandler. Lives in the web host — the only layer that may reference both sides.
/// </summary>
internal sealed class PointsAwardAdapter : IPointsAwardPort
{
    private readonly AwardPointsHandler _handler;
    public PointsAwardAdapter(AwardPointsHandler handler) => _handler = handler;

    public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string source, string reason, CancellationToken cancellationToken)
        => _handler.HandleAsync(
            new AwardPointsCommand(tenantId, GamificationSubject.OfClient(clientId), points, source, reason), cancellationToken);
}
