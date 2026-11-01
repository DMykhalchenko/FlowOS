// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4471 — the two Web-client entry points Feature #4401's UI half wires up:
// EventDetailClient.GetCalendarConflictAsync (the practitioner's own view, GetPractitionerCalendarConflictsHandler.HandleAsync)
// and ScheduleAdminClient.HasPractitionerUnavailableConflictAsync (the studio-admin view, HandleForStudioAsync).
// Both compose Practitioner (busy blocks) with Scheduling (the instructor's own commitments) in the Web
// layer — neither module may reference the other — so these tests exercise the composition through fakes
// rather than a real EF-backed repository on either side.
public sealed class PractitionerCalendarConflictClientTests
{
    [Fact]
    public async Task EventDetailClient_GetCalendarConflictAsync_BusyBlockOverlapsSession_ReturnsItsOwnWindow()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);
        var busyStart = start.AddMinutes(-15);
        var busyEnd = start.AddMinutes(15);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var busyBlocks = new FakeBusyBlockRepository([
            PractitionerCalendarBusyBlock.Create(actorId, PractitionerIntegrationId.New(), busyStart, busyEnd, DateTimeOffset.UtcNow)
        ]);
        var client = BuildEventDetailClient(slots, instructors, busyBlocks);

        var conflict = await client.GetCalendarConflictAsync(slotId.Value, actorId, start, end, CancellationToken.None);

        Assert.NotNull(conflict);
        // #4776 — the reported window is the BUSY BLOCK's own bounds, not the session's [start, end).
        Assert.Equal(busyStart, conflict.BusyStartUtc);
        Assert.Equal(busyEnd, conflict.BusyEndUtc);
    }

    [Fact]
    public async Task EventDetailClient_GetCalendarConflictAsync_NoBusyBlock_ReturnsNull()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var busyBlocks = new FakeBusyBlockRepository([]);
        var client = BuildEventDetailClient(slots, instructors, busyBlocks);

        var conflict = await client.GetCalendarConflictAsync(slotId.Value, actorId, start, end, CancellationToken.None);

        Assert.Null(conflict);
    }

    // #4488 — HasPractitionerUnavailableConflictAsync (HandleForStudioAsync) now composes on
    // PractitionerAvailability (#4479), not the raw busy-block read — seeded here instead of busy blocks.
    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_InstructorConflicted_ReturnsTrue()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var availability = new FakePractitionerAvailabilityRepository();
        var unavailable = PractitionerAvailability.Create(actorId);
        unavailable.ReplaceRangesInWindow(
            start.AddDays(-1), end.AddDays(1), [new TimeRange(start.AddMinutes(-15), start.AddMinutes(15))], DateTimeOffset.UtcNow);
        availability.Add(unavailable);
        var client = BuildScheduleAdminClient(slots, instructors, availability);

        var conflicted = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.True(conflicted);
    }

    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_NoInstructorAssigned_ReturnsFalse()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, instructorActorId: null, start, end, instructorId: null)]);
        var client = BuildScheduleAdminClient(slots, new FakeStudioInstructorRepository([]), new FakePractitionerAvailabilityRepository());

        var conflicted = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.False(conflicted);
    }

    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_InstructorNotLinked_ReturnsFalse()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        // Not linked to a platform actor (DEC-032) — no personal calendar exists to conflict with.
        var instructor = StudioInstructor.Create(tenantId, "Olena");

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, instructorActorId: null, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var client = BuildScheduleAdminClient(slots, instructors, new FakePractitionerAvailabilityRepository());

        var conflicted = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.False(conflicted);
    }

    // #4488 — no PractitionerAvailability row exists yet for this actor at all (pull-sync never ran):
    // GetByActorAsync returns null, and HandleForStudioAsync must not throw, it must read as "no conflict".
    [Fact]
    public async Task ScheduleAdminClient_HasPractitionerUnavailableConflictAsync_NoAvailabilityRecorded_ReturnsFalse()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        var end = start.AddHours(1);
        var instructor = StudioInstructor.Create(tenantId, "Olena");
        instructor.LinkActor(actorId);

        var slots = new FakeScheduleSlotRepository([SeedSlot(tenantId, slotId, actorId, start, end, instructor.Id)]);
        var instructors = new FakeStudioInstructorRepository([instructor]);
        var client = BuildScheduleAdminClient(slots, instructors, new FakePractitionerAvailabilityRepository());

        var conflicted = await client.HasPractitionerUnavailableConflictAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.False(conflicted);
    }

    private static ScheduleSlot SeedSlot(
        TenantId tenantId, ScheduleSlotId slotId, PlatformActorId? instructorActorId, DateTimeOffset start, DateTimeOffset end, StudioInstructorId? instructorId = null)
    {
        var slot = ScheduleSlot.Create(tenantId, "Vinyasa Flow", new TimeRange(start, end), 10, "Vinyasa", HallId.New());
        SetId(slot, slotId);
        if (instructorId is { } id)
            slot.AssignInstructor(id);
        return slot;
    }

    private static void SetId(ScheduleSlot slot, ScheduleSlotId id)
        => typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, id);

    private static EventDetailClient BuildEventDetailClient(
        FakeScheduleSlotRepository slots, FakeStudioInstructorRepository instructors, FakeBusyBlockRepository busyBlocks)
    {
        // GetCalendarConflictAsync calls GetPractitionerCalendarConflictsHandler.HandleAsync directly — it
        // never touches GetEventDetailHandler, so only that handler's own dependency chain is registered.
        // HandleAsync deliberately stays composed on the raw busy-block read (owner decision, #4488,
        // partial compose) — IPractitionerAvailabilityRepository is only registered here because the
        // handler's constructor needs one, not because this path reads it.
        var services = new ServiceCollection();
        services.AddScoped<IScheduleSlotRepository>(_ => slots);
        services.AddScoped<IStudioInstructorRepository>(_ => instructors);
        services.AddScoped<IPractitionerCalendarBusyBlockRepository>(_ => busyBlocks);
        services.AddScoped<IPractitionerAvailabilityRepository>(_ => new FakePractitionerAvailabilityRepository());
        services.AddScoped<GetPractitionerCalendarBusyBlocksHandler>();
        services.AddScoped<GetTeacherCommitmentsHandler>();
        services.AddScoped<GetPractitionerCalendarConflictsHandler>();

        var provider = services.BuildServiceProvider();
        return new EventDetailClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private static ScheduleAdminClient BuildScheduleAdminClient(
        FakeScheduleSlotRepository slots, FakeStudioInstructorRepository instructors, FakePractitionerAvailabilityRepository availability)
    {
        // HasPractitionerUnavailableConflictAsync calls only GetSlotForEditHandler, IStudioInstructorRepository
        // and GetPractitionerCalendarConflictsHandler.HandleForStudioAsync — none of ScheduleAdminClient's
        // other methods (halls, bookings) are reachable from it, so only that chain is registered.
        // HandleForStudioAsync composes on PractitionerAvailability (#4488), not the raw busy-block read —
        // IPractitionerCalendarBusyBlockRepository is registered empty only because the handler's
        // constructor still needs one for its HandleAsync side.
        var services = new ServiceCollection();
        services.AddScoped<IScheduleSlotRepository>(_ => slots);
        services.AddScoped<GetSlotForEditHandler>();
        services.AddScoped<IStudioInstructorRepository>(_ => instructors);
        services.AddScoped<IPractitionerCalendarBusyBlockRepository>(_ => new FakeBusyBlockRepository([]));
        services.AddScoped<IPractitionerAvailabilityRepository>(_ => availability);
        services.AddScoped<GetPractitionerCalendarBusyBlocksHandler>();
        services.AddScoped<GetTeacherCommitmentsHandler>();
        services.AddScoped<GetPractitionerCalendarConflictsHandler>();

        var provider = services.BuildServiceProvider();
        return new ScheduleAdminClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class FakeScheduleSlotRepository(IReadOnlyList<ScheduleSlot> seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(s => s.Id == id && s.TenantId == tenantId));
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct)
            => Task.FromResult(seeded.FirstOrDefault(s => s.Id == id));
        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();

        // Mirrors the real repository's own filter (StartUtc >= from && StartUtc < to), see
        // ScheduleSlotRepository.GetByInstructorIdsAndDateRangeAsync — the exact boundary the callers
        // above rely on (passing [StartUtc, EndUtc) for a single session always includes it).
        // #6520 — GetTeacherCommitmentsHandler now reads through the owned-or-led union (#6294); this
        // fake seeds no practitioner-owned (venue-less) slot, so it adds the ownership leg alongside
        // the existing led-instructor match rather than throwing.
        public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>(seeded
                .Where(s => s.ScheduledRange.StartUtc >= from && s.ScheduledRange.StartUtc < to
                    && ((s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == actorId.Value)
                        || (s.InstructorId.HasValue && instructorIds.Contains(s.InstructorId.Value))))
                .ToList());
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>(seeded
                .Where(s => s.InstructorId.HasValue && instructorIds.Contains(s.InstructorId.Value)
                    && s.ScheduledRange.StartUtc >= from && s.ScheduledRange.StartUtc < to)
                .ToList());

        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOnlineByOwnerAsync(SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct, ScheduleSlotId? excludeSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId? hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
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

    private sealed class FakeBusyBlockRepository(IReadOnlyList<PractitionerCalendarBusyBlock> seeded) : IPractitionerCalendarBusyBlockRepository
    {
        public Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PractitionerCalendarBusyBlock>>(seeded
                .Where(b => b.ActorId == actorId && b.StartUtc < to && from < b.EndUtc)
                .ToList());

        public Task ReplaceWindowAsync(PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd, IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeStudioInstructorRepository(IReadOnlyList<StudioInstructor> seeded) : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(seeded.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(seeded.Where(i => ids.Contains(i.Id)).ToList());
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

}
