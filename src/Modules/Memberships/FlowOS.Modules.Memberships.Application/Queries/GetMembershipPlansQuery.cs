// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// The tenant's membership plans. <paramref name="ActiveOnly"/> separates the two callers deliberately:
/// the storefront (#3740) may only show what is for sale, the admin catalog (#3731) must show everything.
/// </summary>
public sealed record GetMembershipPlansQuery(TenantId TenantId, bool ActiveOnly = true);

public sealed class GetMembershipPlansHandler
{
    private readonly IMembershipPlanRepository _repository;
    public GetMembershipPlansHandler(IMembershipPlanRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<MembershipPlanDto>> HandleAsync(GetMembershipPlansQuery query, CancellationToken cancellationToken)
    {
        var plans = query.ActiveOnly
            ? await _repository.GetActiveAsync(query.TenantId, cancellationToken).ConfigureAwait(false)
            : await _repository.GetAllAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return [.. plans.Select(MembershipPlanDto.From)];
    }
}
