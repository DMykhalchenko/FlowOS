// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Admin;

// #7359 — what the premises wizard asks of the Platform module. One client for the whole wizard; it grows a method per step that writes.
// Every call resolves its handler from a fresh child scope (ADR-0014): the wizard shares a circuit with the shell and the dock, and a DbContext
// held by the client would be shared with them.
public interface IPremisesClient
{
    // Advisory, for the «вільна ✓» of step 2: the write (`Tenant.ChangeSlug`, `ix_tenants_slug`) still decides.
    Task<bool> IsSlugAvailableAsync(TenantId tenantId, string slug, CancellationToken cancellationToken);
}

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
}
