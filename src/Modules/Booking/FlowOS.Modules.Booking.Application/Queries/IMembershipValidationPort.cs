using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Booking.Application.Queries;

/// <summary>
/// Port interface that lets the Booking module validate a membership
/// without taking a direct dependency on the Memberships module.
/// The web host wires the concrete adapter.
/// </summary>
public interface IMembershipValidationPort
{
    /// <summary>
    /// Returns true if the membership is active, not expired, and has remaining visits.
    /// Throws a domain error if the membership is found but invalid.
    /// Returns true when membershipId is null (membership gate disabled).
    /// </summary>
    Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, CancellationToken cancellationToken);
}
