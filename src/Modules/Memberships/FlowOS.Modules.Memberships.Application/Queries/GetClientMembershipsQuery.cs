// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record GetClientMembershipsQuery(TenantId TenantId, MembershipClientId ClientId, PageRequest Page, DateOnly StudioToday);

public sealed class GetClientMembershipsQueryHandler
{
    private readonly IMembershipRepository _repository;
    public GetClientMembershipsQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<PagedResult<MembershipDto>> HandleAsync(GetClientMembershipsQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        var memberships = await _repository.GetByClientAsync(query.TenantId, query.ClientId, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<MembershipDto>.From(memberships.Select(m => MembershipDto.From(m, query.StudioToday)).ToList(), total, query.Page);
    }
}
