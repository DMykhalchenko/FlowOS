// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4434).
public sealed class SyncSlotToPractitionerCalendarCommandTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());
    private static readonly TenantId TenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New();

    private static async Task<(FakePractitionerIntegrationRepository Repository, PractitionerIntegration Integration)> SeedConnectedAsync()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(new { AccessToken = "access-token" });
        integration.MarkConnected(OAuthCredential.From(new FakePractitionerCredentialEncryptionService().Encrypt(payload, ActorId)));
        await repository.AddAsync(integration, CancellationToken.None);
        return (repository, integration);
    }

    [Fact]
    public async Task Prepare_NoIntegration_ReturnsNull()
    {
        var handler = new PreparePractitionerCalendarSyncHandler(
            new FakePractitionerIntegrationRepository(), new FakePractitionerCalendarSyncRecordRepository(),
            TestGoogleAccessTokens.For(new FakePractitionerIntegrationRepository()), NullLogger<PreparePractitionerCalendarSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarSyncCommand(ActorId, TenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Prepare_DisconnectedIntegration_ReturnsNull()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        await repository.AddAsync(integration, CancellationToken.None);
        var handler = new PreparePractitionerCalendarSyncHandler(
            repository, new FakePractitionerCalendarSyncRecordRepository(),
            TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarSyncCommand(ActorId, TenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Prepare_ConnectedIntegration_ReturnsAccessTokenAndIntegrationId()
    {
        var (repository, integration) = await SeedConnectedAsync();
        var handler = new PreparePractitionerCalendarSyncHandler(
            repository, new FakePractitionerCalendarSyncRecordRepository(),
            TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarSyncCommand(ActorId, TenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(integration.Id, result!.IntegrationId);
        Assert.Equal("access-token", result.AccessToken);
    }

    // Idempotent on redelivery (IOutboxEventHandler's at-least-once contract).
    [Fact]
    public async Task Prepare_AlreadySyncedRecord_ReturnsNull()
    {
        var (repository, integration) = await SeedConnectedAsync();
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var sessionId = Guid.NewGuid();
        var record = PractitionerCalendarSyncRecord.Create(TenantId, integration.Id, sessionId, DateTimeOffset.UtcNow);
        record.MarkSynced("google-event-1", DateTimeOffset.UtcNow);
        await records.AddAsync(record, CancellationToken.None);

        var handler = new PreparePractitionerCalendarSyncHandler(
            repository, records, TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarSyncCommand(ActorId, TenantId, sessionId), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Complete_WithGoogleEventId_CreatesRecord_AndMarksSynced()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var integrationId = PractitionerIntegrationId.New();
        var sessionId = Guid.NewGuid();
        var handler = new CompletePractitionerCalendarSyncHandler(records);

        await handler.HandleAsync(
            new CompletePractitionerCalendarSyncCommand(TenantId, integrationId, sessionId, "google-event-1", null), CancellationToken.None);

        var record = Assert.Single(records.All);
        Assert.Equal(CalendarSyncState.Synced, record.State);
        Assert.Equal("google-event-1", record.GoogleEventId);
        Assert.True(records.SaveChangesCalled);
    }

    [Fact]
    public async Task Complete_WithError_CreatesRecord_AndMarksFailed_AndIncrementsAttemptCount()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var integrationId = PractitionerIntegrationId.New();
        var sessionId = Guid.NewGuid();
        var handler = new CompletePractitionerCalendarSyncHandler(records);

        await handler.HandleAsync(
            new CompletePractitionerCalendarSyncCommand(TenantId, integrationId, sessionId, null, "google.rejected"), CancellationToken.None);

        var record = Assert.Single(records.All);
        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal("google.rejected", record.LastError);
        Assert.Equal(1, record.AttemptCount);
    }

    [Fact]
    public async Task PrepareDelete_NoRecord_ReturnsNull()
    {
        var handler = new PreparePractitionerCalendarDeleteHandler(
            new FakePractitionerCalendarSyncRecordRepository(), new FakePractitionerIntegrationRepository(),
            TestGoogleAccessTokens.For(new FakePractitionerIntegrationRepository()), NullLogger<PreparePractitionerCalendarDeleteHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarDeleteCommand(TenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task PrepareDelete_RecordNeverSynced_MarksDeleted_WithoutNeedingTheAdapter()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var sessionId = Guid.NewGuid();
        var record = PractitionerCalendarSyncRecord.Create(TenantId, PractitionerIntegrationId.New(), sessionId, DateTimeOffset.UtcNow);
        await records.AddAsync(record, CancellationToken.None);

        var handler = new PreparePractitionerCalendarDeleteHandler(
            records, new FakePractitionerIntegrationRepository(),
            TestGoogleAccessTokens.For(new FakePractitionerIntegrationRepository()), NullLogger<PreparePractitionerCalendarDeleteHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarDeleteCommand(TenantId, sessionId), CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(CalendarSyncState.Deleted, record.State);
    }

    [Fact]
    public async Task PrepareDelete_SyncedRecord_ReturnsGoogleEventIdAndAccessToken()
    {
        var (repository, integration) = await SeedConnectedAsync();
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var sessionId = Guid.NewGuid();
        var record = PractitionerCalendarSyncRecord.Create(TenantId, integration.Id, sessionId, DateTimeOffset.UtcNow);
        record.MarkSynced("google-event-1", DateTimeOffset.UtcNow);
        await records.AddAsync(record, CancellationToken.None);

        var handler = new PreparePractitionerCalendarDeleteHandler(
            records, repository, TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarDeleteHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarDeleteCommand(TenantId, sessionId), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("google-event-1", result!.GoogleEventId);
        Assert.Equal("access-token", result.AccessToken);
    }

    [Fact]
    public async Task CompleteDelete_Success_MarksDeleted()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var sessionId = Guid.NewGuid();
        var record = PractitionerCalendarSyncRecord.Create(TenantId, PractitionerIntegrationId.New(), sessionId, DateTimeOffset.UtcNow);
        record.MarkSynced("google-event-1", DateTimeOffset.UtcNow);
        await records.AddAsync(record, CancellationToken.None);
        var handler = new CompletePractitionerCalendarDeleteHandler(records);

        await handler.HandleAsync(new CompletePractitionerCalendarDeleteCommand(TenantId, sessionId, Success: true, Error: null), CancellationToken.None);

        Assert.Equal(CalendarSyncState.Deleted, record.State);
    }

    [Fact]
    public async Task CompleteDelete_Failure_MarksFailed_AndIncrementsAttemptCount()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var sessionId = Guid.NewGuid();
        var record = PractitionerCalendarSyncRecord.Create(TenantId, PractitionerIntegrationId.New(), sessionId, DateTimeOffset.UtcNow);
        record.MarkSynced("google-event-1", DateTimeOffset.UtcNow);
        await records.AddAsync(record, CancellationToken.None);
        var handler = new CompletePractitionerCalendarDeleteHandler(records);

        await handler.HandleAsync(new CompletePractitionerCalendarDeleteCommand(TenantId, sessionId, Success: false, Error: "google.delete_rejected"), CancellationToken.None);

        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal("google.delete_rejected", record.LastError);
        Assert.Equal(1, record.AttemptCount);
    }
}
