// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

// #7332 (D15-S3, DEC-215) — the read behind the space's «Абонементи» «Потребує дії»: the tenant's memberships that
// are still usable today and about to run out (≤ Membership.ExpiringVisitsThreshold visits or ≤ ExpiringDaysThreshold
// days). The rule is the aggregate's (Membership.IsExpiringOn); StudioToday is the studio's day, supplied by the
// caller because the domain holds no timezone. Soonest ending first.
public sealed record GetExpiringMembershipsQuery(TenantId TenantId, DateOnly StudioToday);

public sealed class GetExpiringMembershipsQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetExpiringMembershipsQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<MembershipDto>> HandleAsync(GetExpiringMembershipsQuery query, CancellationToken cancellationToken)
    {
        var today = new DateTimeOffset(query.StudioToday.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var horizon = today.AddDays(Membership.ExpiringDaysThreshold);

        var candidates = await _repository
            .GetExpiringCandidatesAsync(query.TenantId, today, horizon, Membership.ExpiringVisitsThreshold, cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Where(m => m.IsExpiringOn(query.StudioToday))
            .OrderBy(m => m.ValidUntil)
            .Select(m => MembershipDto.From(m, query.StudioToday))
            .ToList();
    }
}
