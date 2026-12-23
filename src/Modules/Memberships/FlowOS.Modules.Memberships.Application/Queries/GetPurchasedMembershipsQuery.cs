// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// #13380 — what each of a person's membership purchases in one space gave them. <paramref name="ClientIds"/> are that person's own client records: only memberships held by them are read, so a purchase that gave somebody else one answers nothing.
/// </summary>
public sealed record GetPurchasedMembershipsQuery(TenantId TenantId, IReadOnlyCollection<MembershipClientId> ClientIds, IReadOnlyCollection<MembershipPurchaseId> PurchaseIds);

public sealed record PurchasedMembershipDto(Guid PurchaseId, string PlanName, int VisitCount, bool IsUnlimited, DateOnly ValidUntil);

public sealed class GetPurchasedMembershipsQueryHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipRepository _memberships;

    public GetPurchasedMembershipsQueryHandler(IMembershipPurchaseRepository purchases, IMembershipRepository memberships)
    {
        _purchases = purchases;
        _memberships = memberships;
    }

    public async Task<IReadOnlyList<PurchasedMembershipDto>> HandleAsync(GetPurchasedMembershipsQuery query, CancellationToken cancellationToken)
    {
        var purchases = await _purchases.GetByIdsAsync(query.TenantId, query.PurchaseIds, cancellationToken).ConfigureAwait(false);
        var own = purchases.Where(p => p.MembershipId is not null).ToList();
        if (own.Count == 0)
            return [];

        var memberships = (await _memberships.GetByClientsAsync(query.TenantId, query.ClientIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(m => m.Id);

        return [.. own
            .Where(p => memberships.ContainsKey(p.MembershipId!.Value))
            .Select(p => new PurchasedMembershipDto(p.Id.Value, p.PlanName, p.VisitCount, p.IsUnlimited, memberships[p.MembershipId!.Value].ValidUntilDate))];
    }
}
