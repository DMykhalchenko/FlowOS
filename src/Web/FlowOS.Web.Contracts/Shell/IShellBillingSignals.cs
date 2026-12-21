// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Shell;

// The one question the shell asks of billing, twice: does this subscription already grant Pro? It decides whether the account menu offers «Розблокувати Pro».
public interface IShellBillingSignals
{
    Task<bool> SpaceGrantsProAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<bool> PractitionerGrantsProAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
