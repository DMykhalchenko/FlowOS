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
    Task ConsumeVisitAsync(TenantId tenantId, Guid membershipId, Guid attendanceId, Guid bookingId, CancellationToken cancellationToken);
}
