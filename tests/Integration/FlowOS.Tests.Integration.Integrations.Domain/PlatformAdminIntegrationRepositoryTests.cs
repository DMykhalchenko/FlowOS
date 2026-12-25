// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

/// <summary>
/// #6027 — the operator's cross-tenant integrations read against a real database. A fake repository cannot fail on
/// a value-converted <c>TenantId</c> predicate, on the grouped projections, or show that one studio's failure is
/// never reported against another's.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(IntegrationsPostgresCollection.Name)]
public sealed class PlatformAdminIntegrationRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"int_admin_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IntegrationsDbContext Db() =>
        new(new DbContextOptionsBuilder<IntegrationsDbContext>().UseNpgsql(_connectionString).Options);

    private async Task SaveAsync(params object[] entities)
    {
        await using var db = Db();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    private static ExternalAccount Account(TenantId tenant, ExternalProvider provider, ExternalCapability capability, bool revoked = false)
    {
        var account = ExternalAccount.Connect(
            tenant, provider, capability, "provider-account-secret-ref", "cipher-access", "cipher-refresh", null, Guid.NewGuid(), Now);
        if (revoked)
            account.Revoke(Now.AddDays(1));
        return account;
    }

    private async Task<IReadOnlyList<Modules.Integrations.Application.PlatformAdmin.StudioIntegration>> ReadAsync(TenantId tenant)
    {
        await using var db = Db();
        return await new PlatformAdminIntegrationRepository(db).ListForStudioAsync(tenant.Value, default);
    }

    [Fact]
    public async Task ListForStudio_ReturnsOnlyThatStudiosIntegrations_WithConnectedState_AndNoFailureWhenNoneWasRecorded()
    {
        var studio = TenantId.New();
        var other = TenantId.New();
        await SaveAsync(
            Account(studio, ExternalProvider.Google, ExternalCapability.CalendarSync),
            Account(studio, ExternalProvider.Meta, ExternalCapability.Messaging, revoked: true),
            Account(other, ExternalProvider.Google, ExternalCapability.Analytics));

        var rows = await ReadAsync(studio);

        Assert.Equal(2, rows.Count);
        var google = Assert.Single(rows, r => r.Provider == ExternalProvider.Google);
        Assert.Equal(ExternalCapability.CalendarSync, google.Capability);
        Assert.True(google.IsConnected);
        Assert.Equal(Now, google.ConnectedAtUtc);
        Assert.Null(google.LastFailureAtUtc);
        var meta = Assert.Single(rows, r => r.Provider == ExternalProvider.Meta);
        Assert.False(meta.IsConnected);
        Assert.Null(meta.ConnectedAtUtc);
        Assert.Null(meta.LastFailureAtUtc);
    }

    [Fact]
    public async Task ListForStudio_ReportsTheLatestLoggedFailure_AndIgnoresSuccessfulEvents()
    {
        var studio = TenantId.New();
        await SaveAsync(
            Account(studio, ExternalProvider.Google, ExternalCapability.CalendarSync),
            IntegrationEventLog.Create(studio, ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_expired", "x", Now.AddHours(1)),
            IntegrationEventLog.Create(studio, ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_invalid", "x", Now.AddHours(3)),
            IntegrationEventLog.Create(studio, ExternalProvider.Google, ExternalCapability.CalendarSync, "connected", null, null, null, Now.AddHours(9)));

        var row = Assert.Single(await ReadAsync(studio));

        Assert.Equal(Now.AddHours(3), row.LastFailureAtUtc);
    }

    [Fact]
    public async Task ListForStudio_AnIntegrationInErrorOrDegraded_ReportsWhenItGotThere_AndARecoveredOneReportsNone()
    {
        var studio = TenantId.New();
        var degraded = TenantIntegration.Create(studio, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        degraded.Activate(Now);
        degraded.MarkDegraded("google 503", Now.AddHours(2));
        var recovered = TenantIntegration.Create(studio, ExternalProvider.Meta, ExternalCapability.Messaging, Guid.NewGuid(), Now);
        recovered.Activate(Now);
        recovered.MarkDegraded("meta 500", Now.AddHours(1));
        recovered.MarkRecovered(Now.AddHours(2));
        await SaveAsync(degraded, recovered);

        var rows = await ReadAsync(studio);

        Assert.Equal(Now.AddHours(2), Assert.Single(rows, r => r.Provider == ExternalProvider.Google).LastFailureAtUtc);
        Assert.Null(Assert.Single(rows, r => r.Provider == ExternalProvider.Meta).LastFailureAtUtc);
    }

    [Fact]
    public async Task ListForStudio_AFailedOrAbandonedCalendarSync_ReportsItsLastAttempt_ASyncedOneDoesNot()
    {
        var studio = TenantId.New();
        var integration = TenantIntegration.Create(studio, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integration.Activate(Now);
        var failed = TenantCalendarSyncRecord.Create(studio, integration.Id, Guid.NewGuid(), Now);
        failed.MarkFailed("google 500", Now.AddHours(4));
        var synced = TenantCalendarSyncRecord.Create(studio, integration.Id, Guid.NewGuid(), Now);
        synced.MarkSynced("evt", Now.AddHours(8));
        await SaveAsync(integration, failed, synced);

        var row = Assert.Single(await ReadAsync(studio));

        Assert.Equal(Now.AddHours(4), row.LastFailureAtUtc);
    }

    [Fact]
    public async Task ListForStudio_NeverReportsAnotherStudiosFailure()
    {
        var studio = TenantId.New();
        var other = TenantId.New();
        await SaveAsync(
            Account(studio, ExternalProvider.Google, ExternalCapability.CalendarSync),
            IntegrationEventLog.Create(other, ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_invalid", "x", Now.AddHours(5)));

        Assert.Null(Assert.Single(await ReadAsync(studio)).LastFailureAtUtc);
    }

    [Fact]
    public async Task ListForStudio_ForAStudioWithNoIntegration_IsEmpty()
        => Assert.Empty(await ReadAsync(TenantId.New()));

    private async Task<IReadOnlyList<Modules.Integrations.Application.PlatformAdmin.IntegrationFailureGroup>> ReadFailureGroupsAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        await using var db = Db();
        return await new PlatformAdminIntegrationRepository(db).ListFailureGroupsAsync(fromUtc, toUtc, default);
    }

    // DEC-321 (#7585) — Google's row of the providers table: the newest logged event of the provider in any studio, and its failures since.
    [Fact]
    public async Task GetProviderActivity_TakesTheNewestEventOfThatProvider_AndItsFailuresInsideTheWindow()
    {
        await SaveAsync(
            IntegrationEventLog.Create(TenantId.New(), ExternalProvider.Google, ExternalCapability.CalendarSync, "connected", null, null, null, Now.AddHours(-1)),
            IntegrationEventLog.Create(TenantId.New(), ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_expired", "x", Now.AddHours(-3)),
            IntegrationEventLog.Create(TenantId.New(), ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_expired", "x", Now.AddHours(-30)),
            IntegrationEventLog.Create(TenantId.New(), ExternalProvider.Meta, ExternalCapability.Messaging, "connect", null, "connect_denied", "x", Now.AddMinutes(-5)));

        await using var db = Db();
        var activity = await new PlatformAdminIntegrationRepository(db).GetProviderActivityAsync(ExternalProvider.Google, Now.AddHours(-24), default);

        Assert.Equal((Now.AddHours(-1), 1), (activity.LastEventAtUtc, activity.FailuresInWindow));
    }

    [Fact]
    public async Task GetProviderActivity_OfAProviderNeverLogged_HasNoEvent()
    {
        await using var db = Db();
        var activity = await new PlatformAdminIntegrationRepository(db).GetProviderActivityAsync(ExternalProvider.Google, Now.AddHours(-24), default);

        Assert.Equal((null, 0), (activity.LastEventAtUtc, activity.FailuresInWindow));
    }

    // #5989 — the cross-tenant grouping behind /platform/integrations' failures section.
    [Fact]
    public async Task ListFailureGroups_GroupsByTenantProviderAndErrorCode_WithinTheWindow()
    {
        var tenant = TenantId.New();
        await SaveAsync(
            IntegrationEventLog.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_expired", "x", Now.AddDays(-1)),
            IntegrationEventLog.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_expired", "x", Now.AddDays(-2)),
            IntegrationEventLog.Create(tenant, ExternalProvider.Meta, ExternalCapability.Messaging, "connect", null, "connect_denied", "x", Now.AddDays(-3)));

        var groups = await ReadFailureGroupsAsync(Now.AddDays(-30), Now);

        Assert.Equal(2, groups.Count);
        var google = Assert.Single(groups, g => g.Provider == ExternalProvider.Google);
        Assert.Equal(2, google.Count);
        Assert.Equal("oauth_state_expired", google.ErrorCode);
        Assert.Equal(Now.AddDays(-1), google.LastOccurredAtUtc);
    }

    [Fact]
    public async Task ListFailureGroups_SpansEveryTenant_WithNoTenantPredicate()
    {
        await SaveAsync(
            IntegrationEventLog.Create(TenantId.New(), ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "x", "x", Now),
            IntegrationEventLog.Create(TenantId.New(), ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "x", "x", Now));

        var groups = await ReadFailureGroupsAsync(Now.AddDays(-30), Now);

        Assert.Equal(2, groups.Count);
        Assert.Equal(2, groups.Select(g => g.TenantId).Distinct().Count());
    }

    [Fact]
    public async Task ListFailureGroups_ExcludesASuccessfulEvent()
    {
        var tenant = TenantId.New();
        await SaveAsync(
            IntegrationEventLog.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, "connected", null, null, null, Now));

        Assert.Empty(await ReadFailureGroupsAsync(Now.AddDays(-30), Now));
    }

    [Fact]
    public async Task ListFailureGroups_ExcludesAFailureOutsideTheWindow()
    {
        var tenant = TenantId.New();
        await SaveAsync(
            IntegrationEventLog.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, "connect", null, "oauth_state_expired", "x", Now.AddDays(-45)));

        Assert.Empty(await ReadFailureGroupsAsync(Now.AddDays(-30), Now));
    }
}
