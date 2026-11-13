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

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4412).
public sealed class SyncSessionToCalendarHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid SessionId = Guid.NewGuid();

    private static SyncSessionToCalendarCommand Command() =>
        new(Tenant, SessionId, "Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio A");

    private static (StubIntegrations Integrations, StubAccounts Accounts, StubRecords Records, StubAdapter Adapter, SyncSessionToCalendarHandler Handler)
        Build(TenantIntegration? integration = null, ExternalAccount? account = null)
    {
        var integrations = new StubIntegrations();
        if (integration is not null)
            integrations.Items.Add(integration);

        var accounts = new StubAccounts();
        if (account is not null)
            accounts.Items.Add(account);

        var records = new StubRecords();
        var adapter = new StubAdapter();
        var handler = new SyncSessionToCalendarHandler(
            integrations, accounts, records, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<SyncSessionToCalendarHandler>.Instance);

        return (integrations, accounts, records, adapter, handler);
    }

    // #3173 — none of this file's scenarios throw GoogleCalendarApiException with IsUnauthorized (only a
    // plain InvalidOperationException via StubAdapter.ShouldFail), so the coordinator's refresh path is
    // never exercised here; an OAuth client that throws if actually called proves that stays true.
    internal static GoogleCalendarTokenRefreshCoordinator BuildTokenRefresh(IExternalAccountRepository accounts) => new(
        new NeverCalledOAuthClient(), new StubEncryption(),
        new RefreshExternalTokenHandler(accounts, new InMemoryIntegrationEventLogger(), new StubEncryption()));

    internal sealed class NeverCalledOAuthClient : FlowOS.Modules.Integrations.Application.OAuth.IGoogleOAuthClient
    {
        public Task<FlowOS.Modules.Integrations.Application.OAuth.GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new InvalidOperationException("not expected to be called in this test");

        public Task<FlowOS.Modules.Integrations.Application.OAuth.GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
            => throw new InvalidOperationException("not expected to be called in this test");
    }

    private static TenantIntegration ActiveIntegration()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integration.Activate(Now);
        return integration;
    }

    private static ExternalAccount ConnectedAccount() =>
        ExternalAccount.Connect(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "enc:access-token", "enc:refresh-token", Now.AddHours(1), Guid.NewGuid(), Now);

    private static ExternalAccount ConnectedAppCalendarAccount() =>
        ExternalAccount.Connect(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "enc:access-token", "enc:refresh-token", Now.AddHours(1), Guid.NewGuid(), Now, usesAppCalendar: true);

    // G3b (#10278): a connection made with calendar.app.created writes to its own calendar, created once.
    [Fact]
    public async Task AppCalendarConnection_CreatesTheCalendarOnce_AndWritesOnlyThere()
    {
        var account = ConnectedAppCalendarAccount();
        var (_, _, records, adapter, handler) = Build(ActiveIntegration(), account);

        await handler.HandleAsync(Command(), CancellationToken.None);
        await handler.HandleAsync(Command() with { SessionId = Guid.NewGuid() }, CancellationToken.None);

        Assert.Equal(1, adapter.CreatedCalendars);
        Assert.Equal("flowos-calendar-1", account.FlowOsCalendarId);
        Assert.Equal(["flowos-calendar-1", "flowos-calendar-1"], adapter.InsertedIntoCalendars);
        var record = await records.FindAsync(Tenant, SessionId, CancellationToken.None);
        Assert.Equal("flowos-calendar-1", record!.GoogleCalendarId);
    }

    // A connection made before the move keeps the primary calendar and nothing is created on its account.
    [Fact]
    public async Task LegacyConnection_StaysOnThePrimaryCalendar_AndCreatesNothing()
    {
        var (_, _, records, adapter, handler) = Build(ActiveIntegration(), ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(0, adapter.CreatedCalendars);
        Assert.Equal(["primary"], adapter.InsertedIntoCalendars);
        Assert.Null((await records.FindAsync(Tenant, SessionId, CancellationToken.None))!.GoogleCalendarId);
    }

    [Fact]
    public async Task Remove_DeletesFromTheCalendarTheEventWasWrittenTo()
    {
        var account = ConnectedAppCalendarAccount();
        var (_, accounts, records, adapter, sync) = Build(ActiveIntegration(), account);
        await sync.HandleAsync(Command(), CancellationToken.None);
        var remove = new RemoveSessionFromCalendarHandler(
            records, accounts, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);

        await remove.HandleAsync(new RemoveSessionFromCalendarCommand(Tenant, SessionId), CancellationToken.None);

        Assert.Equal(["flowos-calendar-1"], adapter.DeletedFromCalendars);
    }

    [Fact]
    public async Task NoTenantIntegration_IsANoOp()
    {
        var (_, _, records, adapter, handler) = Build();

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
        Assert.Null(await records.FindAsync(Tenant, SessionId, CancellationToken.None));
    }

    [Fact]
    public async Task IntegrationNotEnabled_IsANoOp()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        // Pending, never activated -> IsEnabled false.
        var (_, _, _, adapter, handler) = Build(integration, ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
    }

    [Fact]
    public async Task NoConnectedAccount_IsANoOp()
    {
        var (_, _, _, adapter, handler) = Build(ActiveIntegration());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
    }

    [Fact]
    public async Task ActiveIntegration_InsertsEvent_AndCreatesSyncedRecord()
    {
        var (_, _, records, adapter, handler) = Build(ActiveIntegration(), ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        var payload = Assert.Single(adapter.InsertedPayloads);
        Assert.Equal("Morning Vinyasa", payload.Title);
        Assert.Equal("Studio A", payload.Location);
        Assert.Null(payload.PublicDescription);

        var record = await records.FindAsync(Tenant, SessionId, CancellationToken.None);
        Assert.NotNull(record);
        Assert.Equal(CalendarSyncState.Synced, record!.State);
        Assert.Equal("access-token", adapter.LastAccessTokenUsed);
    }

    // #4407's Degraded means the connection is fine and a sync attempt merely failed — a NEW session
    // created while Degraded should still be attempted, the same as a retry would be.
    [Fact]
    public async Task DegradedIntegration_StillAttemptsTheSync()
    {
        var integration = ActiveIntegration();
        integration.MarkDegraded("token refresh failed", Now.AddMinutes(1));
        var (_, _, records, adapter, handler) = Build(integration, ConnectedAccount());

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Single(adapter.InsertedPayloads);
        var record = await records.FindAsync(Tenant, SessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Synced, record!.State);
    }

    // Idempotent on redelivery: a record already Synced means an earlier delivery already succeeded.
    [Fact]
    public async Task AlreadySynced_DoesNotInsertASecondEvent()
    {
        var (integrations, accounts, records, adapter, handler) = Build(ActiveIntegration(), ConnectedAccount());
        await handler.HandleAsync(Command(), CancellationToken.None);
        Assert.Single(adapter.InsertedPayloads);

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Single(adapter.InsertedPayloads);
    }

    // A record left Failed by an earlier attempt is retried, not skipped — and AttemptCount/GoogleEventId
    // bookkeeping matches TenantCalendarSyncRecord's own contract (#4408).
    [Fact]
    public async Task PreviouslyFailedRecord_IsRetried_AndSucceedsThisTime()
    {
        var (_, _, records, adapter, handler) = Build(ActiveIntegration(), ConnectedAccount());
        var failing = new StubAdapter { ShouldFail = true };
        var failingAccounts = new StubAccounts { Items = { ConnectedAccount() } };
        var failingHandler = new SyncSessionToCalendarHandler(
            new StubIntegrations { Items = { ActiveIntegration() } },
            failingAccounts,
            records, failing, new StubEncryption(), BuildTokenRefresh(failingAccounts), NullLogger<SyncSessionToCalendarHandler>.Instance);

        await failingHandler.HandleAsync(Command(), CancellationToken.None);
        var afterFailure = await records.FindAsync(Tenant, SessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Failed, afterFailure!.State);
        Assert.Equal(1, afterFailure.AttemptCount);

        await handler.HandleAsync(Command(), CancellationToken.None);

        var afterRetry = await records.FindAsync(Tenant, SessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Synced, afterRetry!.State);
        Assert.Equal(0, afterRetry.AttemptCount);
    }

    // Never throws back into the outbox drain — the failure is fully bookkept on the record instead.
    [Fact]
    public async Task AdapterFailure_MarksRecordFailed_AndDoesNotThrow()
    {
        var integrations = new StubIntegrations { Items = { ActiveIntegration() } };
        var accounts = new StubAccounts { Items = { ConnectedAccount() } };
        var records = new StubRecords();
        var adapter = new StubAdapter { ShouldFail = true };
        var handler = new SyncSessionToCalendarHandler(
            integrations, accounts, records, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<SyncSessionToCalendarHandler>.Instance);

        await handler.HandleAsync(Command(), CancellationToken.None);

        var record = await records.FindAsync(Tenant, SessionId, CancellationToken.None);
        Assert.Equal(CalendarSyncState.Failed, record!.State);
        Assert.Equal(1, record.AttemptCount);
        Assert.NotNull(record.LastError);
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

    internal sealed class StubRecords : ITenantCalendarSyncRecordRepository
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

    internal sealed class StubAdapter : IGoogleCalendarAdapter
    {
        public bool ShouldFail { get; set; }
        public List<GoogleCalendarEventPayload> InsertedPayloads { get; } = [];
        public List<string> DeletedEventIds { get; } = [];
        public List<string> InsertedIntoCalendars { get; } = [];
        public List<string> DeletedFromCalendars { get; } = [];
        public int CreatedCalendars { get; private set; }
        public string? LastAccessTokenUsed { get; private set; }

        public Task<string> InsertEventAsync(
            string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
            bool tagAsFlowOsOwned = false)
        {
            LastAccessTokenUsed = accessToken;
            if (ShouldFail)
                throw new InvalidOperationException("integration.google_calendar_request_failed");

            InsertedPayloads.Add(payload);
            InsertedIntoCalendars.Add(calendarId);
            return Task.FromResult("google-event-" + Guid.NewGuid());
        }

        public Task UpdateEventAsync(
            string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
            bool tagAsFlowOsOwned = false)
            => Task.CompletedTask;

        public Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
        {
            LastAccessTokenUsed = accessToken;
            if (ShouldFail)
                throw new InvalidOperationException("integration.google_calendar_request_failed");

            DeletedEventIds.Add(eventId);
            DeletedFromCalendars.Add(calendarId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
            string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<GoogleCalendarBusyBlock>>([]);

        public Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken cancellationToken)
        {
            CreatedCalendars++;
            return Task.FromResult("flowos-calendar-" + CreatedCalendars);
        }

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task PingAsync(string accessToken, string calendarId, CancellationToken cancellationToken)
        {
            LastAccessTokenUsed = accessToken;
            if (ShouldFail)
                throw new InvalidOperationException("integration.google_calendar_request_failed");

            return Task.CompletedTask;
        }
    }

    internal sealed class StubEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.StartsWith("enc:", StringComparison.Ordinal) ? ciphertext[4..] : ciphertext;
    }
}
