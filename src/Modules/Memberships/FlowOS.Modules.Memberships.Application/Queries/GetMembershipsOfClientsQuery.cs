// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// D52-X44 (#11629) — a student's own memberships across every space. <paramref name="Actor"/> is the person; <paramref name="ClientIds"/> are their CRM client records, one per space (the caller resolves them
/// from the account: CRM is not this module's to read, and binds <paramref name="Actor"/> to the signed-in account), and <paramref name="StudioToday"/> is the day the validity flags are answered for. Self-service only: never called with the clients of somebody else.
/// </summary>
public sealed record GetMembershipsOfClientsQuery(PlatformActorId Actor, IReadOnlyCollection<MembershipClientId> ClientIds, DateOnly StudioToday);

/// <summary>One membership with the space it belongs to.</summary>
public sealed record StudentMembershipRowDto(Guid TenantId, MembershipDto Membership);

public sealed class GetMembershipsOfClientsQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetMembershipsOfClientsQueryHandler(IMembershipRepository repository) => _repository = repository;

    /// <summary>The ones that can be used today first, the one that ends soonest first; then the others, the one that ended last first.</summary>
    public async Task<IReadOnlyList<StudentMembershipRowDto>> HandleAsync(GetMembershipsOfClientsQuery query, CancellationToken cancellationToken)
    {
        var memberships = await _repository.GetByClientsAcrossTenantsAsync(query.ClientIds, cancellationToken).ConfigureAwait(false);

        var rows = memberships
            .Select(m => new StudentMembershipRowDto(m.TenantId.Value, MembershipDto.From(m, query.StudioToday)))
            .ToList();

        return
        [
            .. rows.Where(r => r.Membership.IsValidToday == true).OrderBy(r => r.Membership.ValidUntil).ThenBy(r => r.Membership.Id),
            .. rows.Where(r => r.Membership.IsValidToday != true).OrderByDescending(r => r.Membership.ValidUntil).ThenBy(r => r.Membership.Id),
        ];
    }
}
