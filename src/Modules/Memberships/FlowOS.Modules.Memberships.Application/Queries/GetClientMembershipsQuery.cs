using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record GetClientMembershipsQuery(TenantId TenantId, MembershipClientId ClientId);

public sealed class GetClientMembershipsQueryHandler
{
    private readonly IMembershipRepository _repository;
    public GetClientMembershipsQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<MembershipDto>> HandleAsync(GetClientMembershipsQuery query, CancellationToken cancellationToken)
    {
        var memberships = await _repository.GetByClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        return memberships.Select(MembershipDto.From).ToList();
    }
}
