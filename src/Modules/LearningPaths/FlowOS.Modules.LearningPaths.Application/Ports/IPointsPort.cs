// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.LearningPaths.Application.Ports;

public interface IPointsPort
{
    Task AwardAsync(TenantId tenantId, Guid clientId, int points, string reason, CancellationToken cancellationToken);
}
