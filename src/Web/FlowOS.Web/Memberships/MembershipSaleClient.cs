// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

// A fresh DI child scope per read (ADR-0014): the circuit's DbContext is shared by every component on screen.
public sealed class MembershipSaleClient(IServiceScopeFactory scopeFactory) : IMembershipSaleClient
{
    public async Task<long?> GetSalePriceKopecksAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<GetMembershipSalePriceQueryHandler>()
            .HandleAsync(new GetMembershipSalePriceQuery(tenantId, new MembershipId(membershipId)), cancellationToken)
            .ConfigureAwait(false);
    }
}
