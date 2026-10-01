// SPDX-License-Identifier: Apache-2.0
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
    ///
    /// <para>#6812 — <paramref name="slotId"/> is how the adapter learns whether this is an individual
    /// session, which only a membership that covers them may pay for. It is the slot, not a flag, so the
    /// answer is resolved server-side rather than reported by the caller.</para>
    /// </summary>
    Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, Guid slotId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether this client may be promoted from a waitlist. A false result SKIPS the entry (it is not
    /// removed) and the seat goes to the next person.
    ///
    /// It was called <c>IsMembershipValidAsync</c>, and the name is what hid the bug (#2638): a client with
    /// NO membership has no membership to be "valid", so the honest answer to that question was false — and
    /// a studio whose clients pay per class could never promote anyone from its queue, ever. Meanwhile
    /// <see cref="ValidateForBookingAsync"/> opens with <c>if (membershipId is null) return true;</c>: the
    /// platform lets that same person BOOK the class directly. Two doors, two rules, and the stricter one
    /// on the door nobody can see.
    ///
    /// The rule is therefore about ELIGIBILITY, not validity: no membership → eligible (they pay per class,
    /// exactly as they would booking directly). A membership that is Suspended or Expired → skipped, which
    /// is the case the flag was written for and is unchanged.
    /// </summary>
    Task<bool> IsEligibleForPromotionAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
}
