// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435) — pull
// sync and read-only conflict surfacing. SCOPE CUT (Q1, owner decision 2026-08-25): this surfaces a
// conflict indicator only — it never writes into Scheduling and never auto-cancels a session;
// booking-time enforcement is deferred to #4431.
public sealed class PractitionerCalendarPullSyncTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // A conflicts handler wired to no commitments at all (GetTeacherCommitmentsHandler short-circuits on
    // an empty instructor lookup before ever touching the slot repository) — good enough for the job
    // tests below, which only care that a Completed/Failed event fires with the right BusyBlocksDetected
    // count, not that conflict detection itself finds anything.
    private static GetPractitionerCalendarConflictsHandler NoOpConflictsHandler(FakeBusyBlockRepository blocks) =>
        new(
            new GetPractitionerCalendarBusyBlocksHandler(blocks),
            new GetTeacherCommitmentsHandler(
                new FakeStudioInstructorRepository([]),
                new FakeScheduleSlotRepository(ASlot(TenantId.New(), new StudioInstructorId(Guid.NewGuid()), Now.AddDays(1), Now.AddDays(1).AddHours(1)))),
            new FakePractitionerAvailabilityRepository());

    private static PractitionerIntegration Connected(PlatformActorId actorId)
    {
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(new { AccessToken = "access-token" });
        integration.MarkConnected(OAuthCredential.From(new StubEncryption().Encrypt(payload, actorId)));
        return integration;
    }

    // Integration test: periodic pull-sync -> PractitionerCalendarBusyBlock round trip against a fake
    // IGoogleCalendarAdapter. The adapter itself is responsible for excluding FlowOS-tagged events from
    // ListBusyBlocksAsync's result (#4433, GoogleCalendarAdapterTests) — this job only ever sees, and
    // persists, whatever the adapter hands back, so a tagged event never reaches this test at all.
    [Fact]
    public async Task RunAsync_ConnectedIntegration_PersistsBusyBlocksFromTheAdapter()
    {
        var actorId = PlatformActorId.New();
        var integration = Connected(actorId);
        var integrations = new FakeIntegrationRepository([integration]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.Returning(new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));

        var events = new FakeEventPublisher();
        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, new StubEncryption(), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            NoOpConflictsHandler(blocks),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(1, synced);
        var block = Assert.Single(blocks.All);
        Assert.Equal(integration.Id, block.PractitionerIntegrationId);
        Assert.Equal(actorId, block.ActorId);
        Assert.Equal(Now.AddDays(1), block.StartUtc);

        var completed = Assert.Single(events.Completed);
        Assert.Equal(actorId, completed.ActorId);
        Assert.Equal(integration.Id, completed.IntegrationId);
        Assert.Equal(1, completed.BusyBlocksDetected);
        Assert.Equal(0, completed.ConflictsDetected);
        Assert.Empty(events.Failed);
    }

    [Fact]
    public async Task RunAsync_NoConnectedIntegrations_DoesNothing()
    {
        var blocks = new FakeBusyBlockRepository();
        var events = new FakeEventPublisher();
        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(new FakeIntegrationRepository([]), new StubEncryption(), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            StubAdapter.Returning(),
            NoOpConflictsHandler(blocks),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(0, synced);
        Assert.Empty(events.Completed);
        Assert.Empty(events.Failed);
    }

    // One integration's adapter failure must not abort the whole run.
    [Fact]
    public async Task RunAsync_OneIntegrationFails_OthersStillSync()
    {
        var actorA = PlatformActorId.New();
        var actorB = PlatformActorId.New();
        var integrationA = Connected(actorA);
        var integrationB = Connected(actorB);
        var integrations = new FakeIntegrationRepository([integrationA, integrationB]);
        var blocks = new FakeBusyBlockRepository();
        var adapter = StubAdapter.FailingFor(integrationA.Id, new GoogleCalendarBusyBlock(Now.AddDays(1), Now.AddDays(1).AddHours(1)));
        var events = new FakeEventPublisher();

        var job = new PractitionerCalendarPullSyncJob(
            new PreparePractitionerCalendarPullSyncHandler(integrations, new StubEncryption(), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance),
            new CompletePractitionerCalendarPullSyncHandler(blocks),
            adapter,
            NoOpConflictsHandler(blocks),
            events,
            NullLogger<PractitionerCalendarPullSyncJob>.Instance);

        var synced = await job.RunAsync(Now, CancellationToken.None);

        Assert.Equal(1, synced);
        var block = Assert.Single(blocks.All);
        Assert.Equal(integrationB.Id, block.PractitionerIntegrationId);

        var failed = Assert.Single(events.Failed);
        Assert.Equal(integrationA.Id, failed.IntegrationId);
        var completed = Assert.Single(events.Completed);
        Assert.Equal(integrationB.Id, completed.IntegrationId);
    }

    private static ScheduleSlot ASlot(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset start, DateTimeOffset end)
        => ScheduleSlot.Create(tenantId, "Morning Vinyasa", new TimeRange(start, end), 10, "Yoga", HallId.New(), instructorId);

    private static StudioInstructor ALinkedInstructor(TenantId tenantId, PlatformActorId actorId)
    {
        var instructor = StudioInstructor.Create(tenantId, "Teacher");
        instructor.LinkActor(actorId);
        return instructor;
    }

    [Fact]
    public async Task Conflicts_BusyBlockOverlapsSession_SurfacesAConflict()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId);
        var slot = ASlot(tenantId, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var busyBlockRepo = new FakeBusyBlockRepository();
        busyBlockRepo.Seed(PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), Now.AddDays(1), Now.AddDays(1).AddMinutes(30), Now));

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(busyBlockRepo),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            new FakePractitionerAvailabilityRepository());

        var result = await handler.HandleAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), CancellationToken.None);

        var conflict = Assert.Single(result);
        Assert.Equal(slot.Id.Value, conflict.SessionId);
        Assert.Equal(tenantId.Value, conflict.TenantId);
    }

    [Fact]
    public async Task Conflicts_BusyBlockDoesNotOverlap_SurfacesNoConflict()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId);
        var slot = ASlot(tenantId, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var busyBlockRepo = new FakeBusyBlockRepository();
        // Busy on a different day entirely.
        busyBlockRepo.Seed(PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), Now.AddDays(5), Now.AddDays(5).AddHours(1), Now));

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(busyBlockRepo),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            new FakePractitionerAvailabilityRepository());

        var result = await handler.HandleAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), CancellationToken.None);

        Assert.Empty(result);
    }

    // #4488 — HandleForStudioAsync now composes on PractitionerAvailability (#4479), not the raw
    // busy-block read: cross-tenant isolation (#4435 DoD / epic #4431 AC4) — the SAME actor's
    // platform-wide Unavailable range must never leak which OTHER studio's session it collides with when
    // queried from a different tenant.
    [Fact]
    public async Task Conflicts_ForStudio_OnlyReturnsThatTenants_AndNeverAnotherTenants()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantA, actorId);
        var slot = ASlot(tenantA, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(
            Now, Now.AddDays(2), [new TimeRange(Now.AddDays(1), Now.AddDays(1).AddMinutes(30))], Now);
        availability.Add(unavailable);

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(new FakeBusyBlockRepository()),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            availability);

        var query = new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2));

        var forA = await handler.HandleForStudioAsync(query, tenantA, CancellationToken.None);
        var forB = await handler.HandleForStudioAsync(query, tenantB, CancellationToken.None);

        Assert.Single(forA);
        Assert.Empty(forB);
    }

    // #4488 DoD: proves the reconciliation actually changed behavior — HandleForStudioAsync now finds a
    // conflict PractitionerAvailability records even though the raw busy-block read (what it used to
    // compose on) has nothing for this actor at all, e.g. because a pull-sync run already superseded the
    // busy-block row for this window while its availability write landed.
    [Fact]
    public async Task Conflicts_ForStudio_FindsConflictFromAvailability_EvenWhenNoRawBusyBlockExists()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var instructor = ALinkedInstructor(tenantId, actorId);
        var slot = ASlot(tenantId, instructor.Id, Now.AddDays(1), Now.AddDays(1).AddHours(1));

        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(
            Now, Now.AddDays(2), [new TimeRange(Now.AddDays(1), Now.AddDays(1).AddMinutes(30))], Now);
        availability.Add(unavailable);

        // Deliberately empty — the old busy-block-based composition would have found nothing here.
        var busyBlockRepo = new FakeBusyBlockRepository();

        var handler = new GetPractitionerCalendarConflictsHandler(
            new GetPractitionerCalendarBusyBlocksHandler(busyBlockRepo),
            new GetTeacherCommitmentsHandler(new FakeStudioInstructorRepository([instructor]), new FakeScheduleSlotRepository(slot)),
            availability);

        var forStudio = await handler.HandleForStudioAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), tenantId, CancellationToken.None);
        var forPractitioner = await handler.HandleAsync(
            new GetPractitionerCalendarConflictsQuery(actorId, Now, Now.AddDays(2)), CancellationToken.None);

        Assert.Single(forStudio);
        // The practitioner's own view intentionally stays on the raw busy-block read (owner decision,
        // partial compose) — it does NOT pick up the availability-only range.
        Assert.Empty(forPractitioner);
    }

    // Structural enforcement (mirrors PractitionerCalendarBusyBlockTests.CarriesNoCalendarContentFields):
    // the studio-admin-facing DTO must never carry a personal-event content or reason field, so a later
    // well-intentioned "just add the reason for the UI" change fails a test instead of shipping.
    [Fact]
    public void StudioCalendarConflictDto_CarriesNoPersonalEventContentOrReasonFields()
    {
        var forbiddenNameFragments = new[] { "title", "description", "attendee", "location", "subject", "summary", "notes", "reason" };

        var members = typeof(StudioCalendarConflictDto)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(p => p.Name);

        var violations = members
            .Where(name => forbiddenNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(violations.Count == 0,
            "StudioCalendarConflictDto must carry no personal-event content or reason fields: " + string.Join(", ", violations));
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

    private sealed class FakeIntegrationRepository(IReadOnlyList<PractitionerIntegration> seeded) : IPractitionerIntegrationRepository
    {
        public Task<PractitionerIntegration?> FindAsync(PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(i => i.ActorId == actorId && i.Provider == provider));
        public Task<IReadOnlyList<PractitionerIntegration>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerIntegration>> GetAllConnectedAsync(PractitionerIntegrationProvider provider, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<PractitionerIntegration>)seeded.Where(i => i.Provider == provider && i.Status == PractitionerIntegrationStatus.Connected).ToList());
        public Task<PractitionerIntegration?> FindByIdAsync(PractitionerIntegrationId id, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerIntegration integration, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // #4488 — a real (not throwing) fake so HandleForStudioAsync's PractitionerAvailability composition
    // round-trips.
    private sealed class FakePractitionerAvailabilityRepository : IPractitionerAvailabilityRepository
    {
        private readonly List<PractitionerAvailability> _store = [];

        public Task<PractitionerAvailability?> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(a => a.ActorId == actorId));

        public void Add(PractitionerAvailability availability) => _store.Add(availability);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeBusyBlockRepository : IPractitionerCalendarBusyBlockRepository
    {
        private readonly List<PractitionerCalendarBusyBlock> _store = [];
        public IReadOnlyList<PractitionerCalendarBusyBlock> All => _store;
        public void Seed(PractitionerCalendarBusyBlock block) => _store.Add(block);

        public Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<PractitionerCalendarBusyBlock>)_store.Where(b => b.ActorId == actorId && b.StartUtc < to && from < b.EndUtc).ToList());

        public Task ReplaceWindowAsync(PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd, IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken ct)
        {
            _store.RemoveAll(b => b.PractitionerIntegrationId == practitionerIntegrationId && b.StartUtc >= windowStart && b.EndUtc <= windowEnd);
            _store.AddRange(fresh);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeScheduleSlotRepository(ScheduleSlot seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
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
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<ScheduleSlot>)(seeded.InstructorId.HasValue && instructorIds.Contains(seeded.InstructorId.Value) && seeded.Status != ScheduleSlotStatus.Cancelled ? [seeded] : []));
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeStudioInstructorRepository(IReadOnlyList<StudioInstructor> seeded) : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult((IReadOnlyList<StudioInstructor>)seeded.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // A FAKE, not a mock — no live Google call is ever reachable from this test.
    private sealed class StubAdapter : IGoogleCalendarAdapter
    {
        private readonly IReadOnlyList<GoogleCalendarBusyBlock> _blocks;
        private readonly PractitionerIntegrationId? _failFor;
        private int _callCount;

        private StubAdapter(IReadOnlyList<GoogleCalendarBusyBlock> blocks, PractitionerIntegrationId? failFor)
        {
            _blocks = blocks;
            _failFor = failFor;
        }

        public static StubAdapter Returning(params GoogleCalendarBusyBlock[] blocks) => new(blocks, null);

        // Fails for the FIRST call only when it targets the given integration's access token is not
        // knowable here (the adapter only ever sees a token) — so instead this fails the Nth call, which
        // the test arranges to be the targeted integration's call order.
        public static StubAdapter FailingFor(PractitionerIntegrationId integrationId, params GoogleCalendarBusyBlock[] blocks) => new(blocks, integrationId);

        public Task<string> InsertEventAsync(string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken ct, bool tagAsFlowOsOwned = false)
            => throw new NotSupportedException();
        public Task UpdateEventAsync(string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken ct, bool tagAsFlowOsOwned = false)
            => throw new NotSupportedException();
        public Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
            string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken ct)
        {
            _callCount++;
            if (_failFor is not null && _callCount == 1)
                throw new InvalidOperationException("google.list_busy_blocks_rejected");

            return Task.FromResult(_blocks);
        }
    }

    private sealed class StubEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, PlatformActorId actorId) => ciphertext.StartsWith("enc:", StringComparison.Ordinal) ? ciphertext[4..] : ciphertext;
    }
}
