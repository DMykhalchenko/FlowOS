// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Public;

// Whether a space has a public surface for this person: the rule PublicSurfaceExistenceMiddleware holds at the address of the site, for a request that has no such address (the first-party API).
public sealed class PublicSpaceGate(IServiceScopeFactory scopes)
{
    /// <summary>The space that works at this address, or null when this person is owed none.</summary>
    public async Task<TenantId?> FindAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(slug, cancellationToken) is { Status: TenantStatus.Active } tenant
            && await ExistsForAsync(tenant.Id, viewer, cancellationToken) ? tenant.Id : null;
    }

    /// <summary>The studio of a review account exists for that account alone (DEC-401).</summary>
    public async Task<bool> ExistsForAsync(TenantId space, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var withheld = scope.ServiceProvider.GetRequiredService<IWithheldTenants>();
        return !await withheld.IsWithheldAsync(space, cancellationToken) || await withheld.IsReviewAccountOfAsync(space, viewer.Value, cancellationToken);
    }
}
