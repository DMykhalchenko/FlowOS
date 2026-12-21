// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Billing;

namespace FlowOS.Web.Shell;

internal sealed class ShellBillingSignals(ISubscriptionBillingClient billing) : IShellBillingSignals
{
    public async Task<bool> SpaceGrantsProAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        (await billing.GetForTenantAsync(tenantId, cancellationToken)).GrantsPro;

    public async Task<bool> PractitionerGrantsProAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        (await billing.GetForPractitionerAsync(actorId, cancellationToken)).GrantsPro;
}
