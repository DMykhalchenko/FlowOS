// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Admin;

public sealed class PremisesClient : IPremisesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PremisesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> IsSlugAvailableAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<IsStudioSlugAvailableHandler>();
        return await handler.HandleAsync(new IsStudioSlugAvailableQuery(slug, tenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PremisesProfileDto> GetProfileAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetPremisesProfileHandler>()
            .HandleAsync(new GetPremisesProfileQuery(tenantId), cancellationToken).ConfigureAwait(false);
    }
}
