// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// StudioToday (#3066): validity is decided against the studio's calendar day, and only the composition
// root knows the studio's zone — so the caller passes the date rather than the handler asking a clock that
// would answer in UTC (the wrong day for three hours every Kyiv evening).
public sealed record GetActiveMembershipQuery(TenantId TenantId, MembershipId MembershipId, DateOnly StudioToday);

public sealed class GetActiveMembershipQueryHandler
{
    private readonly IMembershipRepository _repository;
    public GetActiveMembershipQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<Membership?> HandleAsync(GetActiveMembershipQuery query, CancellationToken cancellationToken)
    {
        var m = await _repository.FindAsync(query.MembershipId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return m is not null && m.IsValidOn(query.StudioToday) ? m : null;
    }
}
