// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Application.Queries;

/// <summary>
/// Port interface that lets the Attendance module trigger a membership visit
/// consumption without depending on the Memberships module directly.
/// </summary>
public interface IMembershipConsumePort
{
    /// <summary>
    /// Consumes one visit from the membership for the given attendance.
    /// No-ops when membershipId is null.
    /// </summary>
    /// <param name="classEndedAt">
    /// #8656 — when the class the visit pays for ended. The visit is drawn against the studio day of THIS instant,
    /// never the day the draw happens to run: the timeout seal runs 25 hours after the class, so a class held on a
    /// membership's last valid day is always sealed on a later one.
    /// </param>
    /// <param name="clientId">DEC-451 — whose attendance it is, when a booking names them; null for a walk-in.</param>
    Task ConsumeVisitAsync(TenantId tenantId, Guid membershipId, Guid attendanceId, Guid bookingId, Guid? clientId, DateTimeOffset classEndedAt, CancellationToken cancellationToken);
}
