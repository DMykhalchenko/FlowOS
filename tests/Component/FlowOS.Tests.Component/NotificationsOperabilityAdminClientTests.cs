// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5988's two independent sections. The interesting behaviour a diagram cannot show: a studio-name lookup
/// failure degrades only the DECORATION, never the section's own evidence (same discipline
/// <c>OperatorAuditAdminClient.TryResolveStudiosAsync</c> already established).
/// </summary>
public sealed class NotificationsOperabilityAdminClientTests
{
    [Fact]
    public async Task Failures_AFailedRead_IsUnknown_NotEmpty()
    {
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.ListFailureGroupsAsync(default, default, default)
            .ReturnsForAnyArgs<IReadOnlyList<NotificationFailureGroup>>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(notifications: notifications).GetFailuresAsync(CancellationToken.None);

        Assert.False(section.Known);
        Assert.Null(section.Value);
    }

    [Fact]
    public async Task Failures_NoGroups_IsKnown_AndEmpty()
    {
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.ListFailureGroupsAsync(default, default, default)
            .ReturnsForAnyArgs(new List<NotificationFailureGroup>());

        var section = await ClientWith(notifications: notifications).GetFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Empty(section.Value!);
    }

    [Fact]
    public async Task Failures_ResolvesTheStudioNameAsDecoration()
    {
        var tenantId = TenantId.New();
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.ListFailureGroupsAsync(default, default, default).ReturnsForAnyArgs(
            new List<NotificationFailureGroup> { new(tenantId.Value, NotificationChannel.Telegram, "chat_not_found", 3, DateTimeOffset.UtcNow) });
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(tenantId, default).ReturnsForAnyArgs(Tenant.Create(tenantId, "Йога-простір", "yoga-prostir"));

        var section = await ClientWith(notifications: notifications, tenants: tenants).GetFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Equal("Йога-простір", Assert.Single(section.Value!).StudioName);
    }

    [Fact]
    public async Task Failures_AFailedNameLookup_FallsBackToTheId_NeverFailsTheSection()
    {
        var tenantId = TenantId.New();
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.ListFailureGroupsAsync(default, default, default).ReturnsForAnyArgs(
            new List<NotificationFailureGroup> { new(tenantId.Value, NotificationChannel.Telegram, "chat_not_found", 3, DateTimeOffset.UtcNow) });
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(default, default).ReturnsForAnyArgs<Tenant?>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(notifications: notifications, tenants: tenants).GetFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Null(Assert.Single(section.Value!).StudioName);
    }

    [Fact]
    public async Task Sms_AFailedRead_IsUnknown()
    {
        var sms = Substitute.For<IPlatformAdminSmsRepository>();
        sms.CountIssuedAsync(default, default, default).ReturnsForAnyArgs<int>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(sms: sms).GetSmsIssuedCountAsync(CancellationToken.None);

        Assert.False(section.Known);
    }

    [Fact]
    public async Task Sms_ReturnsTheIssuedCount_IncludingZero()
    {
        var sms = Substitute.For<IPlatformAdminSmsRepository>();
        sms.CountIssuedAsync(default, default, default).ReturnsForAnyArgs(0);

        var section = await ClientWith(sms: sms).GetSmsIssuedCountAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Equal(0, section.Value);
    }

    // #11449 — as the integrations list: studios of one name and one count keep their own rows, ordered by tenant then by the failure.
    [Fact]
    public async Task Failures_OfTwoStudiosOfOneName_AndOneCount_ReadByTenantThenByTheFailure()
    {
        var ids = new[] { TenantId.New(), TenantId.New() }.OrderBy(t => t.Value).ToArray();
        var (first, second) = (ids[0], ids[1]);
        var notifications = Substitute.For<IPlatformAdminNotificationRepository>();
        notifications.ListFailureGroupsAsync(default, default, default).ReturnsForAnyArgs(new List<NotificationFailureGroup>
        {
            new(second.Value, NotificationChannel.Telegram, "b_code", 3, new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero)),
            new(first.Value, NotificationChannel.Telegram, "z_code", 3, new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero)),
            new(first.Value, NotificationChannel.Telegram, "a_code", 3, new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero)),
        });
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(default, default).ReturnsForAnyArgs(call => Tenant.Create(call.Arg<TenantId>(), "Студія", $"studio-{Guid.NewGuid():N}"));

        var section = await ClientWith(notifications: notifications, tenants: tenants).GetFailuresAsync(CancellationToken.None);

        Assert.Equal(
            [(first.Value, "a_code"), (first.Value, "z_code"), (second.Value, "b_code")],
            section.Value!.Select(v => (v.TenantId, v.FailureCode)));
    }

    private static NotificationsOperabilityAdminClient ClientWith(
        IPlatformAdminNotificationRepository? notifications = null,
        IPlatformAdminSmsRepository? sms = null,
        ITenantRepository? tenants = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(notifications ?? Substitute.For<IPlatformAdminNotificationRepository>());
        services.AddSingleton(sms ?? Substitute.For<IPlatformAdminSmsRepository>());
        services.AddSingleton(tenants ?? Substitute.For<ITenantRepository>());
        services.AddScoped<ListFailedNotificationsForOperatorHandler>();
        services.AddScoped<GetSmsSpendForOperatorHandler>();
        var provider = services.BuildServiceProvider();
        return new NotificationsOperabilityAdminClient(
            provider.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<NotificationsOperabilityAdminClient>.Instance);
    }
}
