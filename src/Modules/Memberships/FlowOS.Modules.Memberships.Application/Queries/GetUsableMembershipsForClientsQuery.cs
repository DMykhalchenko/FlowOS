// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// #7058 — the membership each of a PAGE of clients would draw on today, in one query. The «Люди» row shows
/// «Абонемент ⟨план⟩ до ⟨дата⟩», and asking per row is the N+1 the component spec forbids.
///
/// <para>Same filter and ordering as <see cref="GetUsableMembershipsQuery"/> — valid on <c>StudioToday</c>
/// (asked of the aggregate, never inferred from the status string), soonest expiry first, earliest purchase on
/// a tie — so the row and the booking path never name different memberships. A client with none is absent
/// from the result. Tenant-scoped: another studio's membership for the same client id is never returned.</para>
/// </summary>
public sealed record GetUsableMembershipsForClientsQuery(
    TenantId TenantId,
    IReadOnlyCollection<MembershipClientId> ClientIds,
    DateOnly StudioToday);

public sealed class GetUsableMembershipsForClientsQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetUsableMembershipsForClientsQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyDictionary<Guid, MembershipDto>> HandleAsync(
        GetUsableMembershipsForClientsQuery query, CancellationToken cancellationToken)
    {
        var memberships = await _repository
            .GetByClientsAsync(query.TenantId, query.ClientIds, cancellationToken)
            .ConfigureAwait(false);

        return memberships
            .Where(m => m.IsValidOn(query.StudioToday))
            .GroupBy(m => m.ClientId.Value)
            .ToDictionary(
                g => g.Key,
                g => MembershipDto.From(g.OrderBy(m => m.ValidUntilDate).ThenBy(m => m.PurchasedAt).First()));
    }
}
