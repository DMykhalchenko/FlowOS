// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;

namespace FlowOS.Web.Scheduling;

// What the space decided for an air alarm (D16-S4 «Під час тривоги», DEC-359), as the host's banner needs it: the outcome by NAME and the shelter as minutes on foot.
public sealed record SpaceAlarmFacts(string? Outcome, int? ShelterMinutes, string? Address = null);

public interface ISpaceAlarmClient
{
    Task<SpaceAlarmFacts> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}
