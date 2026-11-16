// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Bridges the Booking module's IMembershipValidationPort to the Memberships module.
/// Lives in the web host — the only layer that may reference both modules.
/// </summary>
internal sealed class MembershipValidationAdapter : IMembershipValidationPort
{
    private readonly GetActiveMembershipQueryHandler _activeMembership;
    private readonly GetClientMembershipsQueryHandler _clientMemberships;
    private readonly StudioTime _studioTime;
    private readonly ISlotFormatLookup _slotFormat;

    public MembershipValidationAdapter(
        GetActiveMembershipQueryHandler activeMembership,
        GetClientMembershipsQueryHandler clientMemberships,
        StudioTime studioTime,
        ISlotFormatLookup slotFormat)
    {
        _activeMembership = activeMembership;
        _clientMemberships = clientMemberships;
        _studioTime = studioTime;
        _slotFormat = slotFormat;
    }

    public async Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, Guid slotId, CancellationToken cancellationToken)
    {
        if (membershipId is null) return true;

        var membership = await _activeMembership.HandleAsync(
            new GetActiveMembershipQuery(
                tenantId, new MembershipId(membershipId.Value), DateOnly.FromDateTime(_studioTime.Today)),
            cancellationToken).ConfigureAwait(false);

        if (membership is null)
            throw new InvalidOperationException("membership.expired");

        // #6812 — the backstop behind UsableMembershipLookup's selection: a membership id can also arrive
        // from a caller that chose it some other way, and the plan's term was copied onto the membership
        // precisely so this check needs no plan lookup. Refuses rather than falling back to pay-per-class —
        // the caller named this membership, and silently charging instead would be a different booking.
        // #7409 — the same test over the whole set of areas: refuses a class none of the plan's areas covers.
        var areas = await _slotFormat.AreasAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        if (!PlanScopes.Covers(membership.Scope, areas))
            throw new InvalidOperationException(
                areas.HasFlag(PlanScope.Individual)
                    ? DomainErrorCodes.Membership.DoesNotCoverIndividualSession
                    : DomainErrorCodes.Membership.DoesNotCoverClass);

        // #3096 — the visits check that stood here is GONE, not repaired.
        //
        // `GetActiveMembershipQuery` returns a membership only when `Membership.IsValidOn` says so, and
        // that already reads `(IsUnlimited || RemainingVisits > 0)`. So a non-null answer here means the
        // domain has ALREADY ruled the membership usable today. The old line —
        // `if (RemainingVisits <= 0) throw` — could therefore never fire for a counted membership (it got
        // past IsValidOn precisely because visits remained) and fired ALWAYS for an unlimited one, which
        // carries RemainingVisits = 0 by construction (Membership.cs:135). It did not gate; it only ever
        // refused the one case it was wrong about.
        //
        // It never showed, because it was never reached: no caller passed a membership id, so this method
        // returned at the null check above for every booking ever made (#3093). Making the gate reachable
        // is what exposed it — an unreachable gate is not merely absent protection, it also HIDES its own
        // defects until the day it is switched on.
        //
        // Patching it to `!IsUnlimited && RemainingVisits <= 0` would leave it dead in every case AND keep
        // eligibility stated in two places, which is the split that lets the next reader derive it
        // differently. Eligibility is the aggregate's to decide.

        return true;
    }

    // #2638 — ELIGIBILITY, not validity. See IMembershipValidationPort for why the old name was the bug.
    public async Task<bool> IsEligibleForPromotionAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var result = await _clientMemberships.HandleAsync(
            new GetClientMembershipsQuery(
                tenantId, new MembershipClientId(clientId), PageRequest.Of(1, 100), DateOnly.FromDateTime(_studioTime.Today)),
            cancellationToken).ConfigureAwait(false);

        // No membership at all — pay-per-class. `ValidateForBookingAsync` above returns TRUE for a null
        // membershipId, so this person may walk up and book the class themselves. Promotion must not be
        // stricter than the front door: refusing them here means a studio that sells no memberships accepts
        // people onto a waitlist it can never promote anyone from.
        if (result.Items.Count == 0)
            return true;

        // They HAVE a membership. Now one must be usable today — a Suspended one, or one past ValidUntil, is
        // exactly the case this check was written for: the membership lapsed while they waited, so the seat
        // goes to the next person rather than to someone who cannot draw on it. Expiry is derived from the
        // date and never stored (#8655), so this asks the aggregate's IsValidOn, not Status.
        return result.Items.Any(m => m.IsValidToday == true);
    }
}
