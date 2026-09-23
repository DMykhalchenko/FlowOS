// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5989's two independent sections. The interesting behaviour a diagram cannot show: a studio-name lookup
/// failure degrades only the DECORATION, never the section's own evidence (same discipline
/// <c>NotificationsOperabilityAdminClient</c> already established), and the worker section is read straight
/// off the in-memory registry with no scope, computed against one "now" so staleness and silence agree.
/// </summary>
public sealed class IntegrationsOperabilityAdminClientTests
{
    [Fact]
    public async Task Failures_AFailedRead_IsUnknown_NotEmpty()
    {
        var integrations = Substitute.For<IPlatformAdminIntegrationRepository>();
        integrations.ListFailureGroupsAsync(default, default, default)
            .ReturnsForAnyArgs<IReadOnlyList<IntegrationFailureGroup>>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(integrations: integrations).GetFailuresAsync(CancellationToken.None);

        Assert.False(section.Known);
        Assert.Null(section.Value);
    }

    [Fact]
    public async Task Failures_NoGroups_IsKnown_AndEmpty()
    {
        var integrations = Substitute.For<IPlatformAdminIntegrationRepository>();
        integrations.ListFailureGroupsAsync(default, default, default)
            .ReturnsForAnyArgs(new List<IntegrationFailureGroup>());

        var section = await ClientWith(integrations: integrations).GetFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Empty(section.Value!);
    }

    [Fact]
    public async Task Failures_ResolvesTheStudioNameAsDecoration()
    {
        var tenantId = TenantId.New();
        var integrations = Substitute.For<IPlatformAdminIntegrationRepository>();
        integrations.ListFailureGroupsAsync(default, default, default).ReturnsForAnyArgs(
            new List<IntegrationFailureGroup> { new(tenantId.Value, ExternalProvider.Google, "token_refresh_failed", 3, DateTimeOffset.UtcNow) });
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(tenantId, default).ReturnsForAnyArgs(Tenant.Create(tenantId, "Йога-простір", "yoga-prostir"));

        var section = await ClientWith(integrations: integrations, tenants: tenants).GetFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Equal("Йога-простір", Assert.Single(section.Value!).StudioName);
    }

    [Fact]
    public async Task Failures_AFailedNameLookup_FallsBackToTheId_NeverFailsTheSection()
    {
        var tenantId = TenantId.New();
        var integrations = Substitute.For<IPlatformAdminIntegrationRepository>();
        integrations.ListFailureGroupsAsync(default, default, default).ReturnsForAnyArgs(
            new List<IntegrationFailureGroup> { new(tenantId.Value, ExternalProvider.Google, "token_refresh_failed", 3, DateTimeOffset.UtcNow) });
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(default, default).ReturnsForAnyArgs<Tenant?>(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(integrations: integrations, tenants: tenants).GetFailuresAsync(CancellationToken.None);

        Assert.True(section.Known);
        Assert.Null(Assert.Single(section.Value!).StudioName);
    }

    [Fact]
    public async Task Workers_AFailedRead_IsUnknown()
    {
        var registry = Substitute.For<IWorkerHeartbeatRegistry>();
        registry.Snapshot().Returns(_ => throw new InvalidOperationException("boom"));

        var section = await ClientWith(registry: registry).GetWorkerHeartbeatsAsync(CancellationToken.None);

        Assert.False(section.Known);
    }

    [Fact]
    public async Task Workers_ReflectsTheRegistrysSnapshot_AndComputesStalenessAgainstOneNow()
    {
        var now = DateTimeOffset.UtcNow;
        var clock = new FakeClock(now);
        var stale = new WorkerHeartbeat(
            "CalendarSyncRetryWorker", TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3),
            now.AddHours(-1), now.AddMinutes(-10), now.AddMinutes(-10), WorkerTickOutcome.Succeeded, null, 5, 0);
        var registry = Substitute.For<IWorkerHeartbeatRegistry>();
        registry.Snapshot().Returns(new List<WorkerHeartbeat> { stale });

        var section = await ClientWith(registry: registry, clock: clock).GetWorkerHeartbeatsAsync(CancellationToken.None);

        Assert.True(section.Known);
        var view = Assert.Single(section.Value!);
        Assert.Equal("CalendarSyncRetryWorker", view.Name);
        Assert.True(view.IsStale);
        Assert.Equal(TimeSpan.FromMinutes(10), view.SilenceFor);
    }

    private static IntegrationsOperabilityAdminClient ClientWith(
        IPlatformAdminIntegrationRepository? integrations = null,
        ITenantRepository? tenants = null,
        IWorkerHeartbeatRegistry? registry = null,
        TimeProvider? clock = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(integrations ?? Substitute.For<IPlatformAdminIntegrationRepository>());
        services.AddSingleton(tenants ?? Substitute.For<ITenantRepository>());
        services.AddScoped<ListIntegrationFailuresForOperatorHandler>();
        var provider = services.BuildServiceProvider();
        return new IntegrationsOperabilityAdminClient(
            provider.GetRequiredService<IServiceScopeFactory>(),
            registry ?? Substitute.For<IWorkerHeartbeatRegistry>(),
            clock ?? TimeProvider.System,
            NullLogger<IntegrationsOperabilityAdminClient>.Instance);
    }

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
