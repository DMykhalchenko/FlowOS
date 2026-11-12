// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4412) — outbox consumer round-trip against a fake Google
// Calendar adapter, exercising the real IOutboxEventHandler implementations against an OutboxMessage
// built from the real domain events, per this codebase's existing convention (mirrors
// PrivacyRequestNotificationHandlerTests / PractitionerIntegrationGdprErasureHandlerTests).
public sealed class GoogleCalendarSyncHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);

    private static OutboxMessage AnOutboxRowFor(object domainEvent) =>
        OutboxMessage.For(null, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), Now);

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
    public async Task ScheduleCreated_WithActiveCalendarSync_InsertsAGoogleEvent_AndCreatesASyncedRecord()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var integrations = new StubIntegrations { Items = { ActiveIntegration(tenantId) } };
        var accounts = new StubAccounts { Items = { ConnectedAccount(tenantId) } };
        var records = new StubRecords();
        var adapter = new StubAdapter();
        var sync = new SyncSessionToCalendarHandler(integrations, accounts, records, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<SyncSessionToCalendarHandler>.Instance);
        var handler = new ScheduleCreatedGoogleCalendarSyncHandler(sync);

        var scheduleCreated = new ScheduleCreated(
            tenantId, new ScheduleSlotId(sessionId), Now, 10, "Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio A", Guid.NewGuid(), SlotOwner.Studio(tenantId));

        await handler.HandleAsync(AnOutboxRowFor(scheduleCreated), CancellationToken.None);

        var payload = Assert.Single(adapter.InsertedPayloads);
        Assert.Equal("Morning Vinyasa", payload.Title);
        Assert.Equal("Studio A", payload.Location);

        var record = await records.FindAsync(tenantId, sessionId, CancellationToken.None);
        Assert.NotNull(record);
        Assert.Equal(CalendarSyncState.Synced, record!.State);
    }

    [Fact]
    public async Task ScheduleCreated_WithNoCalendarIntegration_DoesNothing_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var emptyAccounts = new StubAccounts();
        var sync = new SyncSessionToCalendarHandler(
            new StubIntegrations(), emptyAccounts, new StubRecords(), new StubAdapter(), new StubEncryption(),
            BuildTokenRefresh(emptyAccounts), NullLogger<SyncSessionToCalendarHandler>.Instance);
        var handler = new ScheduleCreatedGoogleCalendarSyncHandler(sync);

        var scheduleCreated = new ScheduleCreated(
            tenantId, new ScheduleSlotId(Guid.NewGuid()), Now, 10, "Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Online", Guid.NewGuid(), SlotOwner.Studio(tenantId));

        await handler.HandleAsync(AnOutboxRowFor(scheduleCreated), CancellationToken.None);
    }

    [Fact]
    public async Task ClassCancelled_WithASyncedRecord_DeletesTheGoogleEvent_AndMarksDeleted()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var accounts = new StubAccounts { Items = { ConnectedAccount(tenantId) } };
        var records = new StubRecords();
        var record = TenantCalendarSyncRecord.Create(tenantId, TenantIntegrationId.New(), sessionId, Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new StubAdapter();
        var remove = new RemoveSessionFromCalendarHandler(records, accounts, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);
        var handler = new ClassCancelledGoogleCalendarSyncHandler(remove);

        var classCancelled = new ClassCancelled(tenantId, new ScheduleSlotId(sessionId), Now, "host_cancelled", true);

        await handler.HandleAsync(AnOutboxRowFor(classCancelled), CancellationToken.None);

        Assert.Equal(["google-event-1"], adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, record.State);
    }

    [Fact]
    public async Task ClassCancelled_WithNoSyncRecord_DoesNothing_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var noAccounts = new StubAccounts();
        var remove = new RemoveSessionFromCalendarHandler(
            new StubRecords(), noAccounts, new StubAdapter(), new StubEncryption(), BuildTokenRefresh(noAccounts), NullLogger<RemoveSessionFromCalendarHandler>.Instance);
        var handler = new ClassCancelledGoogleCalendarSyncHandler(remove);

        var classCancelled = new ClassCancelled(tenantId, new ScheduleSlotId(Guid.NewGuid()), Now, "host_cancelled", true);

        await handler.HandleAsync(AnOutboxRowFor(classCancelled), CancellationToken.None);
    }

    // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — the follow-up #4412 explicitly scoped out: an edited
    // (rescheduled/relocated) session going stale on the studio's connected calendar.
    [Fact]
    public async Task ScheduleUpdated_WithASyncedRecord_UpdatesTheGoogleEvent()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var accounts = new StubAccounts { Items = { ConnectedAccount(tenantId) } };
        var records = new StubRecords();
        var record = TenantCalendarSyncRecord.Create(tenantId, TenantIntegrationId.New(), sessionId, Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));
        await records.AddAsync(record, CancellationToken.None);
        var adapter = new StubAdapter();
        var update = new UpdateSessionCalendarEventHandler(records, accounts, adapter, new StubEncryption(), BuildTokenRefresh(accounts), NullLogger<UpdateSessionCalendarEventHandler>.Instance);
        var handler = new ScheduleUpdatedGoogleCalendarSyncHandler(update);

        var scheduleUpdated = new ScheduleUpdated(
            tenantId, new ScheduleSlotId(sessionId), Now, "Morning Vinyasa (rescheduled)", Now.AddDays(2), Now.AddDays(2).AddHours(1), "Studio B", SlotOwner.Studio(tenantId));

        await handler.HandleAsync(AnOutboxRowFor(scheduleUpdated), CancellationToken.None);

        var (eventId, payload) = Assert.Single(adapter.UpdatedEventIds);
        Assert.Equal("google-event-1", eventId);
        Assert.Equal("Morning Vinyasa (rescheduled)", payload.Title);
        Assert.Equal("Studio B", payload.Location);
        Assert.Equal(CalendarSyncState.Synced, record.State);
    }

    [Fact]
    public async Task ScheduleUpdated_WithNoSyncRecord_DoesNothing_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var updateAccounts = new StubAccounts();
        var update = new UpdateSessionCalendarEventHandler(
            new StubRecords(), updateAccounts, new StubAdapter(), new StubEncryption(), BuildTokenRefresh(updateAccounts), NullLogger<UpdateSessionCalendarEventHandler>.Instance);
        var handler = new ScheduleUpdatedGoogleCalendarSyncHandler(update);

        var scheduleUpdated = new ScheduleUpdated(
            tenantId, new ScheduleSlotId(Guid.NewGuid()), Now, "Morning Vinyasa", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Online", SlotOwner.Studio(tenantId));

        await handler.HandleAsync(AnOutboxRowFor(scheduleUpdated), CancellationToken.None);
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

    // A FAKE, not a mock — the DoD's own wording ("against a fake Google Calendar adapter"). No live
    // Google call is ever reachable from this test.
    private sealed class StubAdapter : IGoogleCalendarAdapter
    {
        public List<GoogleCalendarEventPayload> InsertedPayloads { get; } = [];
        public List<(string EventId, GoogleCalendarEventPayload Payload)> UpdatedEventIds { get; } = [];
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
        {
            UpdatedEventIds.Add((eventId, payload));
            return Task.CompletedTask;
        }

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
