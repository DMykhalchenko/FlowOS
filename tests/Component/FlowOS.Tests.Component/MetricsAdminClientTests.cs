// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Analytics;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5990's four independent sections. The interesting behaviour a diagram cannot show: the payment funnel
/// is refused BEFORE the rollup is ever read (not merely hidden by the page), and a never-projected rollup
/// reads unknown, not a fabricated zero.
/// </summary>
public sealed class MetricsAdminClientTests
{
    private static readonly ClaimsPrincipal AnyUser = new(new ClaimsIdentity());

    [Fact]
    public async Task StudioCounts_MapTheRepositoryDictionary()
    {
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        studios.CountByStatusAsync(default).ReturnsForAnyArgs(
            new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 3, [TenantStatus.Suspended] = 1 });

        var section = await ClientWith(studios: studios).GetStudioCountsAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Ok, section.Access);
        Assert.Equal(3, section.Value![TenantStatus.Active]);
        Assert.Equal(0, section.Value!.GetValueOrDefault(TenantStatus.Deactivated));
    }

    [Fact]
    public async Task StudioCounts_AFailedRead_IsUnknown_NotZero()
    {
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        studios.CountByStatusAsync(default).ReturnsForAnyArgs<IReadOnlyDictionary<TenantStatus, int>>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(studios: studios).GetStudioCountsAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Unknown, section.Access);
        Assert.Null(section.Value);
    }

    [Fact]
    public async Task SubscriptionCounts_MapTheRepositoryDictionary()
    {
        var subs = Substitute.For<ISubscriptionRepository>();
        subs.CountByStatusAsync(default).ReturnsForAnyArgs(
            new Dictionary<SubscriptionStatus, int> { [SubscriptionStatus.Trialing] = 5 });

        var section = await ClientWith(subscriptions: subs).GetSubscriptionCountsAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Ok, section.Access);
        Assert.Equal(5, section.Value![SubscriptionStatus.Trialing]);
    }

    [Fact]
    public async Task Signups_AFailedRead_IsUnknown_NotZero()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadAsync(default, default, default!, default).ReturnsForAnyArgs<PlatformMetricsAnalyticsReading>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(reader: reader).GetSignupsAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Unknown, section.Access);
    }

    /// <summary>
    /// The projector has never run: every rollup count would be a true zero over an unprojected window,
    /// indistinguishable from "nothing happened" — this must read unknown, never a fabricated 0 (spec →
    /// *Freshness*).
    /// </summary>
    [Fact]
    public async Task Signups_ANeverProjectedRollup_IsUnknown_NotZero()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadAsync(default, default, default!, default).ReturnsForAnyArgs(
            new PlatformMetricsAnalyticsReading(0, 0, 0, 0, 0, ProjectionUpdatedAtUtc: null));

        var section = await ClientWith(reader: reader).GetSignupsAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Unknown, section.Access);
    }

    [Fact]
    public async Task Signups_AKnownReading_CarriesTheProjectionTimestamp()
    {
        var stamp = DateTimeOffset.UtcNow;
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadAsync(default, default, default!, default).ReturnsForAnyArgs(
            new PlatformMetricsAnalyticsReading(41, 0, 0, 0, 0, stamp));

        var section = await ClientWith(reader: reader).GetSignupsAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Ok, section.Access);
        Assert.Equal(41, section.Value);
        Assert.Equal(stamp, section.ProjectionUpdatedAtUtc);
    }

    /// <summary>
    /// The Admin gate. A Support/Operator caller must never cause the rollup to be read at all — the
    /// reader is never asked, which this proves by never stubbing it a return and instead failing if
    /// called.
    /// </summary>
    [Fact]
    public async Task Funnel_ASupportCaller_IsForbidden_AndTheReaderIsNeverCalled()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadAsync(default, default, default!, default)
            .ReturnsForAnyArgs<PlatformMetricsAnalyticsReading>(_ => throw new InvalidOperationException("the reader must not be called for a non-admin caller"));
        var roles = Substitute.For<IPlatformRoleGate>();
        roles.IsAtLeastAdminAsync(AnyUser).Returns(false);

        var section = await ClientWith(reader: reader, roles: roles)
            .GetPaymentFunnelAsync(AnyUser, CancellationToken.None);

        Assert.Equal(MetricAccess.Forbidden, section.Access);
        Assert.Null(section.Value);
        await reader.DidNotReceiveWithAnyArgs().ReadAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Funnel_AnAdminCaller_ReceivesTheFunnelCounts()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadAsync(default, default, default!, default).ReturnsForAnyArgs(
            new PlatformMetricsAnalyticsReading(0, 10, 7, 2, 1, DateTimeOffset.UtcNow));
        var roles = Substitute.For<IPlatformRoleGate>();
        roles.IsAtLeastAdminAsync(AnyUser).Returns(true);

        var section = await ClientWith(reader: reader, roles: roles)
            .GetPaymentFunnelAsync(AnyUser, CancellationToken.None);

        Assert.Equal(MetricAccess.Ok, section.Access);
        Assert.Equal(new PaymentFunnelCounts(10, 7, 2, 1), section.Value);
    }

    [Fact]
    public async Task Funnel_AnAdminCaller_ANeverProjectedRollup_IsUnknown()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadAsync(default, default, default!, default).ReturnsForAnyArgs(
            new PlatformMetricsAnalyticsReading(0, 0, 0, 0, 0, ProjectionUpdatedAtUtc: null));
        var roles = Substitute.For<IPlatformRoleGate>();
        roles.IsAtLeastAdminAsync(AnyUser).Returns(true);

        var section = await ClientWith(reader: reader, roles: roles)
            .GetPaymentFunnelAsync(AnyUser, CancellationToken.None);

        Assert.Equal(MetricAccess.Unknown, section.Access);
    }

    [Fact]
    public async Task ByCity_NeverProjected_IsUnknown_AndReadsNoStudio()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadByTenantAsync(default, default, default!, default).ReturnsForAnyArgs(new TenantEventCounts(new Dictionary<Guid, long>(), null));
        var studios = Substitute.For<IPlatformAdminStudioRepository>();

        var section = await ClientWith(studios: studios, reader: reader).GetByCityAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Unknown, section.Access);
        await studios.DidNotReceiveWithAnyArgs().ListActiveLocalitiesAsync(default);
    }

    [Fact]
    public async Task ByCity_AFailedRead_IsUnknown_NotAnEmptyTable()
    {
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadByTenantAsync(default, default, default!, default).ReturnsForAnyArgs<TenantEventCounts>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(reader: reader).GetByCityAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Unknown, section.Access);
        Assert.Null(section.Value);
    }

    [Fact]
    public async Task ByCity_ReadsTheBookingEventOverTheLastSevenDays_AndFoldsPerCity()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var cities = new KyivOnly();
        var studios = Substitute.For<IPlatformAdminStudioRepository>();
        studios.ListActiveLocalitiesAsync(default).ReturnsForAnyArgs(ids.Select(i => new ActiveStudioLocality(i, "Київ")).ToList());
        var reader = Substitute.For<IPlatformMetricsAnalyticsReader>();
        reader.ReadByTenantAsync(default, default, default!, default).ReturnsForAnyArgs(
            new TenantEventCounts(new Dictionary<Guid, long> { [ids[0]] = 4, [ids[1]] = 1 }, new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero)));
        var subs = Substitute.For<ISubscriptionRepository>();
        subs.ListForStudiosAsync(default).ReturnsForAnyArgs([]);

        var section = await ClientWith(studios: studios, subscriptions: subs, reader: reader, cities: cities).GetByCityAsync(CancellationToken.None);

        Assert.Equal(MetricAccess.Ok, section.Access);
        var row = Assert.Single(section.Value!);
        Assert.Equal(3, row.Spaces);
        Assert.Equal(5, row.Bookings);
        await reader.Received(1).ReadByTenantAsync(
            Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(),
            typeof(FlowOS.Modules.Booking.Domain.Events.BookingCreated).FullName!, Arg.Any<CancellationToken>());
    }

    private static MetricsAdminClient ClientWith(
        IPlatformAdminStudioRepository? studios = null,
        ISubscriptionRepository? subscriptions = null,
        IPlatformMetricsAnalyticsReader? reader = null,
        IPlatformRoleGate? roles = null,
        FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference? cities = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(studios ?? Substitute.For<IPlatformAdminStudioRepository>());
        services.AddSingleton(subscriptions ?? Substitute.For<ISubscriptionRepository>());
        services.AddSingleton(reader ?? Substitute.For<IPlatformMetricsAnalyticsReader>());
        services.AddScoped<GetStudioStatusCountsQueryHandler>();
        services.AddScoped<GetSubscriptionStatusCountsQueryHandler>();
        services.AddSingleton(cities ?? Substitute.For<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>());
        services.AddSingleton<TimeProvider>(new FixedClock());
        services.AddScoped<GetMetricsByCityQueryHandler>();
        var provider = services.BuildServiceProvider();
        return new MetricsAdminClient(
            provider.GetRequiredService<IServiceScopeFactory>(),
            roles ?? Substitute.For<IPlatformRoleGate>(),
            TimeProvider.System,
            NullLogger<MetricsAdminClient>.Instance);
    }

    private sealed class KyivOnly : FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference
    {
        private static readonly FlowOS.BuildingBlocks.Domain.Catalogue.City Kyiv = new("kyiv", "Київ", "у Києві", []);

        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Catalogue.City> All { get; } = [Kyiv];

        public bool TryGetBySlug(string slug, out FlowOS.BuildingBlocks.Domain.Catalogue.City city) { city = Kyiv; return slug == "kyiv"; }

        public bool TryResolveLocality(string? locality, out FlowOS.BuildingBlocks.Domain.Catalogue.City city) { city = Kyiv; return locality == "Київ"; }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    }
}
