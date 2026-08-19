// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Gamification.Application.Ports;

/// <summary>
/// Cross-module seam: other modules award points by raising this through the host
/// adapter (event-consumer style), never by referencing the Gamification context directly.
/// </summary>
public interface IPointsAwardPort
{
    Task AwardAsync(TenantId tenantId, Guid clientId, int points, string source, string reason, CancellationToken cancellationToken);
}
