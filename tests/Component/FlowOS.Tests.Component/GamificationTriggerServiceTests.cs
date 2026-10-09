using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Web.Gamification;
using Xunit;

namespace FlowOS.Tests.Component;

// #6960 — gamification is free: the trigger accrues points and the first-booking achievement for every
// studio, with no entitlement read in the way.
public sealed class GamificationTriggerServiceTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly Guid Booking = Guid.NewGuid();

    [Fact]
    public async Task A_Booking_Accrues_Points_And_The_FirstBooking_Achievement()
    {
        var points = new RecordingPoints();
        var achievements = new RecordingAchievements();
        var trigger = new GamificationTriggerService(points, achievements);

        await trigger.OnBookingCreatedAsync(Tenant, Client, Booking, CancellationToken.None);

        Assert.Equal(1, points.Awards);
        Assert.Equal(1, achievements.Unlocks);
    }

    private sealed class RecordingPoints : IPointsAwardPort
    {
        public int Awards { get; private set; }
        public Task AwardAsync(TenantId tenantId, Guid clientId, int points, string source, string reason, CancellationToken cancellationToken)
        {
            Awards++;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingAchievements : IAchievementUnlockPort
    {
        public int Unlocks { get; private set; }
        public Task TryUnlockAsync(TenantId tenantId, Guid clientId, AchievementType type, string source, CancellationToken cancellationToken)
        {
            Unlocks++;
            return Task.CompletedTask;
        }
    }
}
