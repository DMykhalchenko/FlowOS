using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Bridges the Booking module's IMembershipValidationPort to the Memberships module.
/// Lives in the web host — the only layer that may reference both modules.
/// </summary>
internal sealed class MembershipValidationAdapter : IMembershipValidationPort
{
    private readonly GetActiveMembershipQueryHandler _activeMembership;
    private readonly GetClientMembershipsQueryHandler _clientMemberships;

    public MembershipValidationAdapter(
        GetActiveMembershipQueryHandler activeMembership,
        GetClientMembershipsQueryHandler clientMemberships)
    {
        _activeMembership = activeMembership;
        _clientMemberships = clientMemberships;
    }

    public async Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, CancellationToken cancellationToken)
    {
        if (membershipId is null) return true;

        var membership = await _activeMembership.HandleAsync(
            new GetActiveMembershipQuery(tenantId, new MembershipId(membershipId.Value)),
            cancellationToken).ConfigureAwait(false);

        if (membership is null)
            throw new InvalidOperationException("membership.expired");

        // Eligibility (T1d): an active, non-expired membership must still have a visit left to draw.
        if (membership.RemainingVisits <= 0)
            throw new InvalidOperationException("membership.no_visits_remaining");

        return true;
    }

    public async Task<bool> IsMembershipValidAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var result = await _clientMemberships.HandleAsync(
            new GetClientMembershipsQuery(tenantId, new MembershipClientId(clientId), new PageRequest(0, 10)),
            cancellationToken).ConfigureAwait(false);

        return result.Items.Any(m => m.Status == "Active");
    }
}
