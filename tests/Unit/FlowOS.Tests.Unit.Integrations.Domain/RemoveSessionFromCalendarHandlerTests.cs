// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4412).
public sealed class RemoveSessionFromCalendarHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid SessionId = Guid.NewGuid();

    private static ExternalAccount ConnectedAccount() =>
        ExternalAccount.Connect(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "enc:access-token", "enc:refresh-token", Now.AddHours(1), Guid.NewGuid(), Now);

    private static TenantCalendarSyncRecord SyncedRecord(string googleEventId = "google-event-1")
    {
        var record = TenantCalendarSyncRecord.Create(Tenant, TenantIntegrationId.New(), SessionId, Now);
        record.MarkSynced(googleEventId, Now.AddMinutes(1));
        return record;
    }

    [Fact]
    public async Task NoRecord_IsANoOp()
    {
        var accounts = new StubAccounts();
        var records = new SyncSessionToCalendarHandlerTests.StubRecords();
        var adapter = new SyncSessionToCalendarHandlerTests.StubAdapter();
        var handler = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new SyncSessionToCalendarHandlerTests.StubEncryption(), SyncSessionToCalendarHandlerTests.BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await handler.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Empty(adapter.DeletedEventIds);
    }

    [Fact]
    public async Task SyncedRecord_DeletesTheGoogleEvent_AndMarksDeleted()
    {
        var accounts = new StubAccounts { Items = { ConnectedAccount() } };
        var records = new SyncSessionToCalendarHandlerTests.StubRecords();
        var record = SyncedRecord();
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new SyncSessionToCalendarHandlerTests.StubAdapter();
        var handler = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new SyncSessionToCalendarHandlerTests.StubEncryption(), SyncSessionToCalendarHandlerTests.BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await handler.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Equal(["google-event-1"], adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, record.State);
    }

    // A record that never reached Synced (Pending/Failed) has no GoogleEventId — nothing to delete on
    // Google's side, so the adapter must not even be called.
    [Fact]
    public async Task RecordWithNoGoogleEventId_MarksDeleted_WithoutCallingGoogle()
    {
        var accounts = new StubAccounts { Items = { ConnectedAccount() } };
        var records = new SyncSessionToCalendarHandlerTests.StubRecords();
        var record = TenantCalendarSyncRecord.Create(Tenant, TenantIntegrationId.New(), SessionId, Now);
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new SyncSessionToCalendarHandlerTests.StubAdapter();
        var handler = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new SyncSessionToCalendarHandlerTests.StubEncryption(), SyncSessionToCalendarHandlerTests.BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await handler.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Empty(adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, record.State);
    }

    // Idempotent on redelivery.
    [Fact]
    public async Task AlreadyDeleted_IsANoOp()
    {
        var accounts = new StubAccounts { Items = { ConnectedAccount() } };
        var records = new SyncSessionToCalendarHandlerTests.StubRecords();
        var record = SyncedRecord();
        record.MarkDeleted(Now.AddMinutes(2));
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new SyncSessionToCalendarHandlerTests.StubAdapter();
        var handler = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new SyncSessionToCalendarHandlerTests.StubEncryption(), SyncSessionToCalendarHandlerTests.BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await handler.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Empty(adapter.DeletedEventIds);
    }

    // Best-effort against Google, mandatory locally would still be nice, but a genuine delete FAILURE
    // (not the adapter's own tolerated 404/410) leaves the local record accurately Failed rather than
    // falsely Deleted — a retry scheduler (out of this task's scope) needs to know the Google event may
    // still exist.
    [Fact]
    public async Task GoogleDeleteFailure_LeavesRecordFailed_NotDeleted()
    {
        var accounts = new StubAccounts { Items = { ConnectedAccount() } };
        var records = new SyncSessionToCalendarHandlerTests.StubRecords();
        var record = SyncedRecord();
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new SyncSessionToCalendarHandlerTests.StubAdapter { ShouldFail = true };
        var handler = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new SyncSessionToCalendarHandlerTests.StubEncryption(), SyncSessionToCalendarHandlerTests.BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await handler.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.NotNull(record.LastError);
    }

    // No connected account (e.g. the tenant disconnected sync entirely) — best-effort locally still
    // applies: the record moves to Deleted even though nothing could be told to Google.
    [Fact]
    public async Task NoConnectedAccount_StillMarksDeletedLocally()
    {
        var accounts = new StubAccounts();
        var records = new SyncSessionToCalendarHandlerTests.StubRecords();
        var record = SyncedRecord();
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new SyncSessionToCalendarHandlerTests.StubAdapter();
        var handler = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new SyncSessionToCalendarHandlerTests.StubEncryption(), SyncSessionToCalendarHandlerTests.BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await handler.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Empty(adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, record.State);
    }

    private sealed class StubAccounts : IExternalAccountRepository
    {
        public List<ExternalAccount> Items { get; } = [];

        public Task<ExternalAccount?> FindConnectedAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a => a.TenantId == tenantId && a.Provider == provider && a.Capability == capability && a.IsConnected));

        public Task<ExternalAccount?> FindAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a => a.TenantId == tenantId && a.Provider == provider && a.Capability == capability));

        public Task AddAsync(ExternalAccount account, CancellationToken cancellationToken)
        {
            Items.Add(account);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
