// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Adapters;

/// <summary>
/// Bridges the Attendance module's IMembershipConsumePort to the Memberships module.
/// Lives in the web host — the only layer that may reference both modules.
/// </summary>
internal sealed class MembershipConsumeAdapter : IMembershipConsumePort
{
    private readonly ConsumeVisitHandler _handler;
    private readonly StudioTime _studioTime;

    public MembershipConsumeAdapter(ConsumeVisitHandler handler, StudioTime studioTime)
    {
        _handler = handler;
        _studioTime = studioTime;
    }

    public Task ConsumeVisitAsync(TenantId tenantId, Guid membershipId, Guid attendanceId, Guid bookingId, Guid? clientId, DateTimeOffset classEndedAt, CancellationToken cancellationToken)
        => _handler.HandleAsync(
            new ConsumeVisitCommand(
                tenantId, new MembershipId(membershipId), attendanceId, bookingId,
                DateOnly.FromDateTime(_studioTime.ToDisplay(classEndedAt).Date),
                clientId is { } client ? new MembershipClientId(client) : null),
            cancellationToken);
}
