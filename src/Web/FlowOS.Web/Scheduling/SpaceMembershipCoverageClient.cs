// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #8363 (board EventFollower, D52-E5): does the space sell a membership plan that covers this class? The public rule of /s — the plans the space has for sale (active ones),
/// and the areas of the class (<see cref="PlanScopes.Covers"/>, the one test booking itself uses) — read for a person who holds no membership of the space.
/// </summary>
public interface ISpaceMembershipCoverageClient
{
    Task<bool> CoversAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken);
}

internal sealed class SpaceMembershipCoverageClient : ISpaceMembershipCoverageClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceMembershipCoverageClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> CoversAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var plans = await scope.ServiceProvider.GetRequiredService<GetMembershipPlansHandler>()
            .HandleAsync(new GetMembershipPlansQuery(tenant, ActiveOnly: true), cancellationToken).ConfigureAwait(false);
        if (plans.Count == 0)
            return false;

        var areas = await scope.ServiceProvider.GetRequiredService<ISlotFormatLookup>()
            .AreasAsync(tenant, slotId, cancellationToken).ConfigureAwait(false);
        return plans.Any(p => PlanScopes.Covers(p.Scope, areas));
    }
}
