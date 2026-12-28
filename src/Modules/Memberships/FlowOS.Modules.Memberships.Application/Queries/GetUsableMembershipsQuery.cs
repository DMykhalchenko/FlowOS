// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// #3802 — EVERY membership this client can draw on today, in the order consumption would draw them.
///
/// <para><b>This is the primitive; <see cref="GetUsableMembershipQuery"/> is "the first of these".</b> The
/// two must never disagree about which membership is next, so there is one filter and one ordering, here.
/// Two queries each applying "valid today, soonest expiry, earliest purchase" is how an operator's screen
/// and the booking path end up naming different memberships — which is the defect #3802 is, in its first
/// form (the CRM card sorted the opposite way and showed one row).</para>
///
/// <para><b>Why this is not composed in the Web layer.</b> It cannot be, correctly.
/// <see cref="MembershipDto"/> carries <c>RemainingVisits</c> but neither <c>IsUnlimited</c> nor
/// <c>PurchasedAt</c>, so a caller filtering DTOs drops every unlimited membership (it holds
/// <c>RemainingVisits = 0</c> by construction — #3096) and cannot break a same-day expiry tie at all
/// (#3744). Both facts live on the aggregate, so the question has to be asked here.</para>
/// </summary>
public sealed record GetUsableMembershipsQuery(
    TenantId TenantId,
    MembershipClientId ClientId,
    DateOnly StudioToday,
    // #6812/#7409 — REQUIRED, no default: the areas of the class being booked, resolved server-side from the slot.
    // A membership whose scope shares none of them is unusable for it, and a caller that omitted this would
    // silently offer one. None means «no class in question» (a listing) and filters nothing.
    PlanScope SlotAreas);

public sealed class GetUsableMembershipsQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetUsableMembershipsQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<MembershipDto>> HandleAsync(GetUsableMembershipsQuery query, CancellationToken cancellationToken)
    {
        var owned = await _repository
            .GetByClientAsync(query.TenantId, query.ClientId, skip: 0, take: int.MaxValue, cancellationToken)
            .ConfigureAwait(false);
        var shared = await _repository.GetSharedWithClientAsync(query.TenantId, query.ClientId, cancellationToken).ConfigureAwait(false);
        var memberships = owned.Concat(shared);

        // Validity is asked of the AGGREGATE (IsValidOn), never inferred from the status string: a
        // membership can read "Active" and still be unusable today — outside its window, or exhausted.
        // Ordering is the 2026-07-20 owner ruling (soonest expiry, so the person loses the least) with
        // #3744's tie-break (earliest acquired). The first element is therefore the one a booking draws.
        return
        [
            .. memberships
                .Where(m => m.IsValidOn(query.StudioToday))
                .Where(m => query.SlotAreas == PlanScope.None || PlanScopes.Covers(m.Scope, query.SlotAreas))
                .OrderBy(m => m.ValidUntilDate)
                .ThenBy(m => m.PurchasedAt)
                .Select(MembershipDto.From)
        ];
    }
}
