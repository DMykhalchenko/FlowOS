// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// DEC-270 (#7469) — «Попит» of a space: the two groups of GetSpaceDemandQuery, nothing finer. The handler refuses anyone but the
// space's owner or an administrator (relationships.space_demand_forbidden); this client adds no check of its own.
public interface ISpaceDemandClient
{
    Task<SpaceDemandDto> GetAsync(PlatformActorId actor, TenantId space, string timeZoneId, CancellationToken cancellationToken);
}
