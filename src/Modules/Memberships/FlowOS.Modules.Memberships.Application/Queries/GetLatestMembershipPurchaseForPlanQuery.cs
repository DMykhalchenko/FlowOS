// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// #3741 — "does this client already have an attempt at this plan, and where did it get to?"
///
/// <para><b>Why this exists when <see cref="GetMembershipPurchaseStateQuery"/> already reads a purchase.</b>
/// That one is keyed on a <see cref="MembershipPurchaseId"/>, which the purchase page has only when the
/// payment provider hands it back in the return URL. On a COLD load — a reload, a back-navigation, a dropped
/// circuit, a bookmark — the page knows the slug, the plan and who is asking, and nothing else. Without this
/// read, resume-on-reload has no input at all, and the page falls back to showing the buy key to someone who
/// already owes money on an order: #3637's defect, reproduced on a flow where it costs more (a booking left
/// unpaid is still a seat; a purchase left unpaid is nothing, and the client believes they bought something).</para>
///
/// <para><b>It answers with the newest attempt, not "the open one".</b> Stacking is permitted (#3732), so a
/// client may hold several attempts at one plan — a cancelled one from last week and a live one from a minute
/// ago. Returning the newest keeps the decision on the page, which is where the three statuses mean different
/// things; a query that pre-filtered to <c>Requested</c> would silently hide a just-completed purchase from
/// the acquired reading that is supposed to report it.</para>
///
/// <para><b>Own and gift are asked apart (#14120).</b> A gift is bought under the buyer's card of a client, and one
/// answer for both let a newer gift hide the buyer's own purchase, which the screen then offered again.</para>
///
/// <para>Returns <c>null</c> for "no attempt at this plan", which is an ANSWER and not a failure: it means
/// this is a first purchase, and the page shows the buy key.</para>
/// </summary>
public sealed record GetLatestMembershipPurchaseForPlanQuery(
    TenantId TenantId,
    MembershipClientId ClientId,
    MembershipPlanId PlanId,
    bool Gift);

public sealed class GetLatestMembershipPurchaseForPlanQueryHandler
{
    private readonly IMembershipPurchaseRepository _repository;

    public GetLatestMembershipPurchaseForPlanQueryHandler(IMembershipPurchaseRepository repository)
        => _repository = repository;

    public async Task<MembershipPurchaseDto?> HandleAsync(
        GetLatestMembershipPurchaseForPlanQuery query, CancellationToken cancellationToken)
    {
        var purchase = await _repository
            .FindLatestForPlanAsync(query.TenantId, query.ClientId, query.PlanId, query.Gift, cancellationToken)
            .ConfigureAwait(false);

        return purchase is null ? null : MembershipPurchaseDto.From(purchase);
    }
}
