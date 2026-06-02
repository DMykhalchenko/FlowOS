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
    private readonly GetActiveMembershipQueryHandler _handler;

    public MembershipValidationAdapter(GetActiveMembershipQueryHandler handler)
        => _handler = handler;

    public async Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, CancellationToken cancellationToken)
    {
        if (membershipId is null) return true;

        var membership = await _handler.HandleAsync(
            new GetActiveMembershipQuery(tenantId, new MembershipId(membershipId.Value)),
            cancellationToken).ConfigureAwait(false);

        if (membership is null)
            throw new InvalidOperationException("membership.expired");

        return true;
    }
}
