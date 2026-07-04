using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// Cross-tenant by design (#2017) — a student's own memberships span studios; the relationship
// graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033).
public sealed record GetClientMembershipsAcrossTenantsQuery(MembershipClientId ClientId);

public sealed class GetClientMembershipsAcrossTenantsQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetClientMembershipsAcrossTenantsQueryHandler(IMembershipRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<TenantScopedMembershipDto>> HandleAsync(
        GetClientMembershipsAcrossTenantsQuery query,
        CancellationToken cancellationToken)
    {
        var memberships = await _repository.GetByClientAcrossTenantsAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        return memberships.Select(TenantScopedMembershipDto.From).ToList();
    }
}

public sealed record TenantScopedMembershipDto(
    Guid Id,
    Guid TenantId,
    Guid ClientId,
    string PlanName,
    int RemainingVisits,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil)
{
    public static TenantScopedMembershipDto From(Domain.Aggregates.Membership m) => new(
        m.Id.Value, m.TenantId.Value, m.ClientId.Value, m.PlanName,
        m.RemainingVisits, m.Status.ToString(),
        m.ValidFrom, m.ValidUntil);
}
