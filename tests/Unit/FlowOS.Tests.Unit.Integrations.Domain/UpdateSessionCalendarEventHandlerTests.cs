// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438).
public sealed class UpdateSessionCalendarEventHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid SessionId = Guid.NewGuid();

    private static UpdateSessionCalendarEventCommand Command() =>
        new(Tenant, SessionId, "Morning Vinyasa (rescheduled)", Now.AddDays(2), Now.AddDays(2).AddHours(1), "Studio B");

    // #3173 — see SyncSessionToCalendarHandlerTests' identical helper for why an always-throwing OAuth
    // client is safe here: no scenario in this file produces a GoogleCalendarApiException.IsUnauthorized.
    private static GoogleCalendarTokenRefreshCoordinator BuildTokenRefresh(IExternalAccountRepository accounts) => new(
        new NeverCalledOAuthClient(), new StubEncryption(),
        new RefreshExternalTokenHandler(accounts, new InMemoryIntegrationEventLogger(), new StubEncryption()));

    private sealed class NeverCalledOAuthClient : FlowOS.Modules.Integrations.Application.OAuth.IGoogleOAuthClient
    {
        public Task<FlowOS.Modules.Integrations.Application.OAuth.GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new InvalidOperationException("not expected to be called in this test");

        public Task<FlowOS.Modules.Integrations.Application.OAuth.GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
            => throw new InvalidOperationException("not expected to be called in this test");
    }

    private static ExternalAccount ConnectedAccount() =>
        ExternalAccount.Connect(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "enc:access-token", "enc:refresh-token", Now.AddHours(1), Guid.NewGuid(), Now);

    private static (StubAccounts Accounts, StubRecords Records, StubAdapter Adapter, UpdateSessionCalendarEventHandler Handler)
        Build(TenantCalendarSyncRecord? record = null, ExternalAccount? account = null)
    {
        var accounts = new StubAccounts();
        if (account is not null)
            accounts.Items.Add(account);

        var records = new StubRecords();
        if (record is not null)
            records.Seed(record);

        var adapter = new StubAdapter();
        var handler = new UpdateSessionCalendarEventHandler(records, accounts, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<UpdateSessionCalendarEventHandler>.Instance);

        return (accounts, records, adapter, handler);
    }

    [Fact]
    public async Task NoSyncRecord_IsANoOp()
    {
        var (_, records, adapter, handler) = Build(account: ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Empty(adapter.UpdatedEventIds);
        Assert.Null(await records.FindAsync(Tenant, SessionId, CancellationToken.None));
    }

    // A record that never reached Synced (create-side sync failed, or was never attempted) has no
    // GoogleEventId — there is nothing on Google's side to PUT against.
    [Fact]
    public async Task RecordWithNoGoogleEventId_IsANoOp()
    {
        var record = TenantCalendarSyncRecord.Create(Tenant, TenantIntegrationId.New(), SessionId, Now);
        var (_, records, adapter, handler) = Build(record, ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Empty(adapter.UpdatedEventIds);
        Assert.Equal(CalendarSyncState.Pending, records.Get(SessionId).State);
    }

    [Fact]
    public async Task DeletedRecord_IsANoOp_AndDoesNotResurrectTheEvent()
    {
        var record = TenantCalendarSyncRecord.Create(Tenant, TenantIntegrationId.New(), SessionId, Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));
        record.MarkDeleted(Now.AddMinutes(2));
        var (_, records, adapter, handler) = Build(record, ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Empty(adapter.UpdatedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, records.Get(SessionId).State);
    }

    [Fact]
    public async Task SyncedRecord_UpdatesTheGoogleEvent_WithTheNewSnapshot()
    {
        var record = TenantCalendarSyncRecord.Create(Tenant, TenantIntegrationId.New(), SessionId, Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));
        var (_, records, adapter, handler) = Build(record, ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        var (eventId, payload) = Assert.Single(adapter.UpdatedEventIds);
        Assert.Equal("google-event-1", eventId);
        Assert.Equal("Morning Vinyasa (rescheduled)", payload.Title);
        Assert.Equal("Studio B", payload.Location);
        Assert.Equal(CalendarSyncState.Synced, records.Get(SessionId).State);
        Assert.Equal("access-token", adapter.LastAccessTokenUsed);
    }

    // Never throws back into the outbox drain — the failure is fully bookkept on the record instead.
    [Fact]
    public async Task AdapterFailure_MarksRecordFailed_AndDoesNotThrow()
    {
        var record = TenantCalendarSyncRecord.Create(Tenant, TenantIntegrationId.New(), SessionId, Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));
        var records = new StubRecords();
        records.Seed(record);
        var accounts = new StubAccounts { Items = { ConnectedAccount() } };
        var adapter = new StubAdapter { ShouldFail = true };
        var handler = new UpdateSessionCalendarEventHandler(records, accounts, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<UpdateSessionCalendarEventHandler>.Instance);

        await handler.HandleAsync(Command(), CancellationToken.None);

        var afterFailure = records.Get(SessionId);
        Assert.Equal(CalendarSyncState.Failed, afterFailure.State);
        Assert.Equal(1, afterFailure.AttemptCount);
        Assert.NotNull(afterFailure.LastError);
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

        public void Seed(TenantCalendarSyncRecord record) => _store.Add(record);

        public TenantCalendarSyncRecord Get(Guid sessionId) => _store.Single(r => r.SessionId == sessionId);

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

    private sealed class StubAdapter : IGoogleCalendarAdapter
    {
        public bool ShouldFail { get; set; }
        public List<(string EventId, GoogleCalendarEventPayload Payload)> UpdatedEventIds { get; } = [];
        public string? LastAccessTokenUsed { get; private set; }

        public Task<string> InsertEventAsync(
            string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
            bool tagAsFlowOsOwned = false)
            => Task.FromResult("google-event-" + Guid.NewGuid());

        public Task UpdateEventAsync(
            string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
            bool tagAsFlowOsOwned = false)
        {
            LastAccessTokenUsed = accessToken;
            if (ShouldFail)
                throw new InvalidOperationException("integration.google_calendar_request_failed");

            UpdatedEventIds.Add((eventId, payload));
            return Task.CompletedTask;
        }

        public Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
            string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<GoogleCalendarBusyBlock>>([]);

        public Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task PingAsync(string accessToken, string calendarId, CancellationToken cancellationToken)
        {
            LastAccessTokenUsed = accessToken;
            if (ShouldFail)
                throw new InvalidOperationException("integration.google_calendar_request_failed");

            return Task.CompletedTask;
        }
    }

    private sealed class StubEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.StartsWith("enc:", StringComparison.Ordinal) ? ciphertext[4..] : ciphertext;
    }
}
