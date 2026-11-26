// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#7553 / D34-O1 — the two counts only «Потребує уваги» needs: failures of the last day, and suspended spaces.</summary>
public sealed class PlatformAttentionClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DeliveryFailures_AreTheFinalFailuresOfTheLastDay()
    {
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.CountDeliveryOutcomesAsync(default, default, default)
            .ReturnsForAnyArgs(new NotificationDeliveryOutcomes(500, 7));

        var section = await ClientWith(notifications: notifications).GetDeliveryFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Equal(7, section.Value);
        await notifications.Received(1).CountDeliveryOutcomesAsync(Now.AddDays(-1), Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeliveryFailures_AFailedRead_IsUnknown_NotZero()
    {
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.CountDeliveryOutcomesAsync(default, default, default)
            .ReturnsForAnyArgs<NotificationDeliveryOutcomes>(_ => throw new InvalidOperationException("db"));

        var section = await ClientWith(notifications: notifications).GetDeliveryFailuresAsync(CancellationToken.None);

        Assert.False(section.Known);
    }

    [Fact]
    public async Task SuspendedSpaces_AreCountedFromTheStatusCounts_AndAbsentIsAKnownZero()
    {
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        studios.CountByStatusAsync(default).ReturnsForAnyArgs(
            new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 96, [TenantStatus.Suspended] = 3 });

        var section = await ClientWith(studios: studios).GetSuspendedSpacesAsync(CancellationToken.None);

        Assert.Equal(3, section.Value);

        studios.CountByStatusAsync(default).ReturnsForAnyArgs(new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 96 });
        var none = await ClientWith(studios: studios).GetSuspendedSpacesAsync(CancellationToken.None);

        Assert.True(none.Known);
        Assert.Equal(0, none.Value);
    }

    private static PlatformAttentionClient ClientWith(
        IPlatformAdminNotificationRepository? notifications = null, IPlatformAdminStudioRepository? studios = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(notifications ?? Substitute.For<IPlatformAdminNotificationRepository>());
        services.AddSingleton(studios ?? Substitute.For<IPlatformAdminStudioRepository>());
        services.AddScoped<GetNotificationDeliveryOutcomesForOperatorHandler>();
        services.AddScoped<GetStudioStatusCountsQueryHandler>();
        var provider = services.BuildServiceProvider();
        return new PlatformAttentionClient(
            provider.GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now), NullLogger<PlatformAttentionClient>.Instance);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
