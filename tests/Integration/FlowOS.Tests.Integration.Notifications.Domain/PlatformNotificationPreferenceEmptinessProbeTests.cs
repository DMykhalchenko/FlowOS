// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
public sealed class PlatformNotificationPreferenceEmptinessProbeTests
{
    private static NotificationsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoSetAPreference()
    {
        var actorId = PlatformActorId.New();
        using var db = CreateDb();
        db.PlatformNotificationPreferences.Add(PlatformNotificationPreference.Create(
            actorId, "collaboration.invited", NotificationChannel.Email, isEnabled: false, isMandatory: false));
        await db.SaveChangesAsync();

        var answer = await new PlatformNotificationPreferenceEmptinessProbe(db).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoPreferenceSet()
    {
        using var db = CreateDb();

        var answer = await new PlatformNotificationPreferenceEmptinessProbe(db).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
