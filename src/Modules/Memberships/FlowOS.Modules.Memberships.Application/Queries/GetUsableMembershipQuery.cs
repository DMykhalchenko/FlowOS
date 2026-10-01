// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// #3093 — "which membership does this client draw on today, if any?", answered ONCE, in the module that
/// owns the rule.
///
/// <para><b>Why this is not a filter in the Web layer.</b> Composing it there is possible and was very
/// nearly done, and it would have been silently wrong: <see cref="MembershipDto"/> carries
/// <c>RemainingVisits</c> but not <c>IsUnlimited</c>, and an unlimited membership holds
/// <c>RemainingVisits = 0</c> by construction. So the obvious predicate — "has visits left" — drops EVERY
/// unlimited membership, and the person who paid for one books as though they had nothing. Caught by
/// @Tesseract before it was written (#3096).</para>
///
/// <para>Adding <c>IsUnlimited</c> to the DTO would fix that instance and leave the class: the next caller
/// wanting "this client's usable membership" writes the condition again, with the same odds, because it is
/// unobvious precisely by looking obvious. The rule belongs where the aggregate that embodies it lives.</para>
///
/// <para><b>Which one, when there are several.</b> The <c>(TenantId, ClientId)</c> index is not unique, so a
/// client may legitimately hold more than one. Owner ruling 2026-07-20: draw from the one that EXPIRES
/// SOONEST, so the person loses the least — otherwise a paid-for membership burns unused while a
/// longer-dated one is spent. Deterministic and explicable out loud, unlike "whichever came back first".</para>
///
/// <para><b>#3744 — the tie-break that ruling did not settle.</b> "Expires soonest" compares DATES, so two
/// memberships ending on the SAME DAY were not ordered by it at all. <c>OrderBy</c> is a stable sort, so the
/// winner silently fell through to the incoming order — the repository's <c>OrderBy(m =&gt; m.Id)</c>, a raw
/// Guid comparison. That is arbitrary, cannot be explained to the person whose visit it spends, and can
/// resolve two identical situations differently. The tie-break is now <c>PurchasedAt</c>: earliest acquired
/// goes first, which continues the ruling's own logic (spend what has been held longest, so nothing is lost
/// to expiry). Read <see cref="Domain.Aggregates.Membership.PurchasedAt"/> before trusting it on old rows —
/// pre-#3744 memberships carry a backfill, not a measurement.</para>
///
/// <para>Returns <c>null</c> for "nothing to draw on", which is an ANSWER and not a failure: it means
/// pay-per-class, exactly as <c>ValidateForBookingAsync</c> treats a null membership id. A caller must not
/// distinguish "has none" from "has one that is not usable" — both mean the person pays for the class.</para>
///
/// <para>Note what this forces: the selection cannot be made without asking
/// <c>Membership.IsValidOn</c>. That gate was unreachable in production (#3093) — every booking path
/// omitted the membership id, so it was never called. Routing selection through the domain makes it
/// reachable BY CONSTRUCTION rather than because a caller remembered.</para>
/// </summary>
public sealed record GetUsableMembershipQuery(
    TenantId TenantId,
    MembershipClientId ClientId,
    DateOnly StudioToday,
    bool ForIndividualSession);

public sealed class GetUsableMembershipQueryHandler
{
    private readonly GetUsableMembershipsQueryHandler _usable;

    public GetUsableMembershipQueryHandler(GetUsableMembershipsQueryHandler usable) => _usable = usable;

    /// <summary>
    /// #3802 — "the first of the usable ones", delegating rather than repeating the filter and the order.
    /// The CRM card (#3802) lists all of them and marks the one a booking would draw; if that list and this
    /// answer were computed separately they could name different memberships, which is precisely the defect
    /// #3802 fixes. One filter, one ordering, one place.
    /// </summary>
    public async Task<MembershipDto?> HandleAsync(GetUsableMembershipQuery query, CancellationToken cancellationToken)
    {
        var usable = await _usable
            .HandleAsync(new GetUsableMembershipsQuery(query.TenantId, query.ClientId, query.StudioToday, query.ForIndividualSession), cancellationToken)
            .ConfigureAwait(false);

        return usable.Count > 0 ? usable[0] : null;
    }
}
