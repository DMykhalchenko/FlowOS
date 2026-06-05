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

    /// <summary>
    /// Returns true when the client has any active, non-expired membership.
    /// Used during waitlist promotion — a false result causes the entry to be skipped, not removed.
    /// </summary>
    Task<bool> IsMembershipValidAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
}
