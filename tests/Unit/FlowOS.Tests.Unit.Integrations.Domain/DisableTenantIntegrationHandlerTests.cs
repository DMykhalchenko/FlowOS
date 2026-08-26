// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4461) — disabling a TenantIntegration must clear its
// TenantCalendarSyncRecord rows' GoogleEventId references locally, without ever calling Google's API
// (the studio's events remain on Google Calendar — only the local bookkeeping is cleared).
public sealed class DisableTenantIntegrationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Disable_WithSyncedCalendarRecords_ClearsGoogleEventId_AndMarksThemDeleted()
    {
        var tenant = TenantId.New();
        var integrations = new StubIntegrationRepository();
        var accounts = new StubAccountRepository();
        var records = new StubCalendarSyncRecordRepository();
        var eventLogger = new NoOpIntegrationEventLogger();

        var integration = TenantIntegration.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integration.Activate(Now);
        integrations.Items.Add(integration);

        var account = ExternalAccount.Connect(
            tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "access-ref", "refresh-ref", Now.AddHours(1), Guid.NewGuid(), Now);
        accounts.Items.Add(account);

        var syncedRecord = TenantCalendarSyncRecord.Create(tenant, integration.Id, Guid.NewGuid(), Now);
        syncedRecord.MarkSynced("google-event-1", Now.AddMinutes(1));
        var pendingRecord = TenantCalendarSyncRecord.Create(tenant, integration.Id, Guid.NewGuid(), Now);
        records.Items.Add(syncedRecord);
        records.Items.Add(pendingRecord);

        var handler = new DisableTenantIntegrationHandler(integrations, accounts, records, eventLogger);

        var result = await handler.HandleAsync(
            new DisableTenantIntegrationCommand(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Now.AddMinutes(5)),
            CancellationToken.None);

        Assert.True(result);
        Assert.Equal(CalendarSyncState.Deleted, syncedRecord.State);
        Assert.Null(syncedRecord.GoogleEventId);
        Assert.Equal(CalendarSyncState.Deleted, pendingRecord.State);
        Assert.NotNull(account.RevokedAt);
    }

    // Already-Deleted records (a session cancelled before the integration was disabled) are left alone —
    // ListActiveByTenantIntegrationAsync excludes them, so a second MarkDeleted never runs for them.
    [Fact]
    public async Task Disable_WithNoActiveCalendarRecords_IsANoOp_ForTheRecordsRepository()
    {
        var tenant = TenantId.New();
        var integrations = new StubIntegrationRepository();
        var accounts = new StubAccountRepository();
        var records = new StubCalendarSyncRecordRepository();
        var eventLogger = new NoOpIntegrationEventLogger();

        var integration = TenantIntegration.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integration.Activate(Now);
        integrations.Items.Add(integration);

        var handler = new DisableTenantIntegrationHandler(integrations, accounts, records, eventLogger);

        var result = await handler.HandleAsync(
            new DisableTenantIntegrationCommand(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Now),
            CancellationToken.None);

        Assert.True(result);
        Assert.False(records.SaveChangesCalled);
    }

    // A non-calendar capability (Meta SocialLogin, say) must never touch calendar-sync bookkeeping —
    // ListActiveByTenantIntegrationAsync is not even called.
    [Fact]
    public async Task Disable_ForNonCalendarCapability_NeverQueriesCalendarSyncRecords()
    {
        var tenant = TenantId.New();
        var integrations = new StubIntegrationRepository();
        var accounts = new StubAccountRepository();
        var records = new StubCalendarSyncRecordRepository();
        var eventLogger = new NoOpIntegrationEventLogger();

        var integration = TenantIntegration.Create(tenant, ExternalProvider.Meta, ExternalCapability.SocialLogin, Guid.NewGuid(), Now);
        integration.Activate(Now);
        integrations.Items.Add(integration);

        var handler = new DisableTenantIntegrationHandler(integrations, accounts, records, eventLogger);

        await handler.HandleAsync(
            new DisableTenantIntegrationCommand(tenant, ExternalProvider.Meta, ExternalCapability.SocialLogin, Now),
            CancellationToken.None);

        Assert.False(records.ListActiveByTenantIntegrationCalled);
    }

    private sealed class StubIntegrationRepository : ITenantIntegrationRepository
    {
        public List<TenantIntegration> Items { get; } = [];

        public Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantIntegration>)Items.Where(i => i.TenantId == tenantId).ToArray());

        public Task<TenantIntegration?> FindAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(i =>
                i.TenantId == tenantId && i.Provider == provider && i.Capability == capability));

        public Task AddAsync(TenantIntegration integration, CancellationToken cancellationToken)
        {
            Items.Add(integration);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubAccountRepository : IExternalAccountRepository
    {
        public List<ExternalAccount> Items { get; } = [];

        public Task<ExternalAccount?> FindConnectedAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a =>
                a.TenantId == tenantId && a.Provider == provider && a.Capability == capability && a.IsConnected));

        public Task<ExternalAccount?> FindAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a =>
                a.TenantId == tenantId && a.Provider == provider && a.Capability == capability));

        public Task AddAsync(ExternalAccount account, CancellationToken cancellationToken)
        {
            Items.Add(account);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubCalendarSyncRecordRepository : ITenantCalendarSyncRecordRepository
    {
        public List<TenantCalendarSyncRecord> Items { get; } = [];
        public bool SaveChangesCalled { get; private set; }
        public bool ListActiveByTenantIntegrationCalled { get; private set; }

        public Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(r => r.TenantId == tenantId && r.SessionId == sessionId));

        public Task<IReadOnlyList<TenantCalendarSyncRecord>> ListActiveByTenantIntegrationAsync(
            TenantIntegrationId tenantIntegrationId, CancellationToken cancellationToken)
        {
            ListActiveByTenantIntegrationCalled = true;
            return Task.FromResult((IReadOnlyList<TenantCalendarSyncRecord>)Items
                .Where(r => r.TenantIntegrationId == tenantIntegrationId && r.State != CalendarSyncState.Deleted)
                .ToArray());
        }

        public Task<IReadOnlyList<TenantCalendarSyncRecord>> GetRetryEligibleAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantCalendarSyncRecord>)Items
                .Where(r => r.State == CalendarSyncState.Failed && r.NextRetryAtUtc is not null && r.NextRetryAtUtc <= now)
                .ToArray());

        public Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken)
        {
            Items.Add(record);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalled = true;
            return Task.CompletedTask;
        }
    }

    private sealed class NoOpIntegrationEventLogger : IIntegrationEventLogger
    {
        public Task LogAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, string eventType,
            string? idempotencyKey, string? errorCode, string? detail, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task LogFailureAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, string errorCode,
            string detail, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
