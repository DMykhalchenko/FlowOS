using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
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

    public MembershipValidationAdapter(
        GetActiveMembershipQueryHandler activeMembership,
        GetClientMembershipsQueryHandler clientMemberships,
        StudioTime studioTime)
    {
        _activeMembership = activeMembership;
        _clientMemberships = clientMemberships;
        _studioTime = studioTime;
    }

    public async Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, CancellationToken cancellationToken)
    {
        if (membershipId is null) return true;

        var membership = await _activeMembership.HandleAsync(
            new GetActiveMembershipQuery(
                tenantId, new MembershipId(membershipId.Value), DateOnly.FromDateTime(_studioTime.Today)),
            cancellationToken).ConfigureAwait(false);

        if (membership is null)
            throw new InvalidOperationException("membership.expired");

        // Eligibility (T1d): an active, non-expired membership must still have a visit left to draw.
        if (membership.RemainingVisits <= 0)
            throw new InvalidOperationException("membership.no_visits_remaining");

        return true;
    }

    // #2638 — ELIGIBILITY, not validity. See IMembershipValidationPort for why the old name was the bug.
    public async Task<bool> IsEligibleForPromotionAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var result = await _clientMemberships.HandleAsync(
            new GetClientMembershipsQuery(tenantId, new MembershipClientId(clientId), PageRequest.Of(1, 100)),
            cancellationToken).ConfigureAwait(false);

        // No membership at all — pay-per-class. `ValidateForBookingAsync` above returns TRUE for a null
        // membershipId, so this person may walk up and book the class themselves. Promotion must not be
        // stricter than the front door: refusing them here means a studio that sells no memberships accepts
        // people onto a waitlist it can never promote anyone from.
        if (result.Items.Count == 0)
            return true;

        // They HAVE a membership. Now it must be Active — a Suspended or Expired one is exactly the case
        // this check was written for: the membership lapsed while they waited, so the seat goes to the next
        // person rather than to someone who cannot draw on it.
        return result.Items.Any(m => m.Status == "Active");
    }
}
