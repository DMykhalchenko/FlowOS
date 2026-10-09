// SPDX-License-Identifier: Apache-2.0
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

    private readonly IPointsAwardPort _points;
    private readonly IAchievementUnlockPort _achievements;

    public GamificationTriggerService(IPointsAwardPort points, IAchievementUnlockPort achievements)
    {
        _points = points;
        _achievements = achievements;
    }

    public async Task OnBookingCreatedAsync(TenantId tenantId, Guid clientId, Guid bookingId, CancellationToken cancellationToken)
    {
        var source = $"booking-created:{bookingId}";
        await _points.AwardAsync(tenantId, clientId, BookingCreatedPoints, source, "booking created", cancellationToken).ConfigureAwait(false);
        await _achievements.TryUnlockAsync(tenantId, clientId, AchievementType.FirstBooking, source, cancellationToken).ConfigureAwait(false);
    }

    // #5787 — OnAttendancePresentAsync removed: its only production caller (the POST /attendance
    // handler) was deleted in #5767, leaving it wired to nothing but its own unit test. Points/
    // achievements for attendance are not currently awarded by anything; AchievementType.FirstAttendance
    // stays (append-only enum, DEC/AGENTS.md rule) for whenever a real trigger is wired.
}
