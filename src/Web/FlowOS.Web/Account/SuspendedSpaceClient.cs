// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Web.Account;

internal sealed class SuspendedSpaceClient : ISuspendedSpaceClient
{
    private readonly IServiceScopeFactory _scopes;

    public SuspendedSpaceClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<SuspendedSpaceView?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is not { Status: TenantStatus.Suspended })
            return null;

        var reason = await scope.ServiceProvider.GetRequiredService<ITenantSuspensionReasonQuery>()
            .GetDisplayReasonAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return new SuspendedSpaceView(tenant.Name, reason);
    }
}
