// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>«N активних» of the kinds list (#10946): per kind, how many of the tenant's memberships issued or bought from it are Active and not past their last day. <paramref name="NotBefore"/> is the studio's today as a day label.</summary>
public sealed record GetActiveMembershipCountsByPlanQuery(TenantId TenantId, DateTimeOffset NotBefore);

public sealed class GetActiveMembershipCountsByPlanHandler
{
    private readonly IMembershipRepository _repository;
    public GetActiveMembershipCountsByPlanHandler(IMembershipRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<Guid, int>> HandleAsync(GetActiveMembershipCountsByPlanQuery query, CancellationToken cancellationToken)
        => _repository.CountActiveBySourcePlanAsync(query.TenantId, query.NotBefore, cancellationToken);
}
