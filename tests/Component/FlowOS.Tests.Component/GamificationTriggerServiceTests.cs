using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Web.Gamification;
using Xunit;

namespace FlowOS.Tests.Component;

// #3182 — the accrual back door. Gamification is a Pro feature, so a non-Pro studio must earn NOTHING: the
// trigger is where points/achievements are actually written, and gating only the read surfaces would let
// them pile up behind an empty cell. So the gate lives here, on the write.
public sealed class GamificationTriggerServiceTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly Guid Booking = Guid.NewGuid();

    [Fact]
    public async Task A_NonPro_Studio_Accrues_No_Points_Or_Achievements_On_Booking()
    {
        var points = new RecordingPoints();
        var achievements = new RecordingAchievements();
        var trigger = new GamificationTriggerService(points, achievements, new FakeProEntitlement(false));

        await trigger.OnBookingCreatedAsync(Tenant, Client, Booking, CancellationToken.None);
        await trigger.OnAttendancePresentAsync(Tenant, Client, Booking, CancellationToken.None);

        Assert.Equal(0, points.Awards);
        Assert.Equal(0, achievements.Unlocks);
    }

    [Fact]
    public async Task A_Pro_Studio_Accrues_As_Before()
    {
        var points = new RecordingPoints();
        var achievements = new RecordingAchievements();
        var trigger = new GamificationTriggerService(points, achievements, new FakeProEntitlement(true));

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

    private sealed class FakeProEntitlement : IProEntitlementQuery
    {
        private readonly bool _isPro;
        public FakeProEntitlement(bool isPro) => _isPro = isPro;
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(_isPro);
        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(_isPro);
        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
