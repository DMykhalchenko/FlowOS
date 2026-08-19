// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Web.Gamification;

/// <summary>
/// Host-level seam that fires gamification side effects (points + first-* achievements)
/// after a booking/attendance operation succeeds. Lives in the web host — the only layer
/// that may reference both the originating module and the Gamification context — so other
/// modules never depend on Gamification directly. All awards are idempotent per source.
/// </summary>
internal sealed class GamificationTriggerService
{
    private const int BookingCreatedPoints = 10;
    private const int AttendancePresentPoints = 20;

    private readonly IPointsAwardPort _points;
    private readonly IAchievementUnlockPort _achievements;
    private readonly IProEntitlementQuery _entitlement;

    public GamificationTriggerService(IPointsAwardPort points, IAchievementUnlockPort achievements, IProEntitlementQuery entitlement)
    {
        _points = points;
        _achievements = achievements;
        _entitlement = entitlement;
    }

    public async Task OnBookingCreatedAsync(TenantId tenantId, Guid clientId, Guid bookingId, CancellationToken cancellationToken)
    {
        // #3182 — Gamification is a Pro feature: a non-Pro studio accrues NOTHING. Gating the accrual here,
        // not just the read surfaces, is the point — this trigger is the back door that would otherwise
        // award points a non-Pro tenant should never earn (guards-that-decide-nothing: the read gate alone
        // would leave data building up behind it).
        if (!await _entitlement.IsProAsync(tenantId, cancellationToken).ConfigureAwait(false))
            return;

        var source = $"booking-created:{bookingId}";
        await _points.AwardAsync(tenantId, clientId, BookingCreatedPoints, source, "booking created", cancellationToken).ConfigureAwait(false);
        await _achievements.TryUnlockAsync(tenantId, clientId, AchievementType.FirstBooking, source, cancellationToken).ConfigureAwait(false);
    }

    public async Task OnAttendancePresentAsync(TenantId tenantId, Guid clientId, Guid bookingId, CancellationToken cancellationToken)
    {
        if (!await _entitlement.IsProAsync(tenantId, cancellationToken).ConfigureAwait(false))
            return;

        var source = $"attendance-present:{bookingId}";
        await _points.AwardAsync(tenantId, clientId, AttendancePresentPoints, source, "attendance present", cancellationToken).ConfigureAwait(false);
        await _achievements.TryUnlockAsync(tenantId, clientId, AchievementType.FirstAttendance, source, cancellationToken).ConfigureAwait(false);
    }
}
