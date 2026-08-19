// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// Tenant-scoped load of one membership's editable fields (#1414) for the admin edit form. Returns null
// when the membership does not exist in the tenant — the edit page then shows a not-found state.
public sealed record GetMembershipForEditQuery(TenantId TenantId, MembershipId MembershipId);

public sealed class GetMembershipForEditHandler
{
    private readonly IMembershipRepository _repository;
    public GetMembershipForEditHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<MembershipEditDto?> HandleAsync(GetMembershipForEditQuery query, CancellationToken cancellationToken)
    {
        var membership = await _repository.FindAsync(query.MembershipId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return membership is null ? null : MembershipEditDto.From(membership);
    }
}
