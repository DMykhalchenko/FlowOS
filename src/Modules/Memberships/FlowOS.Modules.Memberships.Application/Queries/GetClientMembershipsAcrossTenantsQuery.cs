using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// Cross-tenant by design (#2017) — a student's own memberships span studios; the relationship
// graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033).
//
// StudioToday is supplied by the composition root, not derived here (#3090): "today" is a studio-zone
// question the domain deliberately refuses to answer (Membership.IsValidOn's remarks — a UTC "today" is
// the wrong day for three hours every Kyiv evening). It feeds the aggregate's own IsValidOn so this read
// reports the SAME validity the booking/seal path enforces, instead of the stale Status field.
public sealed record GetClientMembershipsAcrossTenantsQuery(MembershipClientId ClientId, DateOnly StudioToday);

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
        return memberships.Select(m => TenantScopedMembershipDto.From(m, query.StudioToday)).ToList();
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
    DateTimeOffset ValidUntil,
    // #3090 — the aggregate's OWN verdict on whether this membership is usable today (Status==Active AND
    // within the date window AND has visits left / is unlimited). The profile filtered on Status alone,
    // which is only the first of those, so a past-ValidUntil or fully-spent membership survived as one the
    // student still holds. Reuse IsValidOn, never re-derive it — see GetUsableMembershipQuery.
    bool IsCurrentlyValid)
{
    public static TenantScopedMembershipDto From(Domain.Aggregates.Membership m, DateOnly studioToday) => new(
        m.Id.Value, m.TenantId.Value, m.ClientId.Value, m.PlanName,
        m.RemainingVisits, m.Status.ToString(),
        m.ValidFrom, m.ValidUntil,
        m.IsValidOn(studioToday));
}
