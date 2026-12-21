// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

using FlowOS.Web.LearningPaths;

using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

public interface IMenuFactsReader
{
    Task<MenuFacts> ReadAsync(PlatformActorId actorId, TenantId? spaceTenant, bool teaches, CancellationToken cancellationToken);
}
