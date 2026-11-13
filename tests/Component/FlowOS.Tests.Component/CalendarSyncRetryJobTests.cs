// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4439) — the retry sweep re-driving a Failed
// TenantCalendarSyncRecord through the real SyncSessionToCalendarHandler/RemoveSessionFromCalendarHandler,
// against a fake Google Calendar adapter, mirroring GoogleCalendarSyncHandlersTests' shape for #4412.
public sealed class CalendarSyncRetryJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);

    private static TenantIntegration ActiveIntegration(TenantId tenantId)
    {
        var integration = TenantIntegration.Create(tenantId, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integration.Activate(Now);
        return integration;
    }

    private static ExternalAccount ConnectedAccount(TenantId tenantId) =>
        ExternalAccount.Connect(
            tenantId, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "enc:access-token", "enc:refresh-token", Now.AddHours(1), Guid.NewGuid(), Now);

    private static CalendarSyncRetryJob BuildJob(
        StubRecords records, StubIntegrations integrations, StubAccounts accounts, StubAdapter adapter)
    {
        var tokenRefresh = BuildTokenRefresh(accounts);
        var sync = new SyncSessionToCalendarHandler(
            integrations, accounts, records, adapter, new StubEncryption(), tokenRefresh, NullLogger<SyncSessionToCalendarHandler>.Instance);
        var remove = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new StubEncryption(), tokenRefresh, NullLogger<RemoveSessionFromCalendarHandler>.Instance);
        return new CalendarSyncRetryJob(records, sync, remove, NullLogger<CalendarSyncRetryJob>.Instance);
    }

    // #3173 — no scenario in this file throws GoogleCalendarApiException.IsUnauthorized, so the
    // coordinator's refresh path is never exercised; an OAuth client that throws if actually called
    // proves that stays true (same helper shape as the Unit.Integrations.Domain test files).
    private static GoogleCalendarTokenRefreshCoordinator BuildTokenRefresh(IExternalAccountRepository accounts) => new(
        new NeverCalledOAuthClient(), new StubEncryption(),
        new RefreshExternalTokenHandler(accounts, new FlowOS.Modules.Integrations.Infrastructure.Logging.InMemoryIntegrationEventLogger(), new StubEncryption()));

    private sealed class NeverCalledOAuthClient : FlowOS.Modules.Integrations.Application.OAuth.IGoogleOAuthClient
    {
        public Task<FlowOS.Modules.Integrations.Application.OAuth.GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new InvalidOperationException("not expected to be called in this test");

        public Task<FlowOS.Modules.Integrations.Application.OAuth.GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
            => throw new InvalidOperationException("not expected to be called in this test");
    }

    [Fact]
    public async Task RunAsync_WithNoEligibleRecords_ReturnsZero_AndTouchesNothing()
    {
        var job = BuildJob(new StubRecords(), new StubIntegrations(), new StubAccounts(), new StubAdapter());

        var retried = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(0, retried);
    }

    // A record Failed with no GoogleEventId never reached Synced — the create path. The sweep replays
    // it via SyncSessionToCalendarCommand using the payload cached by CachePendingPayload, and a
    // succeeding retry lands it Synced with a real Google event id.
    [Fact]
    public async Task RunAsync_FailedCreate_RetriesTheCreate_AndSyncsOnSuccess()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var integrationId = TenantIntegrationId.New();
        var record = TenantCalendarSyncRecord.Create(tenantId, integrationId, sessionId, Now);
        record.CachePendingPayload("Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio A");
        record.MarkFailed("transient 503", Now);
        var records = new StubRecords();
        await records.AddAsync(record, CancellationToken.None);
        var integrations = new StubIntegrations { Items = { ActiveIntegration(tenantId) } };
        var accounts = new StubAccounts { Items = { ConnectedAccount(tenantId) } };
        var adapter = new StubAdapter();
        var job = BuildJob(records, integrations, accounts, adapter);

        var retried = await job.RunAsync(record.NextRetryAtUtc!.Value, CancellationToken.None);

        Assert.Equal(1, retried);
        var payload = Assert.Single(adapter.InsertedPayloads);
        Assert.Equal("Morning Vinyasa", payload.Title);
        var reloaded = await records.FindAsync(tenantId, sessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Synced, reloaded!.State);
    }

    // A record Failed WITH a GoogleEventId already got past the create step once — MarkSynced set it and
    // only MarkDeleted clears it, so this Failed state can only have come from a failed delete attempt.
    // The sweep replays it via RemoveSessionFromCalendarCommand, not a create.
    [Fact]
    public async Task RunAsync_FailedDelete_RetriesTheDelete_AndMarksDeletedOnSuccess()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var record = TenantCalendarSyncRecord.Create(tenantId, TenantIntegrationId.New(), sessionId, Now);
        record.MarkSynced("google-event-1", Now);
        record.MarkFailed("transient 503 on delete", Now.AddMinutes(1));
        var records = new StubRecords();
        await records.AddAsync(record, CancellationToken.None);
        var accounts = new StubAccounts { Items = { ConnectedAccount(tenantId) } };
        var adapter = new StubAdapter();
        var job = BuildJob(records, new StubIntegrations(), accounts, adapter);

        var retried = await job.RunAsync(record.NextRetryAtUtc!.Value, CancellationToken.None);

        Assert.Equal(1, retried);
        Assert.Equal(["google-event-1"], adapter.DeletedEventIds);
        var reloaded = await records.FindAsync(tenantId, sessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Deleted, reloaded!.State);
    }

    // A record with no GoogleEventId AND no cached payload predates #4439 (or otherwise never had one) —
    // there is nothing to safely retry a create with. The sweep skips it rather than calling the sync
    // handler with fabricated data, and does not count it as retried.
    [Fact]
    public async Task RunAsync_FailedCreateWithNoCachedPayload_SkipsIt_WithoutThrowing()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var record = TenantCalendarSyncRecord.Create(tenantId, TenantIntegrationId.New(), sessionId, Now);
        record.MarkFailed("transient 503", Now); // no CachePendingPayload call
        var records = new StubRecords();
        await records.AddAsync(record, CancellationToken.None);
        var job = BuildJob(records, new StubIntegrations(), new StubAccounts(), new StubAdapter());

        var retried = await job.RunAsync(record.NextRetryAtUtc!.Value, CancellationToken.None);

        Assert.Equal(0, retried);
        var reloaded = await records.FindAsync(tenantId, sessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Failed, reloaded!.State);
    }

    // Backoff not yet elapsed: the repository's own GetRetryEligibleAsync filter is what the job trusts,
    // so a record whose NextRetryAtUtc is still in the future must not appear in what RunAsync is handed.
    [Fact]
    public async Task RunAsync_BeforeBackoffElapses_LeavesTheRecordUntouched()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var record = TenantCalendarSyncRecord.Create(tenantId, TenantIntegrationId.New(), sessionId, Now);
        record.CachePendingPayload("Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio A");
        record.MarkFailed("transient 503", Now);
        var records = new StubRecords();
        await records.AddAsync(record, CancellationToken.None);
        var job = BuildJob(records, new StubIntegrations(), new StubAccounts(), new StubAdapter());

        // One tick before the scheduled backoff.
        var retried = await job.RunAsync(record.NextRetryAtUtc!.Value.AddSeconds(-1), CancellationToken.None);

        Assert.Equal(0, retried);
    }

    // Abandoned (retries exhausted) is terminal and must never be picked up again, even long after.
    [Fact]
    public async Task RunAsync_NeverRetriesAnAbandonedRecord()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var record = TenantCalendarSyncRecord.Create(tenantId, TenantIntegrationId.New(), sessionId, Now);
        record.CachePendingPayload("Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio A");
        for (var attempt = 1; attempt <= TenantCalendarSyncRecord.MaxAttempts; attempt++)
            record.MarkFailed($"attempt {attempt}", Now.AddHours(attempt));
        Assert.Equal(CalendarSyncState.Abandoned, record.State);
        var records = new StubRecords();
        await records.AddAsync(record, CancellationToken.None);
        var job = BuildJob(records, new StubIntegrations(), new StubAccounts(), new StubAdapter());

        var retried = await job.RunAsync(Now.AddYears(1), CancellationToken.None);

        Assert.Equal(0, retried);
    }

    private sealed class StubIntegrations : ITenantIntegrationRepository
    {
        public List<TenantIntegration> Items { get; } = [];

        public Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantIntegration>)Items.Where(i => i.TenantId == tenantId).ToList());

        public Task<TenantIntegration?> FindAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(i => i.TenantId == tenantId && i.Provider == provider && i.Capability == capability));

        public Task AddAsync(TenantIntegration integration, CancellationToken cancellationToken)
        {
            Items.Add(integration);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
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

    private sealed class StubRecords : ITenantCalendarSyncRecordRepository
    {
        private readonly List<TenantCalendarSyncRecord> _store = [];

        public Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken)
            => Task.FromResult(_store.FirstOrDefault(r => r.TenantId == tenantId && r.SessionId == sessionId));

        public Task<IReadOnlyList<TenantCalendarSyncRecord>> ListActiveByTenantIntegrationAsync(
            TenantIntegrationId tenantIntegrationId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantCalendarSyncRecord>)_store
                .Where(r => r.TenantIntegrationId == tenantIntegrationId && r.State != CalendarSyncState.Deleted)
                .ToArray());

        public Task<IReadOnlyList<TenantCalendarSyncRecord>> GetRetryEligibleAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantCalendarSyncRecord>)_store
                .Where(r => r.State == CalendarSyncState.Failed && r.NextRetryAtUtc is not null && r.NextRetryAtUtc <= now)
                .ToArray());

        public Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken)
        {
            _store.Add(record);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // A FAKE, not a mock — matching GoogleCalendarSyncHandlersTests' precedent. No live Google call is
    // ever reachable from this test.
    private sealed class StubAdapter : IGoogleCalendarAdapter
    {
        public List<GoogleCalendarEventPayload> InsertedPayloads { get; } = [];
        public List<string> DeletedEventIds { get; } = [];

        public Task<string> InsertEventAsync(
            string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
            bool tagAsFlowOsOwned = false)
        {
            InsertedPayloads.Add(payload);
            return Task.FromResult("google-event-" + Guid.NewGuid());
        }

        public Task UpdateEventAsync(
            string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
            bool tagAsFlowOsOwned = false)
            => Task.CompletedTask;

        public Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
        {
            DeletedEventIds.Add(eventId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
            string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<GoogleCalendarBusyBlock>>([]);

        public Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task PingAsync(string accessToken, string calendarId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.StartsWith("enc:", StringComparison.Ordinal) ? ciphertext[4..] : ciphertext;
    }
}
