// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4434) — outbox
// consumer round-trip against a fake Google Calendar adapter, mirroring GoogleCalendarSyncHandlersTests'
// own convention for the studio shared-calendar consumer.
public sealed class PractitionerCalendarPushSyncHandlersTests
{
    // ScheduleSlot.Create refuses a start in the past (schedule.slot_start_in_past) — unlike
    // GoogleCalendarSyncHandlersTests' own fixed historical Now (that suite never creates a ScheduleSlot,
    // only the domain events), this suite must anchor to the real clock.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static OutboxMessage AnOutboxRowFor(object domainEvent) =>
        OutboxMessage.For(null, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), Now);

    private static ScheduleSlot ASlot(TenantId tenantId, StudioInstructorId? instructorId, out ScheduleSlotId slotId)
    {
        var slot = ScheduleSlot.Create(
            tenantId, "Morning Vinyasa",
            new TimeRange(Now.AddDays(1), Now.AddDays(1).AddHours(1)),
            10, "Yoga", HallId.New(), instructorId);
        slotId = slot.Id;
        return slot;
    }

    private static StudioInstructor ALinkedInstructor(TenantId tenantId, PlatformActorId actorId, out StudioInstructorId instructorId)
    {
        var instructor = StudioInstructor.Create(tenantId, "Teacher");
        instructor.LinkActor(actorId);
        instructorId = instructor.Id;
        return instructor;
    }

    private static PractitionerIntegration ConnectedIntegration(PlatformActorId actorId)
    {
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(new { AccessToken = "access-token", RefreshToken = "refresh-token" });
        integration.MarkConnected(OAuthCredential.From(new StubEncryption().Encrypt(payload, actorId)));
        return integration;
    }

    private static PractitionerFlowOsCalendar FlowOsCalendar(FakePractitionerIntegrationRepository integrations, StubAdapter adapter, PractitionerGoogleAccessTokens? tokens = null)
        => new(
            adapter, Calls(integrations, tokens ?? Tokens(integrations)), new SetPractitionerFlowOsCalendarHandler(integrations),
            integrations, tokens ?? Tokens(integrations), TimeProvider.System);

    private static SlotInstructorAssignedPractitionerCalendarSyncHandler InsertHandler(
        FakeScheduleSlotRepository slots, FakeStudioInstructorRepository instructors,
        FakePractitionerIntegrationRepository integrations, FakePractitionerCalendarSyncRecordRepository records, StubAdapter adapter,
        FakeEventPublisher? events = null, PractitionerGoogleAccessTokens? tokens = null)
        => new(
            new GetSlotForEditHandler(slots),
            new GetStudioInstructorsHandler(instructors),
            new PreparePractitionerCalendarSyncHandler(integrations, records, Tokens(integrations), NullLogger<PreparePractitionerCalendarSyncHandler>.Instance),
            new CompletePractitionerCalendarSyncHandler(records),
            adapter,
            Calls(integrations, tokens ?? Tokens(integrations)),
            events ?? new FakeEventPublisher(),
            FlowOsCalendar(integrations, adapter, tokens));

    private static ClassCancelledPractitionerCalendarSyncHandler DeleteHandler(
        FakePractitionerCalendarSyncRecordRepository records, FakePractitionerIntegrationRepository integrations, StubAdapter adapter,
        FakeEventPublisher? events = null, PractitionerGoogleAccessTokens? tokens = null)
        => new(
            new PreparePractitionerCalendarDeleteHandler(records, integrations, Tokens(integrations), NullLogger<PreparePractitionerCalendarDeleteHandler>.Instance),
            new CompletePractitionerCalendarDeleteHandler(records),
            adapter,
            Calls(integrations, tokens ?? Tokens(integrations)),
            integrations,
            events ?? new FakeEventPublisher());

    // #4570 — the push path gets the same one-refresh-one-retry as the pull job. It records no Degraded
    // of its own (the 15-minute sweep owns that lifecycle), so what a 401 decides here is whether this
    // cycle writes a Synced record or a Failed one.
    [Fact]
    public async Task SlotInstructorAssigned_Google401_RefreshesOnceAndRetries_RecordsSynced()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId, out var instructorId);
        var slot = ASlot(tenantId, instructorId, out var slotId);
        var integration = ConnectedIntegration(actorId);

        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = StubAdapter.UnauthorizedInserts(1);
        var oauth = new CountingGoogleOAuthClient();
        var events = new FakeEventPublisher();
        var handler = InsertHandler(
            new FakeScheduleSlotRepository(slot), new FakeStudioInstructorRepository([instructor]),
            integrations, records, adapter, events, RefreshingTokens(integrations, oauth));

        await handler.HandleAsync(AnOutboxRowFor(new SlotInstructorAssigned(tenantId, slotId, instructorId, Now)), CancellationToken.None);

        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(2, adapter.InsertCalls);
        Assert.Single(adapter.InsertedPayloads);
        Assert.Equal(CalendarSyncState.Synced, Assert.Single(records.All).State);
        Assert.Empty(events.Failed);
    }

    // A 401 that survives the refresh is reported, not refreshed a second time.
    [Fact]
    public async Task SlotInstructorAssigned_Google401Twice_DoesNotRefreshAgain_AndRecordsFailed()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId, out var instructorId);
        var slot = ASlot(tenantId, instructorId, out var slotId);
        var integration = ConnectedIntegration(actorId);

        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = StubAdapter.UnauthorizedInserts(2);
        var oauth = new CountingGoogleOAuthClient();
        var events = new FakeEventPublisher();
        var handler = InsertHandler(
            new FakeScheduleSlotRepository(slot), new FakeStudioInstructorRepository([instructor]),
            integrations, records, adapter, events, RefreshingTokens(integrations, oauth));

        await handler.HandleAsync(AnOutboxRowFor(new SlotInstructorAssigned(tenantId, slotId, instructorId, Now)), CancellationToken.None);

        Assert.Equal(1, oauth.RefreshCalls);
        Assert.Equal(2, adapter.InsertCalls);
        Assert.Empty(adapter.InsertedPayloads);
        Assert.Equal(CalendarSyncState.Failed, Assert.Single(records.All).State);
        Assert.Single(events.Failed);
    }

    [Fact]
    public async Task SlotInstructorAssigned_LinkedInstructor_ConnectedIntegration_InsertsAGoogleEvent_AndCreatesASyncedRecord()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId, out var instructorId);
        var slot = ASlot(tenantId, instructorId, out var slotId);
        var integration = ConnectedIntegration(actorId);

        var slots = new FakeScheduleSlotRepository(slot);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var handler = InsertHandler(slots, instructors, integrations, records, adapter, events);

        var domainEvent = new SlotInstructorAssigned(tenantId, slotId, instructorId, Now);
        await handler.HandleAsync(AnOutboxRowFor(domainEvent), CancellationToken.None);

        var inserted = Assert.Single(adapter.InsertedPayloads);
        Assert.Equal("Morning Vinyasa", inserted.Title);

        var record = Assert.Single(records.All);
        Assert.Equal(CalendarSyncState.Synced, record.State);
        Assert.Equal(integration.Id, record.PractitionerIntegrationId);

        var completed = Assert.Single(events.Completed);
        Assert.Equal(actorId, completed.ActorId);
        Assert.Equal(integration.Id, completed.IntegrationId);
        Assert.Equal(1, completed.SessionsPushed);
        Assert.Equal(0, completed.BusyBlocksDetected);
        Assert.Equal(0, completed.ConflictsDetected);
        Assert.Empty(events.Failed);
    }

    [Fact]
    public async Task SlotInstructorAssigned_UnlinkedInstructor_DoesNothing_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var instructor = StudioInstructor.Create(tenantId, "Teacher");
        var slot = ASlot(tenantId, instructor.Id, out var slotId);

        var slots = new FakeScheduleSlotRepository(slot);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var integrations = new FakePractitionerIntegrationRepository([]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var handler = InsertHandler(slots, instructors, integrations, records, adapter, events);

        var domainEvent = new SlotInstructorAssigned(tenantId, slotId, instructor.Id, Now);
        await handler.HandleAsync(AnOutboxRowFor(domainEvent), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
        Assert.Empty(records.All);
        Assert.Empty(events.Completed);
        Assert.Empty(events.Failed);
    }

    [Fact]
    public async Task SlotInstructorAssigned_LinkedInstructor_NoIntegration_DoesNothing_AndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId, out var instructorId);
        var slot = ASlot(tenantId, instructorId, out var slotId);

        var slots = new FakeScheduleSlotRepository(slot);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var integrations = new FakePractitionerIntegrationRepository([]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var handler = InsertHandler(slots, instructors, integrations, records, adapter, events);

        var domainEvent = new SlotInstructorAssigned(tenantId, slotId, instructorId, Now);
        await handler.HandleAsync(AnOutboxRowFor(domainEvent), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
        Assert.Empty(records.All);
        Assert.Empty(events.Completed);
        Assert.Empty(events.Failed);
    }

    // Multi-studio aggregation onto the practitioner's single personal calendar (#4399): two different
    // tenants' sessions both resolve to the SAME PractitionerIntegration — nothing beyond the natural
    // (PractitionerIntegrationId, TenantId, SessionId) key is needed for this.
    [Fact]
    public async Task SlotInstructorAssigned_AcrossTwoStudios_BothSyncOntoTheSamePractitionerIntegration()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedIntegration(actorId);
        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();

        var tenantA = TenantId.New();
        var instructorA = ALinkedInstructor(tenantA, actorId, out var instructorIdA);
        var slotA = ASlot(tenantA, instructorIdA, out var slotIdA);
        var handlerA = InsertHandler(new FakeScheduleSlotRepository(slotA), new FakeStudioInstructorRepository([instructorA]), integrations, records, adapter);
        await handlerA.HandleAsync(AnOutboxRowFor(new SlotInstructorAssigned(tenantA, slotIdA, instructorIdA, Now)), CancellationToken.None);

        var tenantB = TenantId.New();
        var instructorB = ALinkedInstructor(tenantB, actorId, out var instructorIdB);
        var slotB = ASlot(tenantB, instructorIdB, out var slotIdB);
        var handlerB = InsertHandler(new FakeScheduleSlotRepository(slotB), new FakeStudioInstructorRepository([instructorB]), integrations, records, adapter);
        await handlerB.HandleAsync(AnOutboxRowFor(new SlotInstructorAssigned(tenantB, slotIdB, instructorIdB, Now)), CancellationToken.None);

        Assert.Equal(2, records.All.Count);
        Assert.All(records.All, r => Assert.Equal(integration.Id, r.PractitionerIntegrationId));
        Assert.Equal(2, adapter.InsertedPayloads.Count);
    }

    [Fact]
    public async Task SlotInstructorAssigned_WhenInsertFails_MarksTheRecordFailed_AndIncrementsAttemptCount()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId, out var instructorId);
        var slot = ASlot(tenantId, instructorId, out var slotId);
        var integration = ConnectedIntegration(actorId);

        var slots = new FakeScheduleSlotRepository(slot);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = StubAdapter.Failing();
        var events = new FakeEventPublisher();
        var handler = InsertHandler(slots, instructors, integrations, records, adapter, events);

        await handler.HandleAsync(AnOutboxRowFor(new SlotInstructorAssigned(tenantId, slotId, instructorId, Now)), CancellationToken.None);

        var record = Assert.Single(records.All);
        Assert.Equal(CalendarSyncState.Failed, record.State);
        Assert.Equal(1, record.AttemptCount);
        Assert.Equal("google.insert_rejected", record.LastError);

        var failed = Assert.Single(events.Failed);
        Assert.Equal(actorId, failed.ActorId);
        Assert.Equal(integration.Id, failed.IntegrationId);
        Assert.Equal("google.insert_rejected", failed.Reason);
        Assert.Empty(events.Completed);
    }

    [Fact]
    public async Task ClassCancelled_WithASyncedRecord_DeletesTheGoogleEvent_AndMarksDeleted()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var actorId = PlatformActorId.New();
        var integration = ConnectedIntegration(actorId);
        var record = PractitionerCalendarSyncRecord.Create(tenantId, integration.Id, sessionId, Now);
        record.MarkSynced("google-event-1", Now.AddMinutes(1));

        var records = new FakePractitionerCalendarSyncRecordRepository();
        await records.AddAsync(record, CancellationToken.None);
        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var handler = DeleteHandler(records, integrations, adapter, events);

        await handler.HandleAsync(
            AnOutboxRowFor(new ClassCancelled(tenantId, new ScheduleSlotId(sessionId), Now, "host_cancelled", true)), CancellationToken.None);

        Assert.Equal(["google-event-1"], adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, record.State);

        var completed = Assert.Single(events.Completed);
        Assert.Equal(actorId, completed.ActorId);
        Assert.Equal(integration.Id, completed.IntegrationId);
        Assert.Equal(1, completed.SessionsPushed);
        Assert.Empty(events.Failed);
    }

    [Fact]
    public async Task ClassCancelled_WithNoSyncRecord_DoesNothing_AndDoesNotThrow()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var integrations = new FakePractitionerIntegrationRepository([]);
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var handler = DeleteHandler(records, integrations, adapter, events);

        await handler.HandleAsync(
            AnOutboxRowFor(new ClassCancelled(TenantId.New(), new ScheduleSlotId(Guid.NewGuid()), Now, "host_cancelled", true)), CancellationToken.None);

        Assert.Empty(adapter.DeletedEventIds);
        Assert.Empty(events.Completed);
        Assert.Empty(events.Failed);
    }

    [Fact]
    public async Task ClassCancelled_RecordNeverSynced_MarksDeleted_WithoutCallingGoogle()
    {
        var tenantId = TenantId.New();
        var sessionId = Guid.NewGuid();
        var integrationId = PractitionerIntegrationId.New();
        var record = PractitionerCalendarSyncRecord.Create(tenantId, integrationId, sessionId, Now);

        var records = new FakePractitionerCalendarSyncRecordRepository();
        await records.AddAsync(record, CancellationToken.None);
        var integrations = new FakePractitionerIntegrationRepository([]);
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var handler = DeleteHandler(records, integrations, adapter, events);

        await handler.HandleAsync(
            AnOutboxRowFor(new ClassCancelled(tenantId, new ScheduleSlotId(sessionId), Now, "host_cancelled", true)), CancellationToken.None);

        Assert.Empty(adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, record.State);
        Assert.Empty(events.Completed);
        Assert.Empty(events.Failed);
    }

    private sealed class FakeScheduleSlotRepository(ScheduleSlot seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(seeded.Id == id && seeded.TenantId == tenantId ? seeded : null);
        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOnlineByOwnerAsync(SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct, ScheduleSlotId? excludeSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId? hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeStudioInstructorRepository(IReadOnlyList<StudioInstructor> seeded) : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<StudioInstructor>)seeded.Where(i => i.TenantId == tenantId).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakePractitionerIntegrationRepository(IReadOnlyList<PractitionerIntegration> seeded) : IPractitionerIntegrationRepository
    {
        private readonly List<PractitionerIntegration> _store = seeded.ToList();

        public Task<PractitionerIntegration?> FindAsync(PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(i => i.ActorId == actorId && i.Provider == provider));
        public Task<PractitionerIntegration?> FindByIdAsync(PractitionerIntegrationId id, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(i => i.Id == id));
        public Task<IReadOnlyList<PractitionerIntegration>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerIntegration>> GetAllConnectedAsync(PractitionerIntegrationProvider provider, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerIntegration integration, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private static ScheduleCreatedStudioLessPractitionerCalendarSyncHandler StudioLessHandler(
        FakePractitionerCalendarSyncRecordRepository records, FakePractitionerIntegrationRepository integrations, StubAdapter adapter,
        FakeEventPublisher? events = null)
        => new(
            new PreparePractitionerCalendarSyncHandler(integrations, records, Tokens(integrations), NullLogger<PreparePractitionerCalendarSyncHandler>.Instance),
            new CompletePractitionerCalendarSyncHandler(records),
            adapter,
            Calls(integrations, Tokens(integrations)),
            events ?? new FakeEventPublisher(),
            TimeProvider.System,
            FlowOsCalendar(integrations, adapter));

    private static ScheduleCreated AStudioLessClass(PlatformActorId owner, ScheduleSlotId slotId) =>
        new(null, slotId, Now, 10, "Morning yoga", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Kyiv, Khreshchatyk 1", null, SlotOwner.Practitioner(owner));

    // G3 (#10257): the class of a teacher with no studio reaches their own Google Calendar.
    [Fact]
    public async Task ScheduleCreated_WithNoStudio_PushesTheClassToTheOwnersCalendar_UnderANullTenantRecord()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedIntegration(actorId);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var events = new FakeEventPublisher();
        var slotId = new ScheduleSlotId(Guid.NewGuid());

        await StudioLessHandler(records, new FakePractitionerIntegrationRepository([integration]), adapter, events)
            .HandleAsync(AnOutboxRowFor(AStudioLessClass(actorId, slotId)), CancellationToken.None);

        var payload = Assert.Single(adapter.InsertedPayloads);
        Assert.Equal("Morning yoga", payload.Title);
        Assert.Equal("Kyiv, Khreshchatyk 1", payload.Location);
        var record = Assert.Single(records.All);
        Assert.Null(record.TenantId);
        Assert.Equal(slotId.Value, record.SessionId);
        Assert.Equal(CalendarSyncState.Synced, record.State);
        Assert.Single(events.Completed);
    }

    [Fact]
    public async Task ScheduleCreated_WithNoStudio_RedeliveredTwice_PushesOnce()
    {
        var actorId = PlatformActorId.New();
        var integrations = new FakePractitionerIntegrationRepository([ConnectedIntegration(actorId)]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var handler = StudioLessHandler(records, integrations, adapter);
        var row = AnOutboxRowFor(AStudioLessClass(actorId, new ScheduleSlotId(Guid.NewGuid())));

        await handler.HandleAsync(row, CancellationToken.None);
        await handler.HandleAsync(row, CancellationToken.None);

        Assert.Single(adapter.InsertedPayloads);
        Assert.Single(records.All);
    }

    [Fact]
    public async Task ScheduleCreated_WithNoStudio_AndNoConnectedCalendar_DoesNothing()
    {
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();

        await StudioLessHandler(records, new FakePractitionerIntegrationRepository([]), adapter)
            .HandleAsync(AnOutboxRowFor(AStudioLessClass(PlatformActorId.New(), new ScheduleSlotId(Guid.NewGuid()))), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
        Assert.Empty(records.All);
    }

    // A class that has a studio is the other handler's, never this one's — otherwise it would reach Google twice.
    [Fact]
    public async Task ScheduleCreated_WithAStudio_IsLeftToTheInstructorHandler()
    {
        var actorId = PlatformActorId.New();
        var tenantId = TenantId.New();
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var hosted = new ScheduleCreated(
            tenantId, new ScheduleSlotId(Guid.NewGuid()), Now, 10, "Hosted", Now.AddDays(1), Now.AddDays(1).AddHours(1), "Studio A", null, SlotOwner.Practitioner(actorId));

        await StudioLessHandler(records, new FakePractitionerIntegrationRepository([ConnectedIntegration(actorId)]), adapter)
            .HandleAsync(AnOutboxRowFor(hosted), CancellationToken.None);

        Assert.Empty(adapter.InsertedPayloads);
        Assert.Empty(records.All);
    }

    [Fact]
    public async Task ClassCancelled_WithNoStudio_DeletesTheEventOfTheNullTenantRecord()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedIntegration(actorId);
        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var slotId = new ScheduleSlotId(Guid.NewGuid());
        await StudioLessHandler(records, integrations, adapter)
            .HandleAsync(AnOutboxRowFor(AStudioLessClass(actorId, slotId)), CancellationToken.None);

        await DeleteHandler(records, integrations, adapter)
            .HandleAsync(AnOutboxRowFor(new ClassCancelled(null, slotId, Now, "host_cancelled", true)), CancellationToken.None);

        Assert.Single(adapter.DeletedEventIds);
        Assert.Equal(CalendarSyncState.Deleted, Assert.Single(records.All).State);
    }

    // G3 (#10257): a connection made with the non-sensitive scopes writes to ITS OWN calendar, created once.
    [Fact]
    public async Task ScheduleCreated_WithNoStudio_OnAnAppCalendarConnection_WritesToTheSecondaryCalendar_CreatedOnce()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedIntegration(actorId);
        var integrations = new FakePractitionerIntegrationRepository([integration]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var handler = StudioLessHandler(records, integrations, adapter);

        await handler.HandleAsync(AnOutboxRowFor(AStudioLessClass(actorId, new ScheduleSlotId(Guid.NewGuid()))), CancellationToken.None);
        await handler.HandleAsync(AnOutboxRowFor(AStudioLessClass(actorId, new ScheduleSlotId(Guid.NewGuid()))), CancellationToken.None);

        Assert.True(integration.UsesAppCalendar);
        Assert.Equal(1, adapter.CreatedCalendars);
        Assert.Equal("flowos-calendar-1", integration.FlowOsCalendarId);
        Assert.Equal(["flowos-calendar-1", "flowos-calendar-1"], adapter.InsertedIntoCalendars);
        Assert.All(records.All, r => Assert.Equal("flowos-calendar-1", r.GoogleCalendarId));
    }

    // A connection made before the move keeps the primary calendar and nothing is created on its account.
    [Fact]
    public async Task ScheduleCreated_WithNoStudio_OnALegacyConnection_StaysOnThePrimaryCalendar()
    {
        var actorId = PlatformActorId.New();
        var integration = ConnectedIntegration(actorId);
        typeof(PractitionerIntegration).GetProperty(nameof(PractitionerIntegration.UsesAppCalendar))!.SetValue(integration, false);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();

        await StudioLessHandler(records, new FakePractitionerIntegrationRepository([integration]), adapter)
            .HandleAsync(AnOutboxRowFor(AStudioLessClass(actorId, new ScheduleSlotId(Guid.NewGuid()))), CancellationToken.None);

        Assert.Equal(0, adapter.CreatedCalendars);
        Assert.Equal(["primary"], adapter.InsertedIntoCalendars);
        Assert.Null(Assert.Single(records.All).GoogleCalendarId);
    }

    [Fact]
    public async Task ClassCancelled_DeletesFromTheCalendarTheEventWasWrittenTo()
    {
        var actorId = PlatformActorId.New();
        var integrations = new FakePractitionerIntegrationRepository([ConnectedIntegration(actorId)]);
        var records = new FakePractitionerCalendarSyncRecordRepository();
        var adapter = new StubAdapter();
        var slotId = new ScheduleSlotId(Guid.NewGuid());
        await StudioLessHandler(records, integrations, adapter)
            .HandleAsync(AnOutboxRowFor(AStudioLessClass(actorId, slotId)), CancellationToken.None);

        await DeleteHandler(records, integrations, adapter)
            .HandleAsync(AnOutboxRowFor(new ClassCancelled(null, slotId, Now, "host_cancelled", true)), CancellationToken.None);

        Assert.Equal(["flowos-calendar-1"], adapter.DeletedFromCalendars);
    }

    private sealed class FakePractitionerCalendarSyncRecordRepository : IPractitionerCalendarSyncRecordRepository
    {
        private readonly List<PractitionerCalendarSyncRecord> _store = [];
        public IReadOnlyList<PractitionerCalendarSyncRecord> All => _store;

        public Task<PractitionerCalendarSyncRecord?> FindAsync(PractitionerIntegrationId practitionerIntegrationId, TenantId? tenantId, Guid sessionId, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(r => r.PractitionerIntegrationId == practitionerIntegrationId && r.TenantId == tenantId && r.SessionId == sessionId));

        public Task<PractitionerCalendarSyncRecord?> FindByTenantAndSessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(r => r.TenantId == tenantId && r.SessionId == sessionId));

        public Task AddAsync(PractitionerCalendarSyncRecord record, CancellationToken ct)
        {
            _store.Add(record);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeEventPublisher : IPractitionerCalendarSyncEventPublisher
    {
        public List<PractitionerCalendarSyncCompleted> Completed { get; } = [];
        public List<PractitionerCalendarSyncFailed> Failed { get; } = [];

        public Task PublishAsync(PractitionerCalendarSyncCompleted syncCompleted, CancellationToken cancellationToken)
        {
            Completed.Add(syncCompleted);
            return Task.CompletedTask;
        }

        public Task PublishAsync(PractitionerCalendarSyncFailed syncFailed, CancellationToken cancellationToken)
        {
            Failed.Add(syncFailed);
            return Task.CompletedTask;
        }
    }

    // A FAKE, not a mock — no live Google call is ever reachable from this test.
    private sealed class StubAdapter : IGoogleCalendarAdapter
    {
        private readonly bool _insertThrows;
        private readonly int _unauthorizedInserts;
        public List<GoogleCalendarEventPayload> InsertedPayloads { get; } = [];
        public List<string> DeletedEventIds { get; } = [];
        public List<string> DeletedFromCalendars { get; } = [];
        public List<string> InsertedIntoCalendars { get; } = [];
        public int CreatedCalendars { get; private set; }
        public int InsertCalls { get; private set; }

        private StubAdapter(bool insertThrows, int unauthorizedInserts = 0)
        {
            _insertThrows = insertThrows;
            _unauthorizedInserts = unauthorizedInserts;
        }

        public StubAdapter() : this(false) { }
        public static StubAdapter Failing() => new(insertThrows: true);

        // #4570 — answers 401 for the first <paramref name="calls"/> inserts, then succeeds.
        public static StubAdapter UnauthorizedInserts(int calls) => new(insertThrows: false, unauthorizedInserts: calls);

        public Task<string> InsertEventAsync(string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken ct, bool tagAsFlowOsOwned = false)
        {
            InsertCalls++;
            if (InsertCalls <= _unauthorizedInserts)
                throw new GoogleCalendarApiException(401, "{\"error\":\"invalid_credentials\"}");

            if (_insertThrows)
                throw new InvalidOperationException("google.insert_rejected");

            InsertedPayloads.Add(payload);
            InsertedIntoCalendars.Add(calendarId);
            return Task.FromResult("google-event-" + Guid.NewGuid());
        }

        public Task UpdateEventAsync(string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken ct, bool tagAsFlowOsOwned = false)
            => Task.CompletedTask;

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken ct)
            => throw new NotSupportedException();

        public Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken ct)
        {
            DeletedEventIds.Add(eventId);
            DeletedFromCalendars.Add(calendarId);
            return Task.CompletedTask;
        }

        public Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken ct)
        {
            CreatedCalendars++;
            return Task.FromResult("flowos-calendar-" + CreatedCalendars);
        }

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken ct)
            => throw new NotSupportedException();

        public Task PingAsync(string accessToken, string calendarId, CancellationToken ct) => throw new NotSupportedException();
    }


    // #4562 — the credential read paths now resolve through PractitionerGoogleAccessTokens. The OAuth
    // client here has no refresh behaviour configured and THROWS if a refresh is attempted, so a test
    // covering a live (non-expired) token fails loudly if the resolver ever refreshes unconditionally.
    // #4570 — the one-refresh-one-retry wrapper both push handlers now call Google through. Defaults to
    // the NoRefreshGoogleOAuthClient-backed Tokens above, so a test that does not expect a refresh fails
    // loudly if one happens.
    private static PractitionerGoogleCalendarCall Calls(
        IPractitionerIntegrationRepository integrations, PractitionerGoogleAccessTokens tokens)
        => new(integrations, tokens, NullLogger<PractitionerGoogleCalendarCall>.Instance);

    private static PractitionerGoogleAccessTokens Tokens(IPractitionerIntegrationRepository integrations)
        => new(new StubEncryption(), new NoRefreshGoogleOAuthClient(), integrations,
            NullLogger<PractitionerGoogleAccessTokens>.Instance);

    private static PractitionerGoogleAccessTokens RefreshingTokens(
        IPractitionerIntegrationRepository integrations, CountingGoogleOAuthClient oauth)
        => new(new StubEncryption(), oauth, integrations, NullLogger<PractitionerGoogleAccessTokens>.Instance);

    // #4570 — see PractitionerCalendarPullSyncTests' copy: a client that refreshes and counts, because
    // "exactly one refresh" is the property under test and only a counter can tell it from a loop.
    private sealed class CountingGoogleOAuthClient : IGoogleOAuthClient
    {
        public int RefreshCalls { get; private set; }

        public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        {
            RefreshCalls++;
            return Task.FromResult(new GoogleOAuthTokenResult("refreshed-access-token", null, 3600));
        }

        public Task RevokeAsync(string token, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class NoRefreshGoogleOAuthClient : IGoogleOAuthClient
    {
        public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
            => throw new NotSupportedException("A refresh was attempted where the test expected a live token.");

        public Task RevokeAsync(string token, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, PlatformActorId actorId) => ciphertext.StartsWith("enc:", StringComparison.Ordinal) ? ciphertext[4..] : ciphertext;
    }
}
