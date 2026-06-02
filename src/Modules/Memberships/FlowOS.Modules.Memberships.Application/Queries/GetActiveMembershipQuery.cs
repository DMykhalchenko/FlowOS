using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record GetActiveMembershipQuery(TenantId TenantId, MembershipId MembershipId);

public sealed class GetActiveMembershipQueryHandler
{
    private readonly IMembershipRepository _repository;
    public GetActiveMembershipQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<Membership?> HandleAsync(GetActiveMembershipQuery query, CancellationToken cancellationToken)
    {
        var m = await _repository.FindAsync(query.MembershipId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return m is not null && m.IsValidAt(DateTimeOffset.UtcNow) ? m : null;
    }
}
